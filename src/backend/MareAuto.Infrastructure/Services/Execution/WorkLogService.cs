using MareAuto.Domain.Abstractions;
using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;
using MareAuto.Domain.Events;
using MareAuto.Infrastructure.Data;
using MareAuto.Infrastructure.Services.ServiceOrders;
using Microsoft.EntityFrameworkCore;

namespace MareAuto.Infrastructure.Services.Execution;

/// <summary>
/// <see cref="IWorkLogService"/> — o cronômetro do pátio (EXE-02).
///
/// Três decisões que explicam o código:
/// <list type="number">
///   <item><b>Relógio do servidor</b> (RN-21): <c>DateTime.UtcNow</c> aqui dentro, nunca um instante
///   vindo do corpo da requisição. O celular do mecânico na oficina costuma estar com a hora errada,
///   e dois aparelhos diferentes dariam durações diferentes para o mesmo serviço — o que apareceria
///   depois como "mão de obra" errada no relatório de produtividade.</item>
///   <item><b>Um aberto por usuário</b>: a garantia é aqui, não no banco. O índice de DOMINIO §2.8 é
///   PARCIAL (<c>WHERE ended_at IS NULL</c>) e o SQLite dos testes não tem índice parcial; um índice
///   único comum em <c>(tenant, user)</c> proibiria o segundo apontamento FECHADO do dia. Então
///   <see cref="IniciarAsync"/> fecha o anterior com <c>OtherJob</c> na mesma transação e o índice
///   parcial entra na migration à mão.</item>
///   <item><b>Transição é do módulo <c>os</c></b>: iniciar diagnóstico em <c>CheckedIn</c> pede T10 e
///   iniciar serviço em <c>Approved</c> pede T19 (RN-22) pelo <see cref="IServiceOrderService"/>,
///   que publica <c>service_order.in_progress</c>. Este serviço nunca escreve <c>Status</c>.</item>
/// </list>
/// </summary>
public sealed class WorkLogService : IWorkLogService
{
    /// <summary>Teto de um lançamento manual: 12 h. Acima disso é erro de digitação, não plantão.</summary>
    public const int MaximoDeHorasManuais = 12;

    private readonly AppDbContext _db;
    private readonly IUnitOfWork _uow;
    private readonly IActivityLogger _log;
    private readonly IServiceOrderService _os;
    private readonly ExecucaoBridge _orcamento;

    public WorkLogService(AppDbContext db, IUnitOfWork uow, IActivityLogger log, IServiceOrderService os,
        ExecucaoBridge orcamento)
    {
        _db = db;
        _uow = uow;
        _log = log;
        _os = os;
        _orcamento = orcamento;
    }

    public Task<WorkLog?> AbertoDoUsuarioAsync(Guid tenantId, Guid usuarioId, CancellationToken ct) =>
        _db.WorkLogs
            .Where(w => w.TenantId == tenantId && w.UserId == usuarioId && w.EndedAt == null)
            .OrderByDescending(w => w.StartedAt)
            .FirstOrDefaultAsync(ct);

    public Task<ResultadoDeApontamento> IniciarAsync(IniciarApontamento pedido, CancellationToken ct) =>
        // Transação própria: o item do orçamento é atualizado pela ponte (SQL cru) e precisa voltar
        // atrás junto com a OS se a transição T10/T19 for recusada (ver TransacaoDoPatio).
        TransacaoDoPatio.NaTransacaoAsync(_db, () => IniciarInternoAsync(pedido, ct), r => r.Ok, ct);

