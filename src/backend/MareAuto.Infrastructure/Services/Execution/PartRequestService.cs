using MareAuto.Domain.Abstractions;
using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;
using MareAuto.Domain.Events;
using MareAuto.Infrastructure.Data;
using MareAuto.Infrastructure.Services.ServiceOrders;
using Microsoft.EntityFrameworkCore;

namespace MareAuto.Infrastructure.Services.Execution;

/// <summary>
/// <see cref="IPartRequestService"/> — pedido de peça (EXE-04) e o encadeamento de RN-23:
///
/// <code>
/// pedido Blocking criado  →  pausa o cronômetro de quem pediu  →  T20/T22 (OS em WaitingParts)
///                                                             →  itens Blocked (BlockReason=Part)
/// último Blocking Delivered →  T25 (OS volta a InProgress)     →  itens desbloqueados
/// </code>
///
/// Duas sutilezas que custaram pensamento:
/// <list type="number">
///   <item><b>Os fatos da transição vêm de SQL</b>: a máquina de estados pergunta ao
///   <c>OsBridge</c> do módulo <c>os</c> quantos pedidos bloqueantes estão abertos, e naquele momento
///   o pedido novo ainda está só no <c>ChangeTracker</c> (não foi gravado). Por isso o
///   <c>FatosExtra</c> informa o fato que só este serviço conhece — é exatamente para isso que o
///   campo existe na <c>DadosDaTransicao</c>.</item>
///   <item><b>Cancelar não retoma a OS</b>: "o fornecedor não tem a peça" não é "a peça chegou".
///   O pedido sai da fila, a OS continua em <c>WaitingParts</c> e alguém decide o que fazer —
///   pedir a outro fornecedor ou liberar o carro. Retomar sem peça deixaria o mecânico olhando um
///   serviço que não pode executar.</item>
/// </list>
/// </summary>
public sealed class PartRequestService : IPartRequestService
{
    private readonly AppDbContext _db;
    private readonly IUnitOfWork _uow;
    private readonly IActivityLogger _log;
    private readonly IServiceOrderService _os;
    private readonly IWorkLogService _apontamentos;
    private readonly ExecucaoBridge _orcamento;

    public PartRequestService(AppDbContext db, IUnitOfWork uow, IActivityLogger log, IServiceOrderService os,
        IWorkLogService apontamentos, ExecucaoBridge orcamento)
    {
        _db = db;
        _uow = uow;
        _log = log;
        _os = os;
        _apontamentos = apontamentos;
        _orcamento = orcamento;
    }

    // ───────────────────────── leitura ─────────────────────────

    public Task<PartRequest?> ObterAsync(Guid tenantId, Guid id, CancellationToken ct) =>
        _db.PartRequests.FirstOrDefaultAsync(p => p.Id == id && p.TenantId == tenantId, ct);

    public async Task<IReadOnlyList<PartRequest>> DaOsAsync(Guid tenantId, Guid osId, CancellationToken ct) =>
        await _db.PartRequests.AsNoTracking()
            .Where(p => p.TenantId == tenantId && p.ServiceOrderId == osId)
            .OrderByDescending(p => p.CreatedAt)
            .ToListAsync(ct);

    public async Task<IReadOnlyList<PartRequest>> FilaAsync(Guid tenantId, PartRequestStatus? status, Guid? osId,
        int limite, CancellationToken ct)
    {
        var consulta = _db.PartRequests.AsNoTracking().Where(p => p.TenantId == tenantId);

        if (status is { } s) consulta = consulta.Where(p => p.Status == s);
        else consulta = consulta.Where(p => p.Status == PartRequestStatus.Requested || p.Status == PartRequestStatus.Picked);

        if (osId is { } id) consulta = consulta.Where(p => p.ServiceOrderId == id);

        // Bloqueante primeiro (é carro parado), depois o mais antigo: a fila do estoquista é FIFO
        // dentro da urgência.
        return await consulta
            .OrderByDescending(p => p.Urgency == PartRequestUrgency.Blocking)
            .ThenBy(p => p.CreatedAt)
            .Take(Math.Clamp(limite, 1, 200))
            .ToListAsync(ct);
    }

