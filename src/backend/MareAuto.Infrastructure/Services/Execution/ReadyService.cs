using MareAuto.Domain.Abstractions;
using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;
using MareAuto.Domain.ServiceOrders;
using MareAuto.Infrastructure.Data;
using MareAuto.Infrastructure.Services.ServiceOrders;
using Microsoft.EntityFrameworkCore;

namespace MareAuto.Infrastructure.Services.Execution;

/// <summary>
/// <see cref="IReadyService"/> — EXE-06 / T23.
///
/// <b>Por que não há uma lista de regras aqui.</b> As pré-condições de "pronto" (itens aprovados
/// resolvidos, nenhum round pendente, checklist obrigatório completo, foto depois quando exigida)
/// estão em <see cref="ServiceOrderStateMachine.PreCondicoes"/>, que é a fonte única (DOMINIO §3,
/// regra geral 1). Reescrevê-las aqui criaria duas verdades, e a divergência apareceria como um botão
/// habilitado que o servidor recusa. Então este serviço faz três coisas e só:
/// <list type="number">
///   <item>pede os fatos ao <see cref="IServiceOrderService.FatosAsync"/> e a lista de motivos à
///   máquina de estados (<see cref="ConferirAsync"/>);</item>
///   <item>acrescenta o DETALHE que só o pátio tem: o nome dos itens de checklist que faltam — a
///   máquina diz "complete o checklist", o mecânico precisa saber QUAL item;</item>
///   <item>aplica os efeitos do pátio (concluir itens aprovados, fechar cronômetros) e pede a
///   transição na mesma transação.</item>
/// </list>
/// </summary>
public sealed class ReadyService : IReadyService
{
    private readonly AppDbContext _db;
    private readonly IUnitOfWork _uow;
    private readonly IServiceOrderService _os;
    private readonly IWorkLogService _apontamentos;
    private readonly IChecklistService _checklists;
    private readonly IPartRequestService _pedidos;
    private readonly ExecucaoBridge _orcamento;

    public ReadyService(AppDbContext db, IUnitOfWork uow, IServiceOrderService os, IWorkLogService apontamentos,
        IChecklistService checklists, IPartRequestService pedidos, ExecucaoBridge orcamento)
    {
        _db = db;
        _uow = uow;
        _os = os;
        _apontamentos = apontamentos;
        _checklists = checklists;
        _pedidos = pedidos;
        _orcamento = orcamento;
    }

    public async Task<PreConferenciaDePronto> ConferirAsync(Guid tenantId, Guid osId, UserRole? papel, CancellationToken ct)
    {
        var os = await _db.ServiceOrders.AsNoTracking().FirstOrDefaultAsync(o => o.Id == osId && o.TenantId == tenantId, ct);
        if (os is null) return PreConferenciaDePronto.NaoEncontrada;

        var fatos = await _os.FatosAsync(os, ct);
        var itens = await _orcamento.ItensAsync(tenantId, osId, ct);
        var aprovados = itens.Where(i => i.Aprovado).ToList();
        var emAberto = aprovados.Where(i => i.EmAberto).Select(i => i.Descricao).ToList();

        var checklistPendente = await _checklists.PendenciasObrigatoriasAsync(tenantId, osId, ct);
        var pedidos = await _pedidos.ResumoPorOsAsync(tenantId, [osId], ct);
        var abertos = pedidos.GetValueOrDefault(osId, PedidosDaOs.Vazio);

        var cronometros = await _db.WorkLogs.CountAsync(w => w.TenantId == tenantId && w.ServiceOrderId == osId && w.EndedAt == null, ct);

        var transicao = ServiceOrderStateMachine.Buscar(os.Status, ServiceOrderStatus.Ready);
        var motivos = transicao is null
            ? new List<string> { MotivoDeStatusSemPronto(os.Status) }
            : ServiceOrderStateMachine.PreCondicoes(transicao, fatos).ToList();

        // A máquina diz "complete o checklist obrigatório"; aqui dizemos QUAL item falta.
        if (fatos.Settings is { RequireChecklistOnReady: true } && checklistPendente.Count > 0)
            motivos.AddRange(checklistPendente.Where(p => !motivos.Contains(p)));

        var permitida = transicao is not null && ServiceOrderStateMachine.PapelPode(transicao, papel, fatos.Settings);
        if (!permitida && transicao is not null)
            motivos.Insert(0, "Seu papel não pode marcar esta OS como pronta.");

        return new PreConferenciaDePronto(
            Encontrada: true,
            Status: os.Status,
            PodeMarcar: permitida && motivos.Count == 0,
            Motivos: motivos,
            ItensAprovados: aprovados.Count,
            ItensEmAberto: emAberto,
            PedidosDePecaAbertos: abertos.Abertos,
            ChecklistPendente: checklistPendente,
            CronometrosAbertos: cronometros,
            ExigeFotoDepois: fatos.Settings?.RequireAfterPhotoOnReady ?? false,
            TemFotoDepois: fatos.TemFotoDepois);
    }