    private async Task<ResultadoDeApontamento> IniciarInternoAsync(IniciarApontamento pedido, CancellationToken ct)
    {
        var os = await OsAsync(pedido.TenantId, pedido.OsId, ct);
        if (os is null) return ResultadoDeApontamento.Falha(ExecucaoErro.NaoAchou("OS não encontrada."));

        var agora = DateTime.UtcNow;

        // Item informado precisa ser DESTA OS: apontar tempo no item de outra OS estragaria o custo
        // das duas. Sem o módulo `orcamento` na árvore não há o que conferir (a ponte degrada).
        var itens = await _orcamento.ItensAsync(pedido.TenantId, pedido.OsId, ct);
        if (pedido.QuoteItemId is { } itemId && _orcamento.Disponivel && itens.All(i => i.Id != itemId))
            return ResultadoDeApontamento.Falha(ExecucaoErro.NaoAchou("Este item não é desta OS."));

        var alvo = AlvoDaTransicao(os.Status, pedido.Tipo);
        if (alvo is null && !PodeApontarSemTransicao(os.Status))
            return ResultadoDeApontamento.Falha(ExecucaoErro.Transicao(
                "Não é possível apontar tempo nesta OS agora.", [MotivoDeStatus(os.Status, pedido.Tipo)]));

        // Toque duplo no botão de 56 px é comum com a mão suja: se já há cronômetro rodando no MESMO
        // item e no mesmo tipo, devolve o que existe em vez de fechar e abrir outro (o relatório
        // ficaria com dois apontamentos de um minuto no lugar de um de trinta).
        var aberto = await AbertoDoUsuarioAsync(pedido.TenantId, pedido.UsuarioId, ct);
        if (aberto is not null && aberto.ServiceOrderId == pedido.OsId && aberto.QuoteItemId == pedido.QuoteItemId
            && aberto.Type == pedido.Tipo)
            return new ResultadoDeApontamento(true, aberto, StatusDaOs: os.Status);

        WorkLog? fechado = null;
        int? numeroDoFechado = null;
        if (aberto is not null)
        {
            aberto.Fechar(agora, PauseReason.OtherJob);
            fechado = aberto;
            numeroDoFechado = aberto.ServiceOrderId == os.Id
                ? os.Number
                : await _db.ServiceOrders.Where(o => o.Id == aberto.ServiceOrderId && o.TenantId == pedido.TenantId)
                    .Select(o => (int?)o.Number).FirstOrDefaultAsync(ct);
        }

        var novo = new WorkLog
        {
            TenantId = pedido.TenantId,
            ServiceOrderId = pedido.OsId,
            QuoteItemId = pedido.QuoteItemId,
            UserId = pedido.UsuarioId,
            Type = pedido.Tipo,
            Source = WorkLogSource.Timer,
            StartedAt = agora,
        };
        _db.WorkLogs.Add(novo);

        // Começar a cronometrar um item é começar o item (EXE-03): poupa o mecânico de marcar duas
        // vezes a mesma coisa. Item já Done/Skipped/Blocked não é mexido.
        if (pedido.QuoteItemId is { } idDoItem && itens.FirstOrDefault(i => i.Id == idDoItem) is { Execucao: "NotStarted" })
            await _orcamento.AtualizarExecucaoAsync(pedido.TenantId, idDoItem, "InProgress", null, null,
                pedido.UsuarioId, agora, ct);

        string? transicao = null;
        if (alvo is { } destino)
        {
            var r = await _os.AplicarEmAsync(os, destino, new DadosDaTransicao(
                Papel: pedido.Papel, AtorId: pedido.UsuarioId, AtorNome: pedido.UsuarioNome), ct);
            if (!r.Ok)
                return ResultadoDeApontamento.Falha(new ExecucaoErro(
                    r.Erro?.Code ?? ExecucaoErro.Codigos.TransicaoInvalida,
                    r.Erro?.Mensagem ?? "Não foi possível mudar o status da OS.",
                    r.Erro?.Motivos,
                    SemPermissao: r.Erro?.SemPermissao ?? false));
            transicao = r.Transicao?.Codigo;
        }

        _log.Log(pedido.TenantId, pedido.UsuarioId, pedido.UsuarioNome ?? "Usuário",
            ExecucaoEventKeys.EntidadeWorkLog, novo.Id, "execucao.cronometro_iniciado",
            new { osId = os.Id, osNumero = os.Number, tipo = pedido.Tipo.ToString(), quoteItemId = pedido.QuoteItemId, transicao });

        await _uow.CommitAsync(ct);

        return new ResultadoDeApontamento(true, novo, fechado, numeroDoFechado, transicao, os.Status);
    }

    public Task<ResultadoDeApontamento> RetomarAsync(IniciarApontamento pedido, CancellationToken ct) =>
        IniciarAsync(pedido, ct);

