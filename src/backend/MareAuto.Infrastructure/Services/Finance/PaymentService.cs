using MareAuto.Domain.Abstractions;
using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;
using MareAuto.Domain.Events;
using MareAuto.Infrastructure.Data;
using MareAuto.Infrastructure.Services.ServiceOrders;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace MareAuto.Infrastructure.Services.Finance;

/// <summary>
/// Recebimentos (FIN-01) e a derivação de <c>ServiceOrder.PaymentStatus</c> (RN-26).
///
/// DUAS DECISÕES QUE EXPLICAM O RESTO:
///
/// 1. <b>O estorno é uma linha nova</b>, não a exclusão da antiga: o original vira
///    <c>Refunded</c> e nasce um <c>Payment</c> de <c>Refund</c> com o motivo. É o que faz o recibo e
///    a conciliação manual (sem PSP na v1 — INTEGRACOES §7) baterem com o extrato do banco, onde as
///    duas pernas aparecem.
///
/// 2. <b>O <c>PaymentStatus</c> é sempre DERIVADO</b>, nunca escrito à mão: <see cref="Derivar"/> é o
///    único lugar que decide Pending/Partial/Paid/Later/NotApplicable. A entrega (RN-26) lê
///    <c>PaidTotal</c> e esse status; se cada caminho de pagamento derivasse por conta própria, a
///    entrega passaria a depender de qual tela recebeu o dinheiro.
///
/// A escrita no agregado da OS vai pela porta <c>IServiceOrderService.AtualizarPagamentoAsync</c>
/// (PLANO §3.6). A porta é OPCIONAL no construtor: sem <c>AddOs()</c> registrado o serviço ainda
/// funciona, escrevendo os dois campos derivados na OS carregada aqui — nunca o <c>Status</c>, que é
/// só da máquina de estados.
/// </summary>
public sealed class PaymentService : IPaymentService
{
    /// <summary>Quantas OS prontas sem pagamento o resumo do dia lista (a lista é para agir, não para auditar).</summary>
    public const int TetoDeProntasSemPagamento = 50;

    private readonly AppDbContext _db;
    private readonly IUnitOfWork _uow;
    private readonly IActivityLogger _log;
    private readonly FinancePix _pix;
    private readonly IServiceOrderService? _os;
    private readonly OsLinks? _links;
    private readonly ILogger<PaymentService> _logger;

    public PaymentService(AppDbContext db, IUnitOfWork uow, IActivityLogger log, FinancePix pix,
        ILogger<PaymentService> logger, IServiceOrderService? os = null, OsLinks? links = null)
    {
        _db = db;
        _uow = uow;
        _log = log;
        _pix = pix;
        _logger = logger;
        _os = os;
        _links = links;
    }

    // ───────────────────────── registrar ─────────────────────────

