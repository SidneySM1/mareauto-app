using MareAuto.Domain.Abstractions;
using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;
using MareAuto.Domain.ServiceOrders;
using MareAuto.Infrastructure.Data;
using MareAuto.Infrastructure.Services.Common;
using MareAuto.Infrastructure.Services.ServiceOrders;
using Microsoft.EntityFrameworkCore;

namespace MareAuto.Infrastructure.Services.Execution;

/// <summary>
/// O "Meu dia" do mecânico (EXE-01; TELAS §3.3) e a reatribuição em lote (EQP-04).
///
/// A tela é usada <b>com a mão suja, no celular, no meio da oficina</b>: um card por carro, um botão
/// grande que já é a próxima ação certa. Então quem decide a ação é o SERVIDOR, aqui, e não a tela —
/// é a mesma razão pela qual o detalhe da OS só mostra o que <c>transicoesPermitidas</c> autoriza: um
/// botão que o servidor recusa é pior do que botão nenhum.
///
/// <b>Ordenação</b> (TELAS §3.3): em execução → cliente aguardando → prazo. Carro em cima do
/// elevador é o que o mecânico está fazendo agora; cliente esperando no salão é o próximo; depois é
/// prazo. Feita em memória, depois de recortar por papel e filtro: o pátio de uma oficina tem dezenas
/// de carros, não milhares.
/// </summary>
public sealed class PatioService
{
    /// <summary>Filtro segmentado da tela (TELAS §3.3).</summary>
    public enum Filtro
    {
        /// <summary>O que dá para trabalhar hoje: carro no pátio, serviço possível, prazo até hoje.</summary>
        Hoje,

        /// <summary>Todos os carros no pátio, inclusive os prontos aguardando retirada.</summary>
        Todas,

        /// <summary>Só as paradas esperando peça — a fila que o estoquista destrava.</summary>
        AguardandoPecas,
    }

    /// <summary>Ação primária que o card oferece (API §9: <c>acaoPrimaria</c>).</summary>
    public static class Acoes
    {
        public const string Iniciar = "iniciar";
        public const string Pausar = "pausar";
        public const string Retomar = "retomar";
        public const string MarcarPronto = "marcar_pronto";
        public const string Ver = "ver";
    }

    private readonly AppDbContext _db;
    private readonly IUnitOfWork _uow;
    private readonly IActivityLogger _log;
    private readonly IServiceOrderService _os;
    private readonly IPartRequestService _pedidos;
    private readonly ExecucaoBridge _orcamento;

    public PatioService(AppDbContext db, IUnitOfWork uow, IActivityLogger log, IServiceOrderService os,
        IPartRequestService pedidos, ExecucaoBridge orcamento)
    {
        _db = db;
        _uow = uow;
        _log = log;
        _os = os;
        _pedidos = pedidos;
        _orcamento = orcamento;
    }

    /// <summary>Um card do pátio, já com tudo o que a tela mostra (sem N+1 por card).</summary>
    /// <param name="Os">A OS.</param>
    /// <param name="Cliente">Cliente, para nome e telefone.</param>
    /// <param name="Veiculo">Veículo, para placa, família e prévia.</param>
    /// <param name="Mecanico">Responsável.</param>
    /// <param name="Cronometro">Apontamento aberto DO USUÁRIO que está olhando, se houver.</param>
    /// <param name="MinutosAcumulados">Soma dos minutos já apontados na OS (todos os usuários).</param>
    /// <param name="ItensTotal">Itens aprovados do orçamento vigente.</param>
    /// <param name="ItensConcluidos">Itens aprovados já <c>Done</c> ou <c>Skipped</c>.</param>
    /// <param name="ItensBloqueados">Itens aprovados em <c>Blocked</c>.</param>
    /// <param name="Pedidos">Resumo dos pedidos de peça.</param>
    /// <param name="AcaoPrimaria">Uma das <see cref="Acoes"/>.</param>
    public sealed record Card(
        ServiceOrder Os,
        Customer? Cliente,
        Vehicle? Veiculo,
        AppUser? Mecanico,
        WorkLog? Cronometro,
        int MinutosAcumulados,
        int ItensTotal,
        int ItensConcluidos,
        int ItensBloqueados,
        PedidosDaOs Pedidos,
        string AcaoPrimaria);

    /// <summary>Carga por mecânico, para os chips "João 4 · Pedro 2" do gerente (TELAS §3.3).</summary>
    public sealed record Carga(Guid MecanicoId, string Nome, string? Cor, int Abertas, int EmExecucao);

    /// <summary>O pátio inteiro de uma vez.</summary>
    public sealed record Patio(IReadOnlyList<Card> Cards, IReadOnlyList<Carga> Cargas);

