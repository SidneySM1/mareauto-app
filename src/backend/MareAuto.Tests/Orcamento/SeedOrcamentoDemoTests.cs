using MareAuto.Domain.Enums;
using MareAuto.Infrastructure.Data.Seed;
using MareAuto.Infrastructure.Services.Quotes;
using Microsoft.EntityFrameworkCore;

namespace MareAuto.Tests.Orcamento;

/// <summary>
/// O hook de seed demo (PLANO §4.1). Duas coisas importam: ele dá conteúdo às OS que já existem, e é
/// IDEMPOTENTE — roda a cada arranque com <c>Seed:Demo=true</c>, para todo tenant, e não pode
/// multiplicar orçamento a cada reinício (armadilha 4 das notas de integração).
/// </summary>
public class SeedOrcamentoDemoTests
{
    [Fact]
    public async Task SemOsNaoCriaNada()
    {
        using var banco = new OrcamentoBanco();
        await using var db = banco.NovoSemTenant();

        await SeedData.SeedOrcamentoDemoAsync(db, banco.TenantId, default);

        Assert.Equal(0, await db.Quotes.IgnoreQueryFilters().CountAsync());
    }

    [Fact]
    public async Task DaOrcamentoAsOsExistentesETotaisCoerentes()
    {
        using var banco = new OrcamentoBanco();
        await using var db = banco.Novo();
        var s = banco.Montar(db);

        var entregue = await banco.CriarOsAsync(s, ServiceOrderStatus.Delivered);
        entregue.Diagnosis = "Conferido: troca de pastilhas dianteiras; troca de óleo e filtro.";
        entregue.ReadyAt = DateTime.UtcNow.AddDays(-1);
        entregue.DeliveredAt = DateTime.UtcNow.AddDays(-1);
        await db.SaveChangesAsync();

        await using var seedDb = banco.NovoSemTenant();
        await SeedData.SeedOrcamentoDemoAsync(seedDb, banco.TenantId, default);

        var quote = await seedDb.Quotes.IgnoreQueryFilters().AsNoTracking()
            .FirstAsync(q => q.ServiceOrderId == entregue.Id);
        var itens = await seedDb.QuoteItems.IgnoreQueryFilters().AsNoTracking()
            .Where(i => i.QuoteId == quote.Id).ToListAsync();

        Assert.Equal(QuoteStatus.Approved, quote.Status);
        Assert.Equal(1, quote.Version);
        // Dois serviços × (mão de obra + peça).
        Assert.Equal(4, itens.Count);
        Assert.All(itens, i => Assert.Equal(ApprovalStatus.Approved, i.ApprovalStatus));
        Assert.All(itens, i => Assert.Equal(ExecutionStatus.Done, i.ExecutionStatus));
        Assert.Contains(itens, i => i.Type == QuoteItemType.Labor);
        Assert.Contains(itens, i => i.Type == QuoteItemType.Part);
        Assert.Equal(QuoteTotals.Somar(itens).Total, quote.Total);
        Assert.Equal(quote.ApprovedTotal, quote.Total);

        // Os totais da OS seguem o orçamento (RN-12).
        var os = await seedDb.ServiceOrders.IgnoreQueryFilters().AsNoTracking().FirstAsync(o => o.Id == entregue.Id);
        Assert.Equal(quote.ApprovedTotal, os.Total);

        // ORC-03: prova de aprovação gravada.
        var aceite = await seedDb.AcceptanceRecords.IgnoreQueryFilters().AsNoTracking()
            .FirstOrDefaultAsync(a => a.ServiceOrderId == entregue.Id && a.Kind == AcceptanceKind.QuoteApproval);
        Assert.NotNull(aceite);
        Assert.Equal(quote.Id, aceite!.QuoteId);
        Assert.Equal(aceite.Id, quote.AcceptanceRecordId);
    }

    [Fact]
    public async Task OsRecebidaNasceComRascunhoPendente()
    {
        using var banco = new OrcamentoBanco();
        await using var db = banco.Novo();
        var s = banco.Montar(db);
        var os = await banco.CriarOsAsync(s);

        await using var seedDb = banco.NovoSemTenant();
        await SeedData.SeedOrcamentoDemoAsync(seedDb, banco.TenantId, default);

        var quote = await seedDb.Quotes.IgnoreQueryFilters().AsNoTracking().FirstAsync(q => q.ServiceOrderId == os.Id);
        Assert.Equal(QuoteStatus.Draft, quote.Status);
        Assert.Null(quote.SentAt);

        var osAtual = await seedDb.ServiceOrders.IgnoreQueryFilters().AsNoTracking().FirstAsync(o => o.Id == os.Id);
        Assert.True(osAtual.HasPendingQuote);
        Assert.Equal(0m, osAtual.Total);
    }