    public async Task<(Payment? Pagamento, FinanceErro? Erro)> RegistrarAsync(PedidoDePagamento pedido, CancellationToken ct)
    {
        if (pedido.Kind == PaymentKind.Refund)
            return (null, new FinanceErro(CodigosDoFinanceiro.OperacaoInvalida,
                "Estorno não é registrado como pagamento. Use Estornar no pagamento original."));

        var valor = Math.Round(pedido.Valor, 2, MidpointRounding.AwayFromZero);
        if (valor <= 0m)
            return (null, new FinanceErro(CodigosDoFinanceiro.Validacao, "Informe um valor maior que zero."));

        var parcelas = Math.Clamp(pedido.Parcelas <= 0 ? 1 : pedido.Parcelas, 1, 12);
        if (parcelas > 1 && pedido.Method != PaymentMethod.Credit)
            return (null, new FinanceErro(CodigosDoFinanceiro.Validacao,
                "Só o cartão de crédito aceita parcelamento. Para as outras formas, informe 1 parcela."));

        if (pedido.TaxaPercent is { } taxa && (taxa < 0m || taxa > 100m))
            return (null, new FinanceErro(CodigosDoFinanceiro.Validacao, "A taxa precisa estar entre 0 % e 100 %."));

        var os = await _db.ServiceOrders.FirstOrDefaultAsync(o => o.Id == pedido.OsId && o.TenantId == pedido.TenantId, ct);
        if (os is null) return (null, new FinanceErro(CodigosDoFinanceiro.NaoEncontrado, "OS não encontrada."));

        if (os.Status == ServiceOrderStatus.Cancelled)
            return (null, new FinanceErro(CodigosDoFinanceiro.OperacaoInvalida,
                "Esta OS está cancelada. Para devolver um sinal pago, use Estornar no pagamento."));

        Receivable? parcela = null;
        if (pedido.ReceivableId is { } parcelaId)
        {
            parcela = await _db.Receivables.FirstOrDefaultAsync(r => r.Id == parcelaId && r.TenantId == pedido.TenantId, ct);
            if (parcela is null)
                return (null, new FinanceErro(CodigosDoFinanceiro.NaoEncontrado, "Parcela não encontrada."));
            if (parcela.Status == ReceivableStatus.Cancelled)
                return (null, new FinanceErro(CodigosDoFinanceiro.OperacaoInvalida, "Esta parcela foi cancelada."));
            if (parcela.Saldo <= 0m)
                return (null, new FinanceErro(CodigosDoFinanceiro.OperacaoInvalida, "Esta parcela já está quitada."));
        }

        var pagamento = new Payment
        {
            TenantId = pedido.TenantId,
            ServiceOrderId = os.Id,
            CustomerId = os.CustomerId,
            ReceivableId = parcela?.Id,
            Kind = pedido.Kind,
            Method = pedido.Method,
            Amount = valor,
            Installments = parcelas,
            FeePercent = pedido.TaxaPercent is > 0m ? pedido.TaxaPercent : null,
            // Troco é dinheiro que SAI da gaveta e não abate o saldo: fica registrado para o
            // fechamento de caixa (FIN-05, P2) conferir a gaveta física.
            ChangeGiven = pedido.Method == PaymentMethod.Cash && pedido.Troco is > 0m ? pedido.Troco : null,
            PaidAt = pedido.PagoEm ?? DateTime.UtcNow,
            Reference = Corta(pedido.Referencia, 80),
            Status = PaymentRecordStatus.Paid,
            ReceivedById = pedido.AtorId,
            Notes = Corta(pedido.Observacao, 500),
            PaymentChargeId = pedido.PaymentChargeId,
            // Comprovante do "pagamento externo": o dinheiro entrou por fora do sistema e o papel
            // fica anexado quando existe. Opcional de propósito — exigir foto no balcão trava a fila.
            ReceiptFileKey = Corta(pedido.ComprovanteChave, 400),
        };
        pagamento.RecalcularLiquido();
        _db.Payments.Add(pagamento);

        // A parcela recebe a baixa na mesma transação; o status dela é derivado por RecalcularStatus.
        if (parcela is not null)
        {
            parcela.PaidAmount = Math.Round(parcela.PaidAmount + valor, 2, MidpointRounding.AwayFromZero);
            parcela.RecalcularStatus(DateOnly.FromDateTime(DateTime.UtcNow));
        }

        var situacao = await AplicarNaOsAsync(os, ct);

        _log.Log(os.TenantId, pedido.AtorId, pedido.AtorNome ?? "Usuário", FinanceiroEventKeys.EntidadePagamento,
            pagamento.Id, "pagamento.registrado", new
            {
                osId = os.Id,
                osNumero = os.Number,
                tipo = pagamento.Kind.ToString(),
                forma = pagamento.Method.ToString(),
                valor = pagamento.Amount,
                parcelas = pagamento.Installments,
                liquido = pagamento.NetAmount,
                parcelaId = parcela?.Id,
                situacao = situacao.ToString(),
            });

        _db.AddEvent(new PaymentReceivedEvent(pagamento, os.Number, FinanceTextos.Forma(pagamento.Method), Link(os)));

        await _uow.CommitAsync(ct);
        return (pagamento, null);
    }

    // ───────────────────────── estornar ─────────────────────────

    public async Task<(Payment? Estorno, FinanceErro? Erro)> EstornarAsync(Guid tenantId, Guid pagamentoId, string motivo,
        Guid? atorId, string? atorNome, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(motivo) || motivo.Trim().Length < 3)
            return (null, new FinanceErro(CodigosDoFinanceiro.Validacao, "Diga o motivo do estorno — ele fica no histórico."));