    public Task<ResultadoDePronto> MarcarProntoAsync(PedidoDePronto pedido, CancellationToken ct) =>
        TransacaoDoPatio.NaTransacaoAsync(_db, () => MarcarProntoInternoAsync(pedido, ct), r => r.Ok, ct);

    private async Task<ResultadoDePronto> MarcarProntoInternoAsync(PedidoDePronto pedido, CancellationToken ct)
    {
        var os = await _db.ServiceOrders.FirstOrDefaultAsync(o => o.Id == pedido.OsId && o.TenantId == pedido.TenantId, ct);
        if (os is null) return ResultadoDePronto.Falha(ExecucaoErro.NaoAchou("OS não encontrada."));

        var agora = DateTime.UtcNow;

        // "Marcar todos como executados" é o caminho real da oficina pequena: o mecânico fez tudo e
        // não foi marcando item por item. Só mexe no que está APROVADO e em aberto.
        var concluidos = pedido.MarcarTodosComoExecutados
            ? await _orcamento.ConcluirItensAprovadosAsync(pedido.TenantId, pedido.OsId, agora, ct)
            : 0;

        // Efeito de T23: fecha os cronômetros abertos. Antes da transição, porque a OS pronta com
        // cronômetro rodando contaria tempo para sempre.
        var cronometros = await _apontamentos.FecharAbertosDaOsAsync(pedido.TenantId, pedido.OsId, null, agora, ct);

        var checklistPendente = await _checklists.PendenciasObrigatoriasAsync(pedido.TenantId, pedido.OsId, ct);

        var r = await _os.AplicarEmAsync(os, ServiceOrderStatus.Ready, new DadosDaTransicao(
            Papel: pedido.Papel,
            AtorId: pedido.AtorId,
            AtorNome: pedido.AtorNome,
            FatosExtra: f => f with
            {
                // O gate oficial é o do módulo `os` (lê as mesmas tabelas por SQL); aqui só reforçamos
                // com a contagem por item, que é a nossa — as duas concordam, e esta tem o nome.
                ChecklistObrigatorioCompleto = f.ChecklistObrigatorioCompleto && checklistPendente.Count == 0,
            }), ct);

        if (!r.Ok)
        {
            var motivos = (r.Erro?.Motivos ?? []).ToList();
            if (checklistPendente.Count > 0)
                motivos.AddRange(checklistPendente.Where(p => !motivos.Contains(p)));

            return ResultadoDePronto.Falha(new ExecucaoErro(
                r.Erro?.Code ?? ExecucaoErro.Codigos.TransicaoInvalida,
                r.Erro?.Mensagem ?? "Ainda não é possível marcar esta OS como pronta.",
                motivos,
                SemPermissao: r.Erro?.SemPermissao ?? false));
        }

        await _uow.CommitAsync(ct);
        return new ResultadoDePronto(true, os, concluidos, cronometros);
    }

    /// <summary>Por que não há caminho para "pronto" a partir deste status — em português.</summary>
    public static string MotivoDeStatusSemPronto(ServiceOrderStatus status) => status switch
    {
        ServiceOrderStatus.Contact or ServiceOrderStatus.Scheduled =>
            "O veículo ainda não foi recebido.",
        ServiceOrderStatus.CheckedIn or ServiceOrderStatus.Diagnosing =>
            "Envie e aprove o orçamento antes de marcar como pronto.",
        ServiceOrderStatus.Approved =>
            "O serviço ainda não começou. Inicie a execução antes de marcar como pronto.",
        ServiceOrderStatus.WaitingParts =>
            "A OS está aguardando peças. Marque a peça como entregue para retomar o serviço.",
        ServiceOrderStatus.Ready => "Esta OS já está pronta.",
        ServiceOrderStatus.Delivered => "Esta OS já foi entregue.",
        ServiceOrderStatus.Cancelled => "Esta OS está cancelada.",
        _ => "O status atual da OS não permite marcar como pronta.",
    };
}
