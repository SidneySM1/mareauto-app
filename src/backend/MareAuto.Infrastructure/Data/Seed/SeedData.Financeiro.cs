using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace MareAuto.Infrastructure.Data.Seed;

/// <summary>
/// Seed do módulo financeiro. Só no tenant demo — uma oficina nova nasce sem pagamento nenhum, e é
/// isso que está certo: pagamento é consequência de entrega.
///
/// NÃO LIGA A FLAG <c>FinanceEnabled</c> de propósito. O roteiro de smoke test (PLANO §4.2, passo 10)
/// pede exatamente o contrário: "ligar Financeiro → entrega exige pagamento; desligar → toggle
/// informativo". Quem liga o módulo é Configurações › Módulos. O que este hook faz é deixar os dados
/// PRONTOS para que, no instante em que alguém liga a flag, a tela abra com recebimentos do dia,
/// parcelas vencidas e comissões do período — em vez de três estados vazios que não ensinam nada.
///
/// IDEMPOTENTE (o hook <c>Demo</c> roda a CADA arranque com <c>Seed:Demo=true</c>): se o tenant já tem
/// algum <c>Payment</c>, sai sem tocar em nada.
///
/// As OS vêm do módulo <c>os</c> e os itens do <c>orcamento</c>; nenhum dos dois é editado aqui. Sem
/// OS entregues o hook não inventa nada e simplesmente não semeia.
/// </summary>
public static partial class SeedData
{
    /// <summary>Registrado em <c>AddFinanceiro()</c>; guarda contra registro duplicado.</summary>
    private static bool _hooksFinanceiroRegistrados;

    public static void RegistrarHooksFinanceiro()
    {
        if (_hooksFinanceiroRegistrados) return;
        _hooksFinanceiroRegistrados = true;
        Demo.Add(SeedFinanceiroDemoAsync);
    }

    /// <summary>Quantas OS entregues (as mais recentes) ganham pagamento na demonstração.</summary>
    public const int OsComPagamentoDemo = 24;

    /// <summary>
    /// Formas que se alternam nas OS pagas, na proporção que uma oficina de bairro vê de verdade:
    /// PIX na frente, dinheiro e cartão depois.
    /// </summary>
    private static readonly (PaymentMethod Metodo, int Parcelas, decimal? Taxa)[] FormasDemo =
    [
        (PaymentMethod.Pix, 1, null),
        (PaymentMethod.Cash, 1, null),
        (PaymentMethod.Credit, 2, 3.49m),
        (PaymentMethod.Pix, 1, null),
        (PaymentMethod.Debit, 1, 1.99m),
        (PaymentMethod.Credit, 4, 4.99m),
        (PaymentMethod.Transfer, 1, null),
        (PaymentMethod.Pix, 1, null),
    ];

    /// <summary>
    /// Acordos de "pagar depois" na demonstração: (dias até o vencimento, parcelas, quanto já foi
    /// pago em %). O primeiro é a parcela VENCIDA que alimenta o painel de inadimplência e o
    /// <c>receivable.overdue</c> no primeiro dia de uso.
    /// </summary>
    private static readonly (int DiasAteVencer, int Parcelas, decimal PagoPercent, int AvisosEnviados)[] AcordosDemo =
    [
        (-12, 1, 0m, 1),
        (-3, 2, 0m, 0),
        (10, 3, 0m, 0),
        (20, 2, 50m, 0),
    ];