    public async Task<IReadOnlyDictionary<Guid, PedidosDaOs>> ResumoPorOsAsync(Guid tenantId,
        IReadOnlyCollection<Guid> osIds, CancellationToken ct)
    {
        if (osIds.Count == 0) return new Dictionary<Guid, PedidosDaOs>();

        var ids = osIds.Distinct().ToList();
        var linhas = await _db.PartRequests.AsNoTracking()
            .Where(p => p.TenantId == tenantId && ids.Contains(p.ServiceOrderId))
            .Select(p => new { p.ServiceOrderId, p.Status, p.Urgency })
            .ToListAsync(ct);

        return linhas.GroupBy(l => l.ServiceOrderId).ToDictionary(
            g => g.Key,
            g =>
            {
                var abertos = g.Where(l => l.Status is PartRequestStatus.Requested or PartRequestStatus.Picked).ToList();
                return new PedidosDaOs(
                    abertos.Count,
                    abertos.Count(l => l.Urgency == PartRequestUrgency.Blocking),
                    g.Count());
            });
    }

    // ───────────────────────── criação ─────────────────────────

    public Task<ResultadoDePedido> CriarAsync(NovoPedidoDePeca pedido, CancellationToken ct) =>
        TransacaoDoPatio.NaTransacaoAsync(_db, () => CriarInternoAsync(pedido, ct), r => r.Ok, ct);

    private async Task<ResultadoDePedido> CriarInternoAsync(NovoPedidoDePeca pedido, CancellationToken ct)
    {
        var os = await _db.ServiceOrders.FirstOrDefaultAsync(o => o.Id == pedido.OsId && o.TenantId == pedido.TenantId, ct);
        if (os is null) return ResultadoDePedido.Falha(ExecucaoErro.NaoAchou("OS não encontrada."));
        if (!os.EstaAberta)
            return ResultadoDePedido.Falha(ExecucaoErro.Operacao("Esta OS está encerrada: não é possível pedir peça."));

        if (pedido.Quantidade <= 0)
            return ResultadoDePedido.Falha(ExecucaoErro.Invalido("Informe uma quantidade maior que zero."));

        // Peça do catálogo dá o nome; texto livre vale quando o mecânico não sabe o código (é a
        // situação normal com o carro no elevador). Um dos dois é obrigatório.
        string? descricao = pedido.Descricao?.Trim();
        Part? peca = null;
        if (pedido.PecaId is { } pecaId)
        {
            peca = await _db.Parts.AsNoTracking().FirstOrDefaultAsync(p => p.Id == pecaId && p.TenantId == pedido.TenantId, ct);
            if (peca is null) return ResultadoDePedido.Falha(ExecucaoErro.NaoAchou("Peça não encontrada no catálogo."));
            if (string.IsNullOrWhiteSpace(descricao)) descricao = peca.Name;
        }
        if (string.IsNullOrWhiteSpace(descricao))
            return ResultadoDePedido.Falha(ExecucaoErro.Invalido("Diga qual peça você precisa."));

        if (pedido.QuoteItemId is { } itemId)
        {
            var itens = await _orcamento.ItensAsync(pedido.TenantId, pedido.OsId, ct);
            if (_orcamento.Disponivel && itens.All(i => i.Id != itemId))
                return ResultadoDePedido.Falha(ExecucaoErro.NaoAchou("Este item não é desta OS."));
        }

        var agora = DateTime.UtcNow;
        var novo = new PartRequest
        {
            TenantId = pedido.TenantId,
            ServiceOrderId = pedido.OsId,
            QuoteItemId = pedido.QuoteItemId,
            PartId = pedido.PecaId,
            Description = Corta(descricao, 200)!,
            Quantity = pedido.Quantidade,
            Urgency = pedido.Urgencia,
            Status = PartRequestStatus.Requested,
            ExpectedAt = pedido.Previsao,
            SupplierNote = Corta(pedido.Nota, 200),
            RequestedById = pedido.SolicitanteId,
        };
        _db.PartRequests.Add(novo);

        var bloqueante = pedido.Urgencia == PartRequestUrgency.Blocking;
        string? transicao = null;
        var pausou = false;

        if (bloqueante)
        {
            // RN-23: pausa o cronômetro de quem pediu antes da transição — o tempo esperando peça não
            // é tempo de serviço.
            pausou = await _apontamentos.PausarPorPecaAsync(pedido.TenantId, pedido.OsId, pedido.SolicitanteId, agora, ct) is not null;

            if (os.Status is ServiceOrderStatus.Approved or ServiceOrderStatus.InProgress)
            {
                var r = await _os.AplicarEmAsync(os, ServiceOrderStatus.WaitingParts, new DadosDaTransicao(
                    Papel: pedido.Papel,
                    AtorId: pedido.SolicitanteId,
                    AtorNome: pedido.SolicitanteNome,
                    PecaNome: novo.Description,
                    // O pedido ainda não foi gravado: o fato que a ponte leria por SQL é informado aqui.
                    FatosExtra: f => f with { TemPendenciaDePeca = true }), ct);

                if (!r.Ok) return ResultadoDePedido.Falha(DeOsErro(r.Erro));
                transicao = r.Transicao?.Codigo;

                // Efeito documentado de T20/T22: itens Blocked com BlockReason=Part.
                await _orcamento.BloquearItensAsync(pedido.TenantId, pedido.OsId, pedido.QuoteItemId, "Part", agora, ct);
            }
        }

        // `service_order.parts_requested` não é evento de transição: ninguém o publica por nós.
        var contexto = await _os.ContextoAsync(pedido.TenantId, pedido.OsId, ct);
        if (contexto is not null)
            _db.AddEvent(new ServiceOrderPartsRequestedEvent(
                contexto with { UsuarioNome = pedido.SolicitanteNome ?? contexto.UsuarioNome },
                pedido.SolicitanteId, novo.Description, novo.Quantity, bloqueante));

        _log.Log(pedido.TenantId, pedido.SolicitanteId, pedido.SolicitanteNome ?? "Usuário",
            ExecucaoEventKeys.EntidadePartRequest, novo.Id, "execucao.peca_pedida",
            new
            {
                osId = os.Id, osNumero = os.Number, descricao = novo.Description, quantidade = novo.Quantity,
                urgencia = novo.Urgency.ToString(), pecaId = novo.PartId, quoteItemId = novo.QuoteItemId, transicao,
            });

        await _uow.CommitAsync(ct);
        return new ResultadoDePedido(true, novo, transicao, os.Status, pausou);
    }