    public async Task<ResultadoDeApontamento> PausarAsync(PausarApontamento pedido, CancellationToken ct)
    {
        var aberto = await _db.WorkLogs
            .Where(w => w.TenantId == pedido.TenantId && w.UserId == pedido.UsuarioId
                        && w.ServiceOrderId == pedido.OsId && w.EndedAt == null)
            .OrderByDescending(w => w.StartedAt)
            .FirstOrDefaultAsync(ct);

        if (aberto is null)
            return ResultadoDeApontamento.Falha(ExecucaoErro.Operacao(
                "Não há cronômetro rodando nesta OS para você. Toque em Iniciar para começar."));

        var os = await OsAsync(pedido.TenantId, pedido.OsId, ct);
        aberto.Fechar(DateTime.UtcNow, pedido.Motivo, pedido.Nota);

        _log.Log(pedido.TenantId, pedido.UsuarioId, pedido.UsuarioNome ?? "Usuário",
            ExecucaoEventKeys.EntidadeWorkLog, aberto.Id, "execucao.cronometro_pausado",
            new { osId = pedido.OsId, motivo = pedido.Motivo.ToString(), minutos = aberto.Minutes, nota = pedido.Nota });

        await _uow.CommitAsync(ct);

        // WaitingPart não para a OS sozinho: T20/T22 exigem pedido de peça registrado (pré-condição da
        // máquina de estados). A tela recebe a sugestão e oferece "Pedir peça".
        var sugestao = pedido.Motivo == PauseReason.WaitingPart ? "aguardando_pecas" : null;
        return new ResultadoDeApontamento(true, aberto, StatusDaOs: os?.Status, Sugestao: sugestao);
    }

    public async Task<ResultadoDeApontamento> LancarManualAsync(ApontamentoManual pedido, CancellationToken ct)
    {
        var os = await OsAsync(pedido.TenantId, pedido.OsId, ct);
        if (os is null) return ResultadoDeApontamento.Falha(ExecucaoErro.NaoAchou("OS não encontrada."));

        if (string.IsNullOrWhiteSpace(pedido.Nota))
            return ResultadoDeApontamento.Falha(ExecucaoErro.Invalido("Explique o lançamento manual na observação."));

        var inicio = DateTime.SpecifyKind(pedido.Inicio, DateTimeKind.Utc);
        var fim = DateTime.SpecifyKind(pedido.Fim, DateTimeKind.Utc);
        if (fim <= inicio)
            return ResultadoDeApontamento.Falha(ExecucaoErro.Invalido("O fim precisa ser depois do início."));

        var agora = DateTime.UtcNow;
        if (inicio > agora.AddMinutes(5))
            return ResultadoDeApontamento.Falha(ExecucaoErro.Invalido("Não é possível lançar tempo no futuro."));
        if ((fim - inicio).TotalHours > MaximoDeHorasManuais)
            return ResultadoDeApontamento.Falha(ExecucaoErro.Invalido(
                $"O lançamento manual não pode passar de {MaximoDeHorasManuais} horas. Divida em mais de um apontamento."));

        if (pedido.QuoteItemId is { } itemId)
        {
            var itens = await _orcamento.ItensAsync(pedido.TenantId, pedido.OsId, ct);
            if (_orcamento.Disponivel && itens.All(i => i.Id != itemId))
                return ResultadoDeApontamento.Falha(ExecucaoErro.NaoAchou("Este item não é desta OS."));
        }

        var apontamento = new WorkLog
        {
            TenantId = pedido.TenantId,
            ServiceOrderId = pedido.OsId,
            QuoteItemId = pedido.QuoteItemId,
            UserId = pedido.UsuarioId,
            Type = pedido.Tipo,
            Source = WorkLogSource.Manual,
            StartedAt = inicio,
            EndedAt = fim,
            Minutes = (int)Math.Ceiling((fim - inicio).TotalMinutes),
            Notes = pedido.Nota.Trim(),
        };
        _db.WorkLogs.Add(apontamento);

        _log.Log(pedido.TenantId, pedido.AtorId, pedido.AtorNome ?? "Usuário",
            ExecucaoEventKeys.EntidadeWorkLog, apontamento.Id, "execucao.apontamento_manual",
            new
            {
                osId = os.Id, osNumero = os.Number, usuarioId = pedido.UsuarioId, tipo = pedido.Tipo.ToString(),
                inicio, fim, minutos = apontamento.Minutes, nota = apontamento.Notes,
            });

        await _uow.CommitAsync(ct);
        return new ResultadoDeApontamento(true, apontamento, StatusDaOs: os.Status);
    }