    public static async Task SeedFinanceiroDemoAsync(AppDbContext db, Guid tenantId, CancellationToken ct)
    {
        var jaTem = await db.Payments.IgnoreQueryFilters().AnyAsync(p => p.TenantId == tenantId, ct);
        if (jaTem) return;

        var entregues = await db.ServiceOrders.IgnoreQueryFilters().AsNoTracking()
            .Where(o => o.TenantId == tenantId && o.Status == ServiceOrderStatus.Delivered
                        && o.DeliveredAt != null && o.Total > 0m)
            .OrderByDescending(o => o.DeliveredAt)
            .Take(OsComPagamentoDemo)
            .Select(o => new { o.Id, o.Number, o.CustomerId, o.Total, o.DeliveredAt, o.LeadMechanicId })
            .ToListAsync(ct);
        if (entregues.Count == 0) return;

        var financeiro = await db.AppUsers.IgnoreQueryFilters().AsNoTracking()
            .Where(u => u.TenantId == tenantId && u.Role == UserRole.Finance)
            .Select(u => (Guid?)u.Id)
            .FirstOrDefaultAsync(ct);
        var gerente = await db.AppUsers.IgnoreQueryFilters().AsNoTracking()
            .Where(u => u.TenantId == tenantId && u.Role == UserRole.Manager)
            .Select(u => (Guid?)u.Id)
            .FirstOrDefaultAsync(ct);

        var hoje = DateOnly.FromDateTime(DateTime.UtcNow);
        var pagamentos = new List<Payment>();
        var parcelas = new List<Receivable>();

        // As primeiras OS da lista (as mais recentes) ficam com acordo de "pagar depois"; o resto
        // sai quitado. É essa mistura que faz as três telas do módulo abrirem com conteúdo.
        for (var i = 0; i < entregues.Count; i++)
        {
            var os = entregues[i];
            var entregueEm = os.DeliveredAt!.Value;

            if (i < AcordosDemo.Length)
            {
                var (dias, qtd, pagoPercent, avisos) = AcordosDemo[i];
                var total = os.Total;
                var pagoNaEntrega = Math.Round(total * pagoPercent / 100m, 2, MidpointRounding.AwayFromZero);

                if (pagoNaEntrega > 0m)
                {
                    pagamentos.Add(NovoPagamento(tenantId, os.Id, os.CustomerId, PaymentKind.Settlement,
                        PaymentMethod.Pix, pagoNaEntrega, entregueEm, financeiro, 1, null,
                        "Metade na entrega, metade combinada."));
                }

                var aCombinar = Math.Round(total - pagoNaEntrega, 2, MidpointRounding.AwayFromZero);
                var valorBase = Math.Round(aCombinar / qtd, 2, MidpointRounding.ToZero);
                var primeiro = hoje.AddDays(dias);

                for (var n = 0; n < qtd; n++)
                {
                    var ultima = n == qtd - 1;
                    var valor = ultima ? Math.Round(aCombinar - valorBase * (qtd - 1), 2, MidpointRounding.AwayFromZero) : valorBase;
                    var vencimento = primeiro.AddMonths(n);

                    var parcela = new Receivable
                    {
                        TenantId = tenantId,
                        ServiceOrderId = os.Id,
                        CustomerId = os.CustomerId,
                        InstallmentNumber = n + 1,
                        InstallmentCount = qtd,
                        DueDate = vencimento,
                        Amount = valor,
                        PaidAmount = 0m,
                        AuthorizedById = gerente,
                        Notes = "Cliente antigo, combinado no balcão.",
                        RemindersSent = n == 0 ? avisos : 0,
                        LastReminderAt = n == 0 && avisos > 0 ? DateTime.UtcNow.AddDays(-2) : null,
                        CreatedAt = entregueEm,
                    };
                    parcela.RecalcularStatus(hoje);
                    parcelas.Add(parcela);
                }
                continue;
            }

            var (metodo, parcelasDoCartao, taxa) = FormasDemo[i % FormasDemo.Length];

            // Uma das OS leva sinal + saldo, para a lista de pagamentos mostrar as duas naturezas.
            if (i == AcordosDemo.Length)
            {
                var sinal = Math.Round(os.Total * 0.3m, 2, MidpointRounding.AwayFromZero);
                pagamentos.Add(NovoPagamento(tenantId, os.Id, os.CustomerId, PaymentKind.Advance,
                    PaymentMethod.Pix, sinal, entregueEm.AddDays(-2), financeiro, 1, null,
                    "Sinal para compra das peças."));
                pagamentos.Add(NovoPagamento(tenantId, os.Id, os.CustomerId, PaymentKind.Settlement,
                    metodo, Math.Round(os.Total - sinal, 2, MidpointRounding.AwayFromZero), entregueEm,
                    financeiro, parcelasDoCartao, taxa, null));
                continue;
            }

            pagamentos.Add(NovoPagamento(tenantId, os.Id, os.CustomerId, PaymentKind.Settlement,
                metodo, os.Total, entregueEm, financeiro, parcelasDoCartao, taxa, null));
        }

        // Dois pagamentos de HOJE, para o resumo do dia não abrir zerado no primeiro acesso: o
        // histórico demo é todo de meses atrás, e "Recebido hoje: R$ 0,00" não ensina nada.
        var paraHoje = pagamentos.Where(p => p.Kind == PaymentKind.Settlement).Take(2).ToList();
        foreach (var p in paraHoje)
            p.PaidAt = DateTime.UtcNow.AddHours(-2);

        db.Payments.AddRange(pagamentos);
        db.Receivables.AddRange(parcelas);
        await db.SaveChangesAsync(ct);

        await AtualizarOsPagasAsync(db, tenantId, entregues.Select(o => o.Id).ToList(), ct);
        await SeedComissoesDemoAsync(db, tenantId, ct);
    }