    /// <summary>
    /// Monta o pátio. <paramref name="apenasDoUsuario"/> vem do modo "próprio" da matriz de permissões
    /// (mecânico e auxiliar só veem a OS atribuída a eles — REQUISITOS §3).
    /// </summary>
    public async Task<Patio> CardsAsync(Guid tenantId, Filtro filtro, Guid? mecanicoId, Guid? usuarioId,
        bool apenasDoUsuario, CancellationToken ct)
    {
        var tz = await _db.Tenants.IgnoreQueryFilters().AsNoTracking()
            .Where(t => t.Id == tenantId).Select(t => t.Timezone).FirstOrDefaultAsync(ct);
        var fimDeHoje = FimDoDiaUtc(tz);

        var noPatio = ServiceOrderStateMachine.NoPatio.ToList();
        var consulta = _db.ServiceOrders.AsNoTracking()
            .Where(o => o.TenantId == tenantId && noPatio.Contains(o.Status));

        if (apenasDoUsuario && usuarioId is { } meuId)
            consulta = consulta.Where(o => o.LeadMechanicId == meuId);
        else if (mecanicoId is { } filtroMecanico)
            consulta = consulta.Where(o => o.LeadMechanicId == filtroMecanico);

        consulta = filtro switch
        {
            Filtro.AguardandoPecas => consulta.Where(o => o.Status == ServiceOrderStatus.WaitingParts),
            // "Hoje": o que dá para trabalhar agora. Pronto sai (o carro espera o cliente, não o
            // mecânico) e o que está prometido para depois de hoje também — salvo se já começou ou se
            // o cliente está esperando no salão.
            Filtro.Hoje => consulta.Where(o =>
                o.Status != ServiceOrderStatus.Ready
                && (o.PromisedAt == null || o.PromisedAt <= fimDeHoje
                    || o.Status == ServiceOrderStatus.InProgress || o.CustomerWaiting)),
            _ => consulta,
        };

        var ordens = await consulta.ToListAsync(ct);
        if (ordens.Count == 0)
            return new Patio([], await CargasAsync(tenantId, ct));

        var ids = ordens.Select(o => o.Id).ToList();

        var clienteIds = ordens.Select(o => o.CustomerId).Distinct().ToList();
        var veiculoIds = ordens.Select(o => o.VehicleId).Distinct().ToList();
        var mecanicoIds = ordens.Where(o => o.LeadMechanicId is not null).Select(o => o.LeadMechanicId!.Value).Distinct().ToList();

        var clientes = await _db.Customers.AsNoTracking().Where(c => clienteIds.Contains(c.Id)).ToDictionaryAsync(c => c.Id, ct);
        var veiculos = await _db.Vehicles.AsNoTracking().Where(v => veiculoIds.Contains(v.Id)).ToDictionaryAsync(v => v.Id, ct);
        var mecanicos = mecanicoIds.Count == 0
            ? []
            : await _db.AppUsers.AsNoTracking().Where(u => mecanicoIds.Contains(u.Id)).ToDictionaryAsync(u => u.Id, ct);

        // Cronômetro aberto de QUEM ESTÁ OLHANDO: é o botão Pausar do card dele. O gerente vê o card
        // do mecânico sem botão de pausa — pausar o cronômetro de outra pessoa não é ação de pátio.
        var abertos = usuarioId is { } quem
            ? await _db.WorkLogs.AsNoTracking()
                .Where(w => w.TenantId == tenantId && w.UserId == quem && w.EndedAt == null && ids.Contains(w.ServiceOrderId))
                .ToListAsync(ct)
            : [];

        var minutosPorOs = (await _db.WorkLogs.AsNoTracking()
                .Where(w => w.TenantId == tenantId && ids.Contains(w.ServiceOrderId))
                .Select(w => new { w.ServiceOrderId, w.Minutes, w.StartedAt, w.EndedAt })
                .ToListAsync(ct))
            .GroupBy(w => w.ServiceOrderId)
            .ToDictionary(g => g.Key, g => g.Sum(w => w.EndedAt is null
                ? Math.Max(0, (int)Math.Ceiling((DateTime.UtcNow - w.StartedAt).TotalMinutes))
                : w.Minutes));

        var pedidos = await _pedidos.ResumoPorOsAsync(tenantId, ids, ct);
        // Itens de todas as OS numa consulta: uma por card daria dezenas na tela mais aberta.
        var itensPorOs = await _orcamento.ItensPorOsAsync(tenantId, ids, ct);

        var cards = new List<Card>(ordens.Count);
        foreach (var os in ordens)
        {
            var itens = itensPorOs.TryGetValue(os.Id, out var doOs) ? doOs : [];
            var aprovados = itens.Where(i => i.Aprovado).ToList();
            var cronometro = abertos.FirstOrDefault(w => w.ServiceOrderId == os.Id);
            var resumoPedidos = pedidos.GetValueOrDefault(os.Id, PedidosDaOs.Vazio);

            cards.Add(new Card(
                os,
                clientes.GetValueOrDefault(os.CustomerId),
                veiculos.GetValueOrDefault(os.VehicleId),
                os.LeadMechanicId is { } m ? mecanicos.GetValueOrDefault(m) : null,
                cronometro,
                minutosPorOs.GetValueOrDefault(os.Id),
                aprovados.Count,
                aprovados.Count(i => !i.EmAberto),
                aprovados.Count(i => i.Execucao == "Blocked"),
                resumoPedidos,
                AcaoPrimaria(os, cronometro is not null, aprovados.Count, aprovados.Count(i => !i.EmAberto))));
        }

        // Em execução → cliente aguardando → prazo (TELAS §3.3).
        var ordenados = cards
            .OrderByDescending(c => c.Os.Status == ServiceOrderStatus.InProgress)
            .ThenByDescending(c => c.Cronometro is not null)
            .ThenByDescending(c => c.Os.CustomerWaiting)
            .ThenBy(c => c.Os.PromisedAt ?? DateTime.MaxValue)
            .ThenBy(c => c.Os.Number)
            .ToList();

        return new Patio(ordenados, await CargasAsync(tenantId, ct));
    }

