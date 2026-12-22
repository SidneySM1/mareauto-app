using MareAuto.Domain.Abstractions;
using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;
using MareAuto.Domain.Events;
using MareAuto.Infrastructure.Data;
using MareAuto.Infrastructure.Services.Common;
using Microsoft.EntityFrameworkCore;

namespace MareAuto.Infrastructure.Services.Finance;

/// <summary>
/// Implementação de <see cref="IPayableAutomationPort"/>: as contas que nascem de fatos do sistema.
///
/// <para>
/// Toda entrada começa pela mesma guarda — <c>FinanceEnabled</c> — e termina no mesmo lugar — um
/// <c>Payable</c> com <c>SourceKey</c>. A chave é o que torna tudo isto seguro de chamar duas
/// vezes, e o índice único é quem a faz valer.
/// </para>
/// </summary>
public sealed class PayableAutomation : IPayableAutomationPort
{
    private readonly AppDbContext _db;
    private readonly INumberSequence _numeros;
    private readonly IActivityLogger _log;

    public PayableAutomation(AppDbContext db, INumberSequence numeros, IActivityLogger log)
    {
        _db = db;
        _numeros = numeros;
        _log = log;
    }

    public async Task<Payable?> DoPedidoDeCompraAsync(PurchaseOrder compra, Guid? atorId, CancellationToken ct)
    {
        if (!await LigadoAsync(compra.TenantId, ct)) return null;
        if (compra.Status != PurchaseOrderStatus.Received) return null;
        if (compra.Total <= 0m) return null;

        var chave = ChaveDoPedido(compra.Id);
        if (await JaExisteAsync(compra.TenantId, chave, ct)) return null;

        var settings = await _db.TenantSettings.IgnoreQueryFilters().AsNoTracking()
            .FirstOrDefaultAsync(s => s.TenantId == compra.TenantId, ct);

        // Prazo do fornecedor a partir do RECEBIMENTO, não do `ExpectedAt` do pedido: aquilo é
        // previsão de ENTREGA, e usar como vencimento faria a conta nascer vencida em todo pedido
        // que atrasou.
        var recebidoEm = DateOnly.FromDateTime(compra.ReceivedAt ?? DateTime.UtcNow);
        var prazo = Math.Clamp(settings?.PayableDefaultTermDays ?? 28, 0, 180);

        var categoria = await CategoriaAsync(compra.TenantId, ExpenseCategoryCodes.Parts, ct);
        if (categoria is null) return null;

        var conta = new Payable
        {
            TenantId = compra.TenantId,
            Number = await _numeros.NextAsync(compra.TenantId, NumberSequenceKeys.Payable, ct),
            ExpenseCategoryId = categoria.Value,
            Description = $"Pedido de compra #{compra.Number}",
            SupplierId = compra.SupplierId,
            DueDate = recebidoEm.AddDays(prazo),
            IssueDate = recebidoEm,
            Amount = compra.Total,
            Origin = PayableOrigin.PurchaseOrder,
            SourceKey = chave,
            SourceId = compra.Id,
        };
        conta.RecalcularStatus(DateOnly.FromDateTime(DateTime.UtcNow));

        _db.Payables.Add(conta);

        var favorecido = await NomeDoFornecedorAsync(compra.TenantId, compra.SupplierId, ct);
        _db.AddEvent(new PayableCreatedAutomaticallyEvent(conta, favorecido, $"Pedido de compra #{compra.Number}"));

        _log.Log(compra.TenantId, atorId, ActivityLogger.AtorSistema, FinanceiroEventKeys.EntidadeConta,
            conta.Id, "conta.automatica",
            new { origem = "pedido_de_compra", compra.Number, conta.Amount, conta.DueDate });

        return conta;
    }

    public async Task<IReadOnlyList<Payable>> DaComissaoAsync(Guid tenantId, string periodo,
        IReadOnlyDictionary<Guid, decimal> porMecanico, Guid? atorId, CancellationToken ct)
    {
        if (!await LigadoAsync(tenantId, ct)) return [];

        var categoria = await CategoriaAsync(tenantId, ExpenseCategoryCodes.Commissions, ct);
        if (categoria is null) return [];

        var settings = await _db.TenantSettings.IgnoreQueryFilters().AsNoTracking()
            .FirstOrDefaultAsync(s => s.TenantId == tenantId, ct);
        var prazo = Math.Clamp(settings?.PayableDefaultTermDays ?? 28, 0, 180);
        var hoje = DateOnly.FromDateTime(DateTime.UtcNow);

        var nomes = await _db.AppUsers.IgnoreQueryFilters()
            .Where(u => u.TenantId == tenantId && porMecanico.Keys.Contains(u.Id))
            .ToDictionaryAsync(u => u.Id, u => u.Name, ct);

        var criadas = new List<Payable>();
        foreach (var (mecanicoId, valor) in porMecanico)
        {
            if (valor <= 0m) continue;

            var chave = ChaveDaComissao(periodo, mecanicoId);
            if (await JaExisteAsync(tenantId, chave, ct)) continue;

            var nome = nomes.TryGetValue(mecanicoId, out var n) ? n : "Mecânico";
            var conta = new Payable
            {
                TenantId = tenantId,
                Number = await _numeros.NextAsync(tenantId, NumberSequenceKeys.Payable, ct),
                ExpenseCategoryId = categoria.Value,
                Description = $"Comissão de {nome}",
                PayeeName = nome,
                DueDate = hoje.AddDays(prazo),
                Competence = periodo,
                Amount = Math.Round(valor, 2, MidpointRounding.AwayFromZero),
                Origin = PayableOrigin.Commission,
                SourceKey = chave,
                SourceId = mecanicoId,
            };
            conta.RecalcularStatus(hoje);

            _db.Payables.Add(conta);
            criadas.Add(conta);

            _db.AddEvent(new PayableCreatedAutomaticallyEvent(conta, nome, $"Comissão de {periodo}"));
            _log.Log(tenantId, atorId, ActivityLogger.AtorSistema, FinanceiroEventKeys.EntidadeConta,
                conta.Id, "conta.automatica",
                new { origem = "comissao", periodo, mecanicoId, conta.Amount });
        }

        return criadas;
    }