    private static Payment NovoPagamento(Guid tenantId, Guid osId, Guid clienteId, PaymentKind tipo,
        PaymentMethod metodo, decimal valor, DateTime pagoEm, Guid? recebidoPor, int parcelas,
        decimal? taxa, string? observacao)
    {
        var p = new Payment
        {
            TenantId = tenantId,
            ServiceOrderId = osId,
            CustomerId = clienteId,
            Kind = tipo,
            Method = metodo,
            Amount = valor,
            Installments = metodo == PaymentMethod.Credit ? parcelas : 1,
            FeePercent = taxa,
            PaidAt = pagoEm,
            Status = PaymentRecordStatus.Paid,
            ReceivedById = recebidoPor,
            Notes = observacao,
            Reference = metodo == PaymentMethod.Pix ? $"E{pagoEm:yyyyMMddHHmm}" : null,
            CreatedAt = pagoEm,
        };
        p.RecalcularLiquido();
        return p;
    }

    /// <summary>
    /// Grava <c>PaidTotal</c>/<c>PaymentStatus</c> nas OS semeadas, com a MESMA derivação de
    /// <c>PaymentService.Derivar</c> (RN-26). É o que faz a aba Financeiro, o painel e a entrega
    /// contarem a mesma história desde o primeiro arranque.
    ///
    /// Os dois campos são DERIVADOS e declaradamente do módulo financeiro (DOMINIO §2.6); o
    /// <c>Status</c> da OS não é tocado — ele é só da máquina de estados.
    /// </summary>
    private static async Task AtualizarOsPagasAsync(AppDbContext db, Guid tenantId, List<Guid> osIds, CancellationToken ct)
    {
        var ordens = await db.ServiceOrders.IgnoreQueryFilters()
            .Where(o => o.TenantId == tenantId && osIds.Contains(o.Id))
            .ToListAsync(ct);

        var pagos = await db.Payments.IgnoreQueryFilters().AsNoTracking()
            .Where(p => p.TenantId == tenantId && osIds.Contains(p.ServiceOrderId)
                        && p.Status == PaymentRecordStatus.Paid && p.Kind != PaymentKind.Refund)
            .GroupBy(p => p.ServiceOrderId)
            .Select(g => new { OsId = g.Key, Total = g.Sum(p => p.Amount) })
            .ToDictionaryAsync(x => x.OsId, x => x.Total, ct);

        var comParcelaAberta = await db.Receivables.IgnoreQueryFilters().AsNoTracking()
            .Where(r => r.TenantId == tenantId && osIds.Contains(r.ServiceOrderId)
                        && (r.Status == ReceivableStatus.Pending || r.Status == ReceivableStatus.Overdue))
            .Select(r => r.ServiceOrderId)
            .Distinct()
            .ToListAsync(ct);

        foreach (var os in ordens)
        {
            var pago = pagos.TryGetValue(os.Id, out var soma) ? soma : 0m;
            os.PaidTotal = Math.Round(pago, 2, MidpointRounding.AwayFromZero);

            // O tenant demo nasce com o Financeiro DESLIGADO (PLANO §4.2 passo 10): a situação
            // derivada nasce como se estivesse ligado, porque é o que vale no instante em que
            // alguém liga a flag — e `NotApplicable` é justamente o que o toggle informativo mostra.
            os.PaymentStatus = Services.Finance.PaymentService.Derivar(
                os.Total, os.PaidTotal, comParcelaAberta.Contains(os.Id), financeiroLigado: true);
        }

        await db.SaveChangesAsync(ct);
    }