    /// <summary>
    /// Ação primária do card (API §9). Uma só, grande, e sempre a que faz sentido agora:
    /// cronômetro rodando → Pausar; parado em execução → Retomar; aprovado → Iniciar; tudo feito →
    /// Marcar pronto; o resto → Ver.
    /// </summary>
    public static string AcaoPrimaria(ServiceOrder os, bool cronometroAtivo, int itensAprovados, int itensConcluidos) =>
        (os.Status, cronometroAtivo) switch
        {
            (_, true) => Acoes.Pausar,
            (ServiceOrderStatus.Approved, false) => Acoes.Iniciar,
            (ServiceOrderStatus.CheckedIn, false) => Acoes.Iniciar,
            (ServiceOrderStatus.Diagnosing, false) => Acoes.Retomar,
            (ServiceOrderStatus.InProgress, false) when itensAprovados > 0 && itensConcluidos >= itensAprovados =>
                Acoes.MarcarPronto,
            (ServiceOrderStatus.InProgress, false) => Acoes.Retomar,
            _ => Acoes.Ver,
        };

    /// <summary>Carga de cada mecânico ativo: OS abertas no pátio e quantas em execução.</summary>
    public async Task<IReadOnlyList<Carga>> CargasAsync(Guid tenantId, CancellationToken ct)
    {
        var noPatio = ServiceOrderStateMachine.NoPatio.ToList();

        var mecanicos = await _db.AppUsers.AsNoTracking()
            .Where(u => u.TenantId == tenantId && u.IsActive
                        && (u.Role == UserRole.Mechanic || u.Role == UserRole.MechanicAssistant
                            || (u.AtendeNoPatio && (u.Role == UserRole.Owner || u.Role == UserRole.Manager))))
            .Select(u => new { u.Id, u.Name, u.CalendarColor })
            .OrderBy(u => u.Name)
            .ToListAsync(ct);

        if (mecanicos.Count == 0) return [];

        var ids = mecanicos.Select(m => m.Id).ToList();
        var contagens = (await _db.ServiceOrders.AsNoTracking()
                .Where(o => o.TenantId == tenantId && o.LeadMechanicId != null
                            && ids.Contains(o.LeadMechanicId!.Value) && noPatio.Contains(o.Status))
                .Select(o => new { Mecanico = o.LeadMechanicId!.Value, o.Status })
                .ToListAsync(ct))
            .GroupBy(o => o.Mecanico)
            .ToDictionary(g => g.Key, g => (Abertas: g.Count(), EmExecucao: g.Count(o => o.Status == ServiceOrderStatus.InProgress)));

        return mecanicos.Select(m =>
        {
            var c = contagens.GetValueOrDefault(m.Id);
            return new Carga(m.Id, m.Name, m.CalendarColor, c.Abertas, c.EmExecucao);
        }).ToList();
    }

    // ───────────────────────── execução por item (EXE-03) ─────────────────────────

    /// <summary>Status de execução do item — valores do enum <c>ExecutionStatus</c> (módulo <c>orcamento</c>).</summary>
    public static readonly string[] StatusDeExecucao = ["NotStarted", "InProgress", "Blocked", "Done", "Skipped"];