    public async Task<ApontamentosDaOs> DaOsAsync(Guid tenantId, Guid osId, CancellationToken ct)
    {
        var lista = await _db.WorkLogs.AsNoTracking()
            .Where(w => w.TenantId == tenantId && w.ServiceOrderId == osId)
            .OrderByDescending(w => w.StartedAt)
            .ToListAsync(ct);

        var agora = DateTime.UtcNow;
        var porItem = new Dictionary<Guid, int>();
        var porUsuario = new Dictionary<Guid, int>();
        var total = 0;

        foreach (var w in lista)
        {
            // Apontamento aberto conta o decorrido até agora: senão o serviço em andamento apareceria
            // com zero minuto no painel do gerente.
            var minutos = w.EstaAberto ? w.MinutosDecorridos(agora) : w.Minutes;
            total += minutos;
            var chaveItem = w.QuoteItemId ?? Guid.Empty;
            porItem[chaveItem] = porItem.GetValueOrDefault(chaveItem) + minutos;
            porUsuario[w.UserId] = porUsuario.GetValueOrDefault(w.UserId) + minutos;
        }

        return new ApontamentosDaOs(lista, total, porItem, porUsuario);
    }

    public async Task<int> FecharAbertosDaOsAsync(Guid tenantId, Guid osId, PauseReason? motivo, DateTime agora,
        CancellationToken ct)
    {
        var abertos = await _db.WorkLogs
            .Where(w => w.TenantId == tenantId && w.ServiceOrderId == osId && w.EndedAt == null)
            .ToListAsync(ct);
        foreach (var w in abertos) w.Fechar(agora, motivo);
        return abertos.Count;
    }

    public async Task<WorkLog?> PausarPorPecaAsync(Guid tenantId, Guid osId, Guid usuarioId, DateTime agora,
        CancellationToken ct)
    {
        var aberto = await _db.WorkLogs
            .Where(w => w.TenantId == tenantId && w.UserId == usuarioId && w.ServiceOrderId == osId && w.EndedAt == null)
            .OrderByDescending(w => w.StartedAt)
            .FirstOrDefaultAsync(ct);
        aberto?.Fechar(agora, PauseReason.WaitingPart);
        return aberto;
    }

    // ───────────────────────── regras de status ─────────────────────────

    /// <summary>
    /// Transição que o início do apontamento dispara (RN-22), ou <c>null</c> quando não há.
    /// A tabela é a de DOMINIO §3 e nada mais: <c>CheckedIn</c>+Diagnosis → T10,
    /// <c>Approved</c>+Work/Rework → T19, <c>Ready</c>+Rework → T27.
    /// </summary>
    public static ServiceOrderStatus? AlvoDaTransicao(ServiceOrderStatus status, WorkLogType tipo) => (status, tipo) switch
    {
        (ServiceOrderStatus.CheckedIn, WorkLogType.Diagnosis) => ServiceOrderStatus.Diagnosing,
        (ServiceOrderStatus.Approved, WorkLogType.Work or WorkLogType.Rework) => ServiceOrderStatus.InProgress,
        (ServiceOrderStatus.Ready, WorkLogType.Rework) => ServiceOrderStatus.InProgress,
        _ => null,
    };

    /// <summary>Status em que o cronômetro já pode rodar sem mudar nada.</summary>
    public static bool PodeApontarSemTransicao(ServiceOrderStatus status) =>
        status is ServiceOrderStatus.Diagnosing or ServiceOrderStatus.InProgress;

    /// <summary>Motivo em português para o 409 — diz o que fazer, não só o que está errado.</summary>
    public static string MotivoDeStatus(ServiceOrderStatus status, WorkLogType tipo) => status switch
    {
        ServiceOrderStatus.Contact or ServiceOrderStatus.Scheduled =>
            "O veículo ainda não foi recebido. Dê entrada na OS antes de apontar tempo.",
        ServiceOrderStatus.CheckedIn =>
            "Comece pelo diagnóstico ou aprove o orçamento antes de apontar serviço.",
        ServiceOrderStatus.QuoteSent =>
            "O orçamento está com o cliente. Aponte tempo depois da aprovação.",
        ServiceOrderStatus.WaitingParts =>
            "A OS está aguardando peças. Marque a peça como entregue para retomar.",
        ServiceOrderStatus.Ready when tipo != WorkLogType.Rework =>
            "A OS está pronta. Para mexer de novo, aponte como retrabalho.",
        ServiceOrderStatus.Delivered => "A OS já foi entregue.",
        ServiceOrderStatus.Cancelled => "A OS está cancelada.",
        _ => "O status atual da OS não permite apontar tempo.",
    };

    private Task<ServiceOrder?> OsAsync(Guid tenantId, Guid osId, CancellationToken ct) =>
        _db.ServiceOrders.FirstOrDefaultAsync(o => o.Id == osId && o.TenantId == tenantId, ct);
}