    /// <summary>
    /// Comissões das OS entregues nos últimos 3 meses, pelo serviço real
    /// (<c>CommissionService.GerarDaEntregaAsync</c>) — e não por linhas inventadas: assim o que a
    /// tela mostra é exatamente o que o cálculo produz, inclusive a exclusão de <c>ThirdParty</c>
    /// (RN-20) e de peça/taxa (FIN-04).
    ///
    /// O serviço respeita <c>CommissionEnabled</c>, que no tenant demo está desligado. Então aqui o
    /// cálculo é feito à mão com as MESMAS regras lidas pela porta do orçamento; sem o módulo
    /// <c>orcamento</c> integrado a porta devolve vazio e nada é semeado.
    /// </summary>
    private static async Task SeedComissoesDemoAsync(AppDbContext db, Guid tenantId, CancellationToken ct)
    {
        var jaTem = await db.Commissions.IgnoreQueryFilters().AnyAsync(c => c.TenantId == tenantId, ct);
        if (jaTem) return;

        var desde = DateTime.UtcNow.AddMonths(-3);
        var entregues = await db.ServiceOrders.IgnoreQueryFilters().AsNoTracking()
            .Where(o => o.TenantId == tenantId && o.Status == ServiceOrderStatus.Delivered
                        && o.DeliveredAt != null && o.DeliveredAt >= desde && o.LeadMechanicId != null)
            .OrderByDescending(o => o.DeliveredAt)
            .Select(o => new { o.Id, o.DeliveredAt, o.LeadMechanicId })
            .ToListAsync(ct);
        if (entregues.Count == 0) return;

        var porta = new Services.Finance.FinanceQuotePort(db, NullLogger<Services.Finance.FinanceQuotePort>.Instance);

        var percentuais = await db.AppUsers.IgnoreQueryFilters().AsNoTracking()
            .Where(u => u.TenantId == tenantId && u.DefaultCommissionPercent != null)
            .Select(u => new { u.Id, u.DefaultCommissionPercent })
            .ToDictionaryAsync(u => u.Id, u => u.DefaultCommissionPercent!.Value, ct);

        var doCatalogo = await db.ServiceCatalogItems.IgnoreQueryFilters().AsNoTracking()
            .Where(s => s.TenantId == tenantId && s.CommissionPercent != null)
            .Select(s => new { s.Id, s.CommissionPercent })
            .ToDictionaryAsync(s => s.Id, s => s.CommissionPercent!.Value, ct);

        var novas = new List<Commission>();
        foreach (var os in entregues)
        {
            var itens = await porta.ItensComissionaveisAsync(tenantId, os.Id, ct);
            if (itens.Count == 0) continue;

            // Mesmo filtro de tipo do serviço (FIN-04/RN-20), e não só o do SQL da porta: o seed e o
            // `CommissionService` têm de produzir as MESMAS linhas, senão a demonstração mostra uma
            // comissão que o cálculo real nunca geraria.
            foreach (var item in itens.Where(Services.Finance.CommissionService.EhComissionavel).Where(i => i.Total > 0m))
            {
                var usuarioId = item.ExecutadoPorId ?? os.LeadMechanicId!.Value;

                decimal? percent = null;
                if (item.CatalogoId is { } catalogoId && doCatalogo.TryGetValue(catalogoId, out var doServico))
                    percent = doServico;
                if (percent is null or <= 0m && percentuais.TryGetValue(usuarioId, out var doMecanico))
                    percent = doMecanico;
                if (percent is null or <= 0m) continue;

                var comissao = new Commission
                {
                    TenantId = tenantId,
                    UserId = usuarioId,
                    ServiceOrderId = os.Id,
                    QuoteItemId = item.QuoteItemId,
                    Description = item.Descricao.Length <= 200 ? item.Descricao : item.Descricao[..200],
                    BaseAmount = Math.Round(item.Total, 2, MidpointRounding.AwayFromZero),
                    Percent = percent.Value,
                    Period = Commission.PeriodoDe(os.DeliveredAt!.Value),
                    DeliveredAt = os.DeliveredAt,
                    CreatedAt = os.DeliveredAt!.Value,
                };
                comissao.RecalcularValor();
                if (comissao.Amount <= 0m) continue;
                novas.Add(comissao);
            }
        }
        if (novas.Count == 0) return;

        // O período mais antigo já fechado e pago; o mês corrente fica Pendente, que é o que o botão
        // "Fechar período" existe para resolver na demonstração.
        var mesCorrente = Commission.PeriodoDe(DateTime.UtcNow);
        foreach (var c in novas.Where(c => c.Period != mesCorrente))
        {
            c.Status = CommissionStatus.Paid;
            c.PaidAt = c.DeliveredAt?.AddDays(35);
        }

        db.Commissions.AddRange(novas);
        await db.SaveChangesAsync(ct);
    }
}