        var original = await _db.Payments.FirstOrDefaultAsync(p => p.Id == pagamentoId && p.TenantId == tenantId, ct);
        if (original is null) return (null, new FinanceErro(CodigosDoFinanceiro.NaoEncontrado, "Pagamento não encontrado."));

        if (original.Kind == PaymentKind.Refund)
            return (null, new FinanceErro(CodigosDoFinanceiro.OperacaoInvalida, "Esta linha já é um estorno."));
        if (original.Status != PaymentRecordStatus.Paid)
            return (null, new FinanceErro(CodigosDoFinanceiro.OperacaoInvalida,
                $"Este pagamento está {FinanceTextos.SituacaoDoPagamento(original.Status).ToLowerInvariant()} e não pode ser estornado de novo."));

        var os = await _db.ServiceOrders.FirstOrDefaultAsync(o => o.Id == original.ServiceOrderId && o.TenantId == tenantId, ct);
        if (os is null) return (null, new FinanceErro(CodigosDoFinanceiro.NaoEncontrado, "OS do pagamento não encontrada."));

        original.Status = PaymentRecordStatus.Refunded;

        var estorno = new Payment
        {
            TenantId = tenantId,
            ServiceOrderId = original.ServiceOrderId,
            CustomerId = original.CustomerId,
            ReceivableId = original.ReceivableId,
            RefundOfPaymentId = original.Id,
            Kind = PaymentKind.Refund,
            Method = original.Method,
            Amount = original.Amount,
            Installments = 1,
            PaidAt = DateTime.UtcNow,
            Status = PaymentRecordStatus.Paid,
            ReceivedById = atorId,
            Notes = Corta(motivo.Trim(), 500),
        };
        estorno.RecalcularLiquido();
        _db.Payments.Add(estorno);

        // O estorno devolve o dinheiro da parcela também: ela volta a ficar em aberto.
        if (original.ReceivableId is { } parcelaId)
        {
            var parcela = await _db.Receivables.FirstOrDefaultAsync(r => r.Id == parcelaId && r.TenantId == tenantId, ct);
            if (parcela is not null && parcela.Status != ReceivableStatus.Cancelled)
            {
                parcela.PaidAmount = Math.Max(0m, Math.Round(parcela.PaidAmount - original.Amount, 2, MidpointRounding.AwayFromZero));
                parcela.RecalcularStatus(DateOnly.FromDateTime(DateTime.UtcNow));
            }
        }

        var situacao = await AplicarNaOsAsync(os, ct);

        _log.Log(tenantId, atorId, atorNome ?? "Usuário", FinanceiroEventKeys.EntidadePagamento, estorno.Id,
            "pagamento.estornado", new
            {
                pagamentoOriginalId = original.Id,
                osId = os.Id,
                osNumero = os.Number,
                valor = estorno.Amount,
                motivo = estorno.Notes,
                situacao = situacao.ToString(),
            }, highlight: true);