    /// <summary>Motivos de bloqueio — valores do enum <c>BlockReason</c> (módulo <c>orcamento</c>).</summary>
    public static readonly string[] MotivosDeBloqueio = ["Part", "ThirdParty", "Approval"];

    /// <summary>Resultado do PATCH de execução de item.</summary>
    public sealed record ResultadoDeItem(bool Ok, ExecucaoBridge.ItemDaExecucao? Item, ExecucaoErro? Erro = null)
    {
        public static ResultadoDeItem Falha(ExecucaoErro erro) => new(false, null, erro);
    }

    /// <summary>
    /// EXE-03 — status de execução do item do orçamento, com executor e motivo.
    ///
    /// <b>Por que isto está num serviço e não no endpoint.</b> A escrita no item é SQL cru (a tabela é
    /// do módulo <c>orcamento</c>) e precisa compartilhar transação com o <c>ActivityLog</c>, que é do
    /// EF. No endpoint os dois cairiam em transações separadas e um item marcado "Feito" poderia
    /// ficar sem registro de quem o marcou — exatamente o que a auditoria existe para evitar.
    ///
    /// <c>Skipped</c> exige motivo (RN-24) e <c>Blocked</c> exige a razão do bloqueio.
    /// </summary>
    public Task<ResultadoDeItem> AtualizarExecucaoDeItemAsync(Guid tenantId, Guid osId, Guid itemId, string? status,
        string? bloqueio, string? motivoSkip, Guid? executorId, Guid? atorId, string? atorNome, CancellationToken ct) =>
        TransacaoDoPatio.NaTransacaoAsync(_db,
            () => AtualizarItemInternoAsync(tenantId, osId, itemId, status, bloqueio, motivoSkip, executorId, atorId, atorNome, ct),
            r => r.Ok, ct);

    private async Task<ResultadoDeItem> AtualizarItemInternoAsync(Guid tenantId, Guid osId, Guid itemId, string? status,
        string? bloqueio, string? motivoSkip, Guid? executorId, Guid? atorId, string? atorNome, CancellationToken ct)
    {
        var alvo = StatusDeExecucao.FirstOrDefault(s => string.Equals(s, status, StringComparison.OrdinalIgnoreCase));
        if (alvo is null)
            return ResultadoDeItem.Falha(ExecucaoErro.Invalido(
                $"Status de execução inválido. Use: {string.Join(", ", StatusDeExecucao)}."));

        string? motivoBloqueio = null;
        if (alvo == "Blocked")
        {
            motivoBloqueio = MotivosDeBloqueio.FirstOrDefault(m => string.Equals(m, bloqueio, StringComparison.OrdinalIgnoreCase));
            if (motivoBloqueio is null)
                return ResultadoDeItem.Falha(ExecucaoErro.Invalido(
                    $"Informe o motivo do bloqueio. Use: {string.Join(", ", MotivosDeBloqueio)}."));
        }

        // RN-24: item não feito precisa dizer por quê — sai do total e da comissão.
        if (alvo == "Skipped" && string.IsNullOrWhiteSpace(motivoSkip))
            return ResultadoDeItem.Falha(ExecucaoErro.Invalido("Diga por que este item não foi feito."));

        var os = await _db.ServiceOrders.AsNoTracking().FirstOrDefaultAsync(o => o.Id == osId && o.TenantId == tenantId, ct);
        if (os is null) return ResultadoDeItem.Falha(ExecucaoErro.NaoAchou("OS não encontrada."));

        var item = await _orcamento.ItemAsync(tenantId, osId, itemId, ct);
        if (item is null)
            return ResultadoDeItem.Falha(_orcamento.Disponivel
                ? ExecucaoErro.NaoAchou("Item não encontrado nesta OS.")
                : ExecucaoErro.SemOrcamento());

        if (executorId is { } executor)
        {
            var existe = await _db.AppUsers.AnyAsync(u => u.Id == executor && u.TenantId == tenantId && u.IsActive, ct);
            if (!existe) return ResultadoDeItem.Falha(ExecucaoErro.NaoAchou("Executor não encontrado na equipe."));
        }

        var agora = DateTime.UtcNow;
        var ok = await _orcamento.AtualizarExecucaoAsync(tenantId, itemId, alvo, motivoBloqueio,
            alvo == "Skipped" ? motivoSkip : null, executorId, agora, ct);
        if (!ok) return ResultadoDeItem.Falha(ExecucaoErro.Operacao("Não foi possível atualizar o item do orçamento."));

        _log.Log(tenantId, atorId, atorNome ?? "Usuário", "QuoteItem", itemId, "execucao.item_atualizado",
            new
            {
                osId = os.Id, osNumero = os.Number, de = item.Execucao, para = alvo,
                bloqueio = motivoBloqueio, motivoSkip, executorId,
            });

        await _uow.CommitAsync(ct);

        var atualizado = await _orcamento.ItemAsync(tenantId, osId, itemId, ct);
        return new ResultadoDeItem(true, atualizado ?? item);
    }