    public async Task<int> LiquidarComissaoAsync(Guid tenantId, string periodo,
        IReadOnlyCollection<Guid> mecanicos, Guid? atorId, CancellationToken ct)
    {
        if (!await LigadoAsync(tenantId, ct)) return 0;

        var chaves = mecanicos.Select(m => ChaveDaComissao(periodo, m)).ToList();
        var contas = await _db.Payables.IgnoreQueryFilters()
            .Where(c => c.TenantId == tenantId && c.SourceKey != null && chaves.Contains(c.SourceKey)
                && (c.Status == PayableStatus.Pending || c.Status == PayableStatus.Overdue))
            .ToListAsync(ct);

        var hoje = DateOnly.FromDateTime(DateTime.UtcNow);
        foreach (var conta in contas)
        {
            var baixa = new PayablePayment
            {
                TenantId = tenantId,
                PayableId = conta.Id,
                Amount = conta.Saldo,
                Method = PaymentMethod.Transfer,
                PaidOn = hoje,
                PaidById = atorId,
                Status = PaymentRecordStatus.Paid,
                Notes = $"Fechamento de comissão de {periodo}",
            };
            baixa.RecalcularDesembolso();
            _db.PayablePayments.Add(baixa);

            conta.PaidAmount = conta.Amount;
            conta.ApprovedById ??= atorId;
            conta.ApprovedAt ??= DateTime.UtcNow;
            conta.RecalcularStatus(hoje);

            _log.Log(tenantId, atorId, ActivityLogger.AtorSistema, FinanceiroEventKeys.EntidadeConta,
                conta.Id, "conta.paga", new { origem = "fechamento_de_comissao", periodo, conta.Amount });
        }

        return contas.Count;
    }

    // ───────────────────────────── bastidores ─────────────────────────────

    public static string ChaveDoPedido(Guid compraId) => $"purchase_order|{compraId:N}";

    public static string ChaveDaComissao(string periodo, Guid mecanicoId) => $"commission|{periodo}|{mecanicoId:N}";

    /// <summary>A chave da conta fixa do salário de uma pessoa. Uma por pessoa, para sempre.</summary>
    public static string ChaveDoSalario(Guid usuarioId) => $"payroll|{usuarioId:N}";

    private Task<bool> LigadoAsync(Guid tenantId, CancellationToken ct) =>
        _db.TenantSettings.IgnoreQueryFilters().AsNoTracking()
            .AnyAsync(s => s.TenantId == tenantId && s.FinanceEnabled, ct);

    /// <summary>
    /// A primeira camada da idempotência. A segunda é o índice único
    /// <c>ux_payables_tenant_source</c>, e é ela que sobrevive a duas abas conferindo o mesmo
    /// pedido no mesmo segundo — esta consulta só evita chegar lá.
    /// </summary>
    private Task<bool> JaExisteAsync(Guid tenantId, string chave, CancellationToken ct) =>
        _db.Payables.IgnoreQueryFilters()
            .AnyAsync(c => c.TenantId == tenantId && c.SourceKey == chave && c.Status != PayableStatus.Cancelled, ct);

    private async Task<Guid?> CategoriaAsync(Guid tenantId, string codigo, CancellationToken ct)
    {
        var id = await _db.ExpenseCategories.IgnoreQueryFilters()
            .Where(c => c.TenantId == tenantId && c.Code == codigo && c.IsActive)
            .Select(c => (Guid?)c.Id)
            .FirstOrDefaultAsync(ct);

        // Sem a categoria (oficina provisionada antes do módulo), cai em "Outras despesas" em vez
        // de não criar a conta: a dívida existe de qualquer jeito, e classificar é o menor problema.
        return id ?? await _db.ExpenseCategories.IgnoreQueryFilters()
            .Where(c => c.TenantId == tenantId && c.Code == ExpenseCategoryCodes.Other && c.IsActive)
            .Select(c => (Guid?)c.Id)
            .FirstOrDefaultAsync(ct);
    }

    private async Task<string> NomeDoFornecedorAsync(Guid tenantId, Guid fornecedorId, CancellationToken ct) =>
        await _db.Suppliers.IgnoreQueryFilters()
            .Where(f => f.Id == fornecedorId && f.TenantId == tenantId)
            .Select(f => f.Name)
            .FirstOrDefaultAsync(ct) ?? "Fornecedor";
}