    // ───────────────────────── ciclo do pedido ─────────────────────────

    public Task<ResultadoDePedido> AtualizarAsync(AtualizacaoDePedido pedido, CancellationToken ct) =>
        TransacaoDoPatio.NaTransacaoAsync(_db, () => AtualizarInternoAsync(pedido, ct), r => r.Ok, ct);

    private async Task<ResultadoDePedido> AtualizarInternoAsync(AtualizacaoDePedido pedido, CancellationToken ct)
    {
        var atual = await _db.PartRequests.FirstOrDefaultAsync(p => p.Id == pedido.PedidoId && p.TenantId == pedido.TenantId, ct);
        if (atual is null) return ResultadoDePedido.Falha(ExecucaoErro.NaoAchou("Pedido de peça não encontrado."));

        if (atual.Status == pedido.Status)
        {
            // Idempotente: dois toques no mesmo botão da fila não viram dois eventos.
            if (!string.IsNullOrWhiteSpace(pedido.Nota)) atual.SupplierNote = Corta(pedido.Nota, 200);
            if (pedido.Previsao is not null) atual.ExpectedAt = pedido.Previsao;
            await _uow.CommitAsync(ct);
            return new ResultadoDePedido(true, atual);
        }

        if (!PodeIr(atual.Status, pedido.Status))
            return ResultadoDePedido.Falha(ExecucaoErro.Operacao(
                $"Não é possível mudar o pedido de {Nome(atual.Status)} para {Nome(pedido.Status)}."));

        var os = await _db.ServiceOrders.FirstOrDefaultAsync(o => o.Id == atual.ServiceOrderId && o.TenantId == pedido.TenantId, ct);
        if (os is null) return ResultadoDePedido.Falha(ExecucaoErro.NaoAchou("OS do pedido não encontrada."));

        var agora = DateTime.UtcNow;
        var eraBloqueanteAberto = atual.BloqueiaAOs;

        atual.Status = pedido.Status;
        atual.HandledById = pedido.AtorId;
        atual.HandledAt = agora;
        if (!string.IsNullOrWhiteSpace(pedido.Nota)) atual.SupplierNote = Corta(pedido.Nota, 200);
        if (pedido.Previsao is not null) atual.ExpectedAt = pedido.Previsao;

        string? transicao = null;

        if (pedido.Status == PartRequestStatus.Delivered)
        {
            var outrosBloqueantes = await _db.PartRequests
                .Where(p => p.TenantId == pedido.TenantId && p.ServiceOrderId == atual.ServiceOrderId
                            && p.Id != atual.Id && p.Urgency == PartRequestUrgency.Blocking
                            && (p.Status == PartRequestStatus.Requested || p.Status == PartRequestStatus.Picked))
                .CountAsync(ct);

            var ultimoBloqueante = eraBloqueanteAberto && outrosBloqueantes == 0;

            if (ultimoBloqueante && os.Status == ServiceOrderStatus.WaitingParts)
            {
                var r = await _os.AplicarEmAsync(os, ServiceOrderStatus.InProgress, new DadosDaTransicao(
                    Papel: pedido.Papel,
                    AtorId: pedido.AtorId,
                    AtorNome: pedido.AtorNome,
                    PecaNome: atual.Description,
                    FatosExtra: f => f with { PecasResolvidas = true }), ct);

                if (!r.Ok) return ResultadoDePedido.Falha(DeOsErro(r.Erro));
                transicao = r.Transicao?.Codigo;

                // Efeito de T25: itens desbloqueados. Voltam para InProgress porque a OS retomou.
                await _orcamento.DesbloquearItensAsync(pedido.TenantId, atual.ServiceOrderId, "InProgress", agora, ct);
            }
            else
            {
                // Sem transição (pedido normal, ou OS que nunca parou) o aviso é nosso: o mecânico
                // precisa saber que a peça está na bancada.
                if (atual.QuoteItemId is { } itemId)
                    await _orcamento.DesbloquearItensAsync(pedido.TenantId, atual.ServiceOrderId, "InProgress", agora, ct);

                var contexto = await _os.ContextoAsync(pedido.TenantId, atual.ServiceOrderId, ct);
                if (contexto is not null)
                    _db.AddEvent(new ServiceOrderPartsReceivedEvent(
                        contexto with { UsuarioNome = pedido.AtorNome ?? contexto.UsuarioNome },
                        pedido.AtorId, atual.Description));
            }
        }

        _log.Log(pedido.TenantId, pedido.AtorId, pedido.AtorNome ?? "Usuário",
            ExecucaoEventKeys.EntidadePartRequest, atual.Id, "execucao.peca_atualizada",
            new
            {
                osId = atual.ServiceOrderId, osNumero = os.Number, status = atual.Status.ToString(),
                descricao = atual.Description, nota = atual.SupplierNote, previsao = atual.ExpectedAt, transicao,
            });

        await _uow.CommitAsync(ct);
        return new ResultadoDePedido(true, atual, transicao, os.Status);
    }