    [Fact]
    public async Task OsEmExecucaoGanhaRoundPendente()
    {
        using var banco = new OrcamentoBanco();
        await using var db = banco.Novo();
        var s = banco.Montar(db);

        var os = await banco.CriarOsAsync(s, ServiceOrderStatus.InProgress);
        os.Diagnosis = "Conferido: troca de pastilhas dianteiras.";
        await db.SaveChangesAsync();

        await using var seedDb = banco.NovoSemTenant();
        await SeedData.SeedOrcamentoDemoAsync(seedDb, banco.TenantId, default);

        var quote = await seedDb.Quotes.IgnoreQueryFilters().AsNoTracking().FirstAsync(q => q.ServiceOrderId == os.Id);
        var itens = await seedDb.QuoteItems.IgnoreQueryFilters().AsNoTracking()
            .Where(i => i.QuoteId == quote.Id).ToListAsync();

        Assert.Equal(QuoteStatus.PartiallyApproved, quote.Status);
        Assert.Equal(2, quote.CurrentRound);
        Assert.Contains(itens, i => i.Round == 2 && i.ApprovalStatus == ApprovalStatus.Pending);

        var osAtual = await seedDb.ServiceOrders.IgnoreQueryFilters().AsNoTracking().FirstAsync(o => o.Id == os.Id);
        Assert.True(osAtual.HasPendingQuote);
    }

    [Fact]
    public async Task HookEhIdempotente()
    {
        using var banco = new OrcamentoBanco();
        await using var db = banco.Novo();
        var s = banco.Montar(db);
        await banco.CriarOsAsync(s);

        await using var seedDb = banco.NovoSemTenant();
        await SeedData.SeedOrcamentoDemoAsync(seedDb, banco.TenantId, default);
        var depoisDoPrimeiro = await seedDb.Quotes.IgnoreQueryFilters().CountAsync();

        await SeedData.SeedOrcamentoDemoAsync(seedDb, banco.TenantId, default);
        await SeedData.SeedOrcamentoDemoAsync(seedDb, banco.TenantId, default);
        var depoisDeTres = await seedDb.Quotes.IgnoreQueryFilters().CountAsync();

        Assert.Equal(1, depoisDoPrimeiro);
        Assert.Equal(depoisDoPrimeiro, depoisDeTres);
    }

    [Fact]
    public async Task ItemDeFreioNasceComoSeguranca()
    {
        using var banco = new OrcamentoBanco();
        await using var db = banco.Novo();
        var s = banco.Montar(db);

        var os = await banco.CriarOsAsync(s);
        os.Diagnosis = "Conferido: troca de pastilhas dianteiras.";
        await db.SaveChangesAsync();

        await using var seedDb = banco.NovoSemTenant();
        await SeedData.SeedOrcamentoDemoAsync(seedDb, banco.TenantId, default);

        var itens = await seedDb.QuoteItems.IgnoreQueryFilters().AsNoTracking().ToListAsync();
        Assert.All(itens, i => Assert.Equal(Urgency.Safety, i.Urgency));
        Assert.All(itens, i => Assert.False(string.IsNullOrWhiteSpace(i.Explanation)));
    }

    [Fact]
    public async Task ItemCasaComOCatalogoQuandoONomeBate()
    {
        using var banco = new OrcamentoBanco();
        await using var db = banco.Novo();
        var s = banco.Montar(db);

        var os = await banco.CriarOsAsync(s);
        os.Diagnosis = "Conferido: troca de pastilhas dianteiras.";
        await db.SaveChangesAsync();

        await using var seedDb = banco.NovoSemTenant();
        await SeedData.SeedOrcamentoDemoAsync(seedDb, banco.TenantId, default);

        var maoDeObra = await seedDb.QuoteItems.IgnoreQueryFilters().AsNoTracking()
            .FirstAsync(i => i.Type == QuoteItemType.Labor);
        Assert.Equal(banco.ServicoId, maoDeObra.ServiceCatalogItemId);
        // 55% de 189,90 (o mesmo rateio do seed da OS).
        Assert.Equal(104.45m, maoDeObra.UnitPrice);
    }
}