        // Sem evento: o estorno não é notícia para o cliente (ele já sabe — pediu), e um
        // `payment.received` aqui mandaria "recebemos R$ 300" justamente quando o dinheiro voltou.
        await _uow.CommitAsync(ct);
        return (estorno, null);
    }

    // ───────────────────────── derivação ─────────────────────────

    public async Task<PaymentStatus> RecalcularAsync(Guid tenantId, Guid osId, CancellationToken ct)
    {
        var os = await _db.ServiceOrders.FirstOrDefaultAsync(o => o.Id == osId && o.TenantId == tenantId, ct);
        if (os is null) return PaymentStatus.NotApplicable;
        return await AplicarNaOsAsync(os, ct, commitarPelaPorta: false);
    }

    /// <summary>
    /// Soma os pagamentos válidos, deriva a situação e grava os dois campos na OS.
    /// Com <paramref name="commitarPelaPorta"/> usa <c>IServiceOrderService.AtualizarPagamentoAsync</c>
    /// (que faz um <c>SaveChanges</c> dentro da transação em curso); sem ela, escreve na entidade já
    /// rastreada e deixa o commit para quem chamou.
    /// </summary>
    private async Task<PaymentStatus> AplicarNaOsAsync(ServiceOrder os, CancellationToken ct, bool commitarPelaPorta = true)
    {
        var financeiroLigado = await FinanceiroLigadoAsync(os.TenantId, ct);

        // As linhas recém-adicionadas ainda não estão no banco: a soma sai do ChangeTracker + banco.
        var persistidos = await _db.Payments.AsNoTracking()
            .Where(p => p.TenantId == os.TenantId && p.ServiceOrderId == os.Id)
            .Select(p => new { p.Id, p.Kind, p.Status, p.Amount })
            .ToListAsync(ct);

        var locais = _db.ChangeTracker.Entries<Payment>()
            .Where(e => e.Entity.TenantId == os.TenantId && e.Entity.ServiceOrderId == os.Id)
            .Select(e => new { e.Entity.Id, e.Entity.Kind, e.Entity.Status, e.Entity.Amount })
            .ToList();

        // O estado local vence o persistido (o estorno acabou de marcar o original como Refunded).
        var todos = locais.Concat(persistidos.Where(p => locais.All(l => l.Id != p.Id))).ToList();

        var pago = todos
            .Where(p => p.Status == PaymentRecordStatus.Paid && p.Kind != PaymentKind.Refund)
            .Sum(p => p.Amount);
        pago = Math.Round(pago, 2, MidpointRounding.AwayFromZero);

        var temParcelaAberta = await TemParcelaAbertaAsync(os.TenantId, os.Id, ct);
        var situacao = Derivar(os.Total, pago, temParcelaAberta, financeiroLigado);

        if (_os is not null && commitarPelaPorta)
        {
            await _os.AtualizarPagamentoAsync(os.TenantId, os.Id, pago, situacao, ct);
        }
        else
        {
            // Dois campos DERIVADOS (DOMINIO §2.6), não o Status: a máquina de estados segue a única
            // dona das transições (nota 8 das armadilhas).
            os.PaidTotal = pago;
            os.PaymentStatus = situacao;
        }

        return situacao;
    }

    /// <summary>
    /// A regra de RN-26 numa função pura, para o teste travá-la sem banco:
    /// módulo desligado → <c>NotApplicable</c>; saldo zerado → <c>Paid</c>; parcela em aberto →
    /// <c>Later</c>; algo pago → <c>Partial</c>; nada pago → <c>Pending</c>.
    ///
    /// A ORDEM importa: <c>Later</c> vem antes de <c>Partial</c> porque uma OS entregue com acordo e
    /// metade paga é "pagar depois" para a oficina, não "pago em parte" — é o acordo que explica por
    /// que o carro saiu.
    /// </summary>
    public static PaymentStatus Derivar(decimal total, decimal pago, bool temParcelaAberta, bool financeiroLigado)
    {
        if (!financeiroLigado) return PaymentStatus.NotApplicable;
        if (pago >= total) return PaymentStatus.Paid;
        if (temParcelaAberta) return PaymentStatus.Later;
        return pago > 0m ? PaymentStatus.Partial : PaymentStatus.Pending;
    }

    // ───────────────────────── consultas ─────────────────────────

    public async Task<SaldoDaOs?> SaldoAsync(Guid tenantId, Guid osId, CancellationToken ct)
    {
        var os = await _db.ServiceOrders.AsNoTracking().FirstOrDefaultAsync(o => o.Id == osId && o.TenantId == tenantId, ct);
        if (os is null) return null;

        var settings = await SettingsAsync(tenantId, ct);

        var pagamentos = await _db.Payments.AsNoTracking()
            .Where(p => p.TenantId == tenantId && p.ServiceOrderId == osId)
            .OrderByDescending(p => p.PaidAt)
            .ToListAsync(ct);

        var parcelas = await _db.Receivables.AsNoTracking()
            .Where(r => r.TenantId == tenantId && r.ServiceOrderId == osId)
            .OrderBy(r => r.DueDate).ThenBy(r => r.InstallmentNumber)
            .ToListAsync(ct);

        var pago = Math.Round(pagamentos.Where(p => p.ContaNoPago).Sum(p => p.Amount), 2, MidpointRounding.AwayFromZero);
        var saldo = Math.Max(0m, Math.Round(os.Total - pago, 2, MidpointRounding.AwayFromZero));
        var temParcelaAberta = parcelas.Any(r => r.EstaAberta);
        var situacao = Derivar(os.Total, pago, temParcelaAberta, settings.FinanceEnabled);

        // Sinal (ORC-07): percentual do total que ainda falta receber ANTES de executar. Já pago, é 0.
        var sinalPercent = settings.DepositPercentForParts;
        var sinalBruto = sinalPercent > 0m
            ? Math.Round(os.Total * sinalPercent / 100m, 2, MidpointRounding.AwayFromZero)
            : 0m;
        var sinalPago = pagamentos.Where(p => p.ContaNoPago && p.Kind == PaymentKind.Advance).Sum(p => p.Amount);
        var sinalValor = Math.Max(0m, Math.Min(sinalBruto - sinalPago, saldo));

        return new SaldoDaOs(os, pago, saldo, situacao, pagamentos, parcelas, sinalPercent, sinalValor);
    }

    public async Task<ResumoDoDia> ResumoAsync(Guid tenantId, DateOnly dia, CancellationToken ct)
    {
        var tenant = await _db.Tenants.IgnoreQueryFilters().AsNoTracking()
            .FirstOrDefaultAsync(t => t.Id == tenantId, ct);

        // "Recebido no dia" é o dia LOCAL da oficina: as 21h de uma sexta em Fortaleza não podem
        // cair no sábado só porque o banco guarda UTC.
        var inicioLocal = dia.ToDateTime(TimeOnly.MinValue);
        var deUtc = Common.FusoHorario.ParaUtc(inicioLocal, tenant?.Timezone);
        var ateUtc = Common.FusoHorario.ParaUtc(inicioLocal.AddDays(1), tenant?.Timezone);

        var doDia = await _db.Payments.AsNoTracking()
            .Where(p => p.TenantId == tenantId && p.PaidAt >= deUtc && p.PaidAt < ateUtc)
            .Select(p => new { p.Kind, p.Status, p.Method, p.Amount, p.NetAmount })
            .ToListAsync(ct);

        var recebidos = doDia.Where(p => p.Kind != PaymentKind.Refund && p.Status != PaymentRecordStatus.Cancelled).ToList();
        var estornos = doDia.Where(p => p.Kind == PaymentKind.Refund).Sum(p => p.Amount);

        var porForma = recebidos
            .GroupBy(p => p.Method)
            .Select(g => new RecebidoPorForma(g.Key,
                Math.Round(g.Sum(p => p.Amount), 2, MidpointRounding.AwayFromZero),
                Math.Round(g.Sum(p => p.NetAmount), 2, MidpointRounding.AwayFromZero),
                g.Count()))
            .OrderByDescending(f => f.Bruto)
            .ToList();

        var abertas = await _db.Receivables.AsNoTracking()
            .Where(r => r.TenantId == tenantId && (r.Status == ReceivableStatus.Pending || r.Status == ReceivableStatus.Overdue))
            .Select(r => new { r.Amount, r.PaidAmount, r.DueDate })
            .ToListAsync(ct);

        var aReceber = Math.Round(abertas.Sum(r => Math.Max(0m, r.Amount - r.PaidAmount)), 2, MidpointRounding.AwayFromZero);
        var vencidas = abertas.Where(r => r.DueDate < dia).ToList();
        var vencido = Math.Round(vencidas.Sum(r => Math.Max(0m, r.Amount - r.PaidAmount)), 2, MidpointRounding.AwayFromZero);

        var prontas = await ProntasSemPagamentoAsync(tenantId, ct);

        var periodo = $"{dia.Year:D4}-{dia.Month:D2}";
        var comissoes = await _db.Commissions.AsNoTracking()
            .Where(c => c.TenantId == tenantId && c.Period == periodo && c.Status == CommissionStatus.Pending)
            .SumAsync(c => (decimal?)c.Amount, ct) ?? 0m;

        return new ResumoDoDia(
            dia,
            Math.Round(recebidos.Sum(p => p.Amount), 2, MidpointRounding.AwayFromZero),
            Math.Round(recebidos.Sum(p => p.NetAmount), 2, MidpointRounding.AwayFromZero),
            Math.Round(estornos, 2, MidpointRounding.AwayFromZero),
            porForma,
            aReceber,
            vencido,
            vencidas.Count,
            prontas,
            Math.Round(comissoes, 2, MidpointRounding.AwayFromZero));
    }

    /// <summary>
    /// OS em <c>Ready</c> com saldo — a lista que a recepção precisa ver ANTES de entregar o carro.
    /// Lê o <c>PaidTotal</c> gravado na OS (e não a soma dos pagamentos) de propósito: é o mesmo
    /// número que a entrega vai conferir em RN-26, então a lista nunca discorda do bloqueio.
    /// </summary>
    private async Task<IReadOnlyList<OsProntaSemPagamento>> ProntasSemPagamentoAsync(Guid tenantId, CancellationToken ct)
    {
        var prontas = await _db.ServiceOrders.AsNoTracking()
            .Where(o => o.TenantId == tenantId && o.Status == ServiceOrderStatus.Ready
                        && o.Total > o.PaidTotal && o.PaymentStatus != PaymentStatus.Later)
            .OrderBy(o => o.ReadyAt)
            .Take(TetoDeProntasSemPagamento)
            .Select(o => new { o.Id, o.Number, o.CustomerId, o.Total, o.PaidTotal, o.ReadyAt })
            .ToListAsync(ct);

        if (prontas.Count == 0) return [];

        var clienteIds = prontas.Select(o => o.CustomerId).Distinct().ToList();
        var nomes = await _db.Customers.AsNoTracking()
            .Where(c => clienteIds.Contains(c.Id))
            .Select(c => new { c.Id, c.Name })
            .ToDictionaryAsync(c => c.Id, c => c.Name, ct);

        return prontas.Select(o => new OsProntaSemPagamento(
            o.Id, o.Number,
            nomes.TryGetValue(o.CustomerId, out var nome) ? nome : "Cliente",
            o.Total,
            Math.Max(0m, Math.Round(o.Total - o.PaidTotal, 2, MidpointRounding.AwayFromZero)),
            o.ReadyAt)).ToList();
    }

    // ───────────────────────── utilitários ─────────────────────────

    private async Task<bool> TemParcelaAbertaAsync(Guid tenantId, Guid osId, CancellationToken ct)
    {
        // Inclui as parcelas ainda não persistidas (o "pagar depois" cria e deriva na mesma transação).
        var locais = _db.ChangeTracker.Entries<Receivable>()
            .Select(e => e.Entity)
            .Where(r => r.TenantId == tenantId && r.ServiceOrderId == osId)
            .ToList();

        if (locais.Any(r => r.EstaAberta)) return true;

        var idsLocais = locais.Select(r => r.Id).ToList();
        return await _db.Receivables.AsNoTracking().AnyAsync(r =>
            r.TenantId == tenantId && r.ServiceOrderId == osId && !idsLocais.Contains(r.Id)
            && (r.Status == ReceivableStatus.Pending || r.Status == ReceivableStatus.Overdue), ct);
    }

    private async Task<bool> FinanceiroLigadoAsync(Guid tenantId, CancellationToken ct) =>
        (await SettingsAsync(tenantId, ct)).FinanceEnabled;

    private async Task<TenantSettings> SettingsAsync(Guid tenantId, CancellationToken ct) =>
        await _db.TenantSettings.IgnoreQueryFilters().AsNoTracking().FirstOrDefaultAsync(s => s.TenantId == tenantId, ct)
        ?? new TenantSettings { TenantId = tenantId };

    /// <summary>Link público da OS (vai no recibo da mensagem); <c>null</c> sem o módulo <c>os</c> registrado.</summary>
    private string? Link(ServiceOrder os)
    {
        if (_links is null) return null;
        try { return _links.Acompanhamento(os); }
        catch (Exception ex)
        {
            // Sem chave de assinatura configurada o link não sai; a mensagem vale mesmo sem recibo.
            _logger.LogWarning(ex, "Não deu para montar o link público da OS {OsId} no recibo do pagamento.", os.Id);
            return null;
        }
    }

    internal static string? Corta(string? valor, int max)
    {
        if (string.IsNullOrWhiteSpace(valor)) return null;
        var limpo = valor.Trim();
        return limpo.Length <= max ? limpo : limpo[..max];
    }

    /// <summary>PIX do saldo da OS — usado pelo endpoint e pelos avisos. Delega ao <see cref="FinancePix"/>.</summary>
    public Task<Payments.PixPayload?> PixAsync(Guid tenantId, decimal valor, int osNumero, CancellationToken ct) =>
        _pix.MontarAsync(tenantId, valor, osNumero, ct);
}