    public async Task<bool> VincularEstoqueAsync(Guid tenantId, Guid pedidoId, Guid? stockMovementId,
        Guid? purchaseOrderItemId, DateOnly? previsao, string? notaDoFornecedor, CancellationToken ct)
    {
        var pedido = await _db.PartRequests.FirstOrDefaultAsync(p => p.Id == pedidoId && p.TenantId == tenantId, ct);
        if (pedido is null) return false;

        if (stockMovementId is not null) pedido.StockMovementId = stockMovementId;
        if (purchaseOrderItemId is not null) pedido.PurchaseOrderItemId = purchaseOrderItemId;
        if (previsao is not null) pedido.ExpectedAt = previsao;
        if (!string.IsNullOrWhiteSpace(notaDoFornecedor)) pedido.SupplierNote = Corta(notaDoFornecedor, 200);

        await _uow.CommitAsync(ct);
        return true;
    }

    // ───────────────────────── regras ─────────────────────────

    /// <summary>
    /// Ciclo do pedido (DOMINIO §2.8): só para frente. <c>Delivered</c> e <c>Cancelled</c> são finais
    /// — "desentregar" uma peça que já está na mão do mecânico não é operação de sistema, é conversa.
    /// </summary>
    public static bool PodeIr(PartRequestStatus de, PartRequestStatus para) => de switch
    {
        PartRequestStatus.Requested => para is PartRequestStatus.Picked or PartRequestStatus.Delivered or PartRequestStatus.Cancelled,
        PartRequestStatus.Picked => para is PartRequestStatus.Delivered or PartRequestStatus.Cancelled,
        _ => false,
    };

    private static string Nome(PartRequestStatus s) => s switch
    {
        PartRequestStatus.Requested => "pedida",
        PartRequestStatus.Picked => "separada",
        PartRequestStatus.Delivered => "entregue",
        PartRequestStatus.Cancelled => "cancelada",
        _ => s.ToString(),
    };

    private static ExecucaoErro DeOsErro(OsErro? erro) => new(
        erro?.Code ?? ExecucaoErro.Codigos.TransicaoInvalida,
        erro?.Mensagem ?? "Não foi possível mudar o status da OS.",
        erro?.Motivos,
        SemPermissao: erro?.SemPermissao ?? false);

    private static string? Corta(string? valor, int max)
    {
        if (string.IsNullOrWhiteSpace(valor)) return null;
        var limpo = valor.Trim();
        return limpo.Length <= max ? limpo : limpo[..max];
    }
}