    // ───────────────────────── reatribuição em lote (EQP-04) ─────────────────────────

    /// <summary>Resultado da reatribuição em lote (<c>POST /api/equipe/{id}/reatribuir-os</c>).</summary>
    /// <param name="Ok">Deu certo.</param>
    /// <param name="Reatribuidas">Quantas OS trocaram de responsável.</param>
    /// <param name="Erro">Erro de negócio.</param>
    public sealed record ResultadoDeReatribuicao(bool Ok, int Reatribuidas, ExecucaoErro? Erro = null)
    {
        public static ResultadoDeReatribuicao Falha(ExecucaoErro erro) => new(false, 0, erro);
    }

    /// <summary>
    /// Passa as OS abertas de um mecânico para outro (mecânico de férias, alguém que saiu). Uma
    /// chamada ao <see cref="IServiceOrderService.AtribuirAsync"/> por OS: é ele que grava o
    /// <c>ActivityLog</c> e publica <c>service_order.assigned</c> — o lote não inventa atribuição.
    ///
    /// Com <paramref name="data"/> informada (no fuso da oficina), limita às OS prometidas para aquele
    /// dia: é o caso real do dia a dia ("o João faltou hoje"). Sem data, move todas as abertas.
    /// </summary>
    public async Task<ResultadoDeReatribuicao> ReatribuirEmLoteAsync(Guid tenantId, Guid deUsuarioId,
        Guid paraUsuarioId, DateOnly? data, Guid? atorId, string? atorNome, CancellationToken ct)
    {
        if (deUsuarioId == paraUsuarioId)
            return ResultadoDeReatribuicao.Falha(ExecucaoErro.Invalido("Escolha uma pessoa diferente para receber as OS."));

        var destino = await _db.AppUsers.AsNoTracking()
            .FirstOrDefaultAsync(u => u.Id == paraUsuarioId && u.TenantId == tenantId, ct);
        if (destino is null)
            return ResultadoDeReatribuicao.Falha(ExecucaoErro.NaoAchou("Pessoa de destino não encontrada na equipe."));
        if (!destino.IsActive)
            return ResultadoDeReatribuicao.Falha(ExecucaoErro.Invalido("A pessoa de destino está inativa."));
        if (!UserRoles.PodeSerResponsavel(destino.Role, destino.AtendeNoPatio))
            return ResultadoDeReatribuicao.Falha(ExecucaoErro.Invalido(
                "Só mecânico ou auxiliar pode receber OS do pátio."));

        var abertos = ServiceOrderStateMachine.Abertos.ToList();
        var consulta = _db.ServiceOrders.AsNoTracking()
            .Where(o => o.TenantId == tenantId && o.LeadMechanicId == deUsuarioId && abertos.Contains(o.Status));

        if (data is { } dia)
        {
            var tz = await _db.Tenants.IgnoreQueryFilters().AsNoTracking()
                .Where(t => t.Id == tenantId).Select(t => t.Timezone).FirstOrDefaultAsync(ct);
            var inicio = FusoHorario.ParaUtc(dia.ToDateTime(TimeOnly.MinValue), tz);
            var fim = FusoHorario.ParaUtc(dia.AddDays(1).ToDateTime(TimeOnly.MinValue), tz);
            consulta = consulta.Where(o => o.PromisedAt != null && o.PromisedAt >= inicio && o.PromisedAt < fim);
        }

        var ids = await consulta.Select(o => o.Id).ToListAsync(ct);
        var movidas = 0;
        foreach (var id in ids)
        {
            var r = await _os.AtribuirAsync(tenantId, id, paraUsuarioId, null, atorId, atorNome, null, ct);
            if (r.Ok) movidas++;
        }

        return new ResultadoDeReatribuicao(true, movidas);
    }

    /// <summary>Fim do dia de hoje no fuso da oficina, em UTC — o corte do filtro "Hoje".</summary>
    private static DateTime FimDoDiaUtc(string? timezone)
    {
        var hojeLocal = FusoHorario.AgoraLocal(timezone).Date;
        return FusoHorario.ParaUtc(hojeLocal.AddDays(1), timezone);
    }
}
