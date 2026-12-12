using MareAuto.Domain.Enums;
using MareAuto.Infrastructure.Data.Seed;
using MareAuto.Infrastructure.Services.Reminders;
using Microsoft.EntityFrameworkCore;

namespace MareAuto.Tests.Lembretes;

/// <summary>
/// O hook <c>Demo</c> roda a CADA arranque com <c>Seed:Demo=true</c> (e o <c>SeedDemoAsync</c> ainda
/// repassa os hooks <c>PorTenant</c>), então semear duas vezes tem de ser inofensivo. Aqui isso é
/// testado de verdade, e também que as chaves semeadas são as MESMAS dos jobs — senão a fila de
/// demonstração viraria WhatsApp duplicado no primeiro tick do agendador.
/// </summary>
public sealed class SeedLembretesDemoTests
{
    [Fact]
    public async Task Seed_DuasVezes_NaoDuplicaNada()
    {
        using var banco = new LembretesBanco();
        using var db = banco.NovoSemTenant();

        banco.Plano(db);
        banco.Garantia(db, diasParaVencer: 9);
        banco.OsEntregue(db, 2001, diasAtras: 5);
        await db.SaveChangesAsync();

        await SeedData.SeedLembretesDemoAsync(db, banco.TenantId, default, LembretesBanco.AgoraUtc);
        var depoisDaPrimeira = await db.Reminders.IgnoreQueryFilters().CountAsync();

        await SeedData.SeedLembretesDemoAsync(db, banco.TenantId, default, LembretesBanco.AgoraUtc);
        var depoisDaSegunda = await db.Reminders.IgnoreQueryFilters().CountAsync();

        Assert.True(depoisDaPrimeira > 0);
        Assert.Equal(depoisDaPrimeira, depoisDaSegunda);
    }

    [Fact]
    public async Task Seed_CriaFilaComTiposVariados()
    {
        using var banco = new LembretesBanco();
        using var db = banco.NovoSemTenant();

        banco.Plano(db);
        banco.Garantia(db, diasParaVencer: 4);
        banco.OsEntregue(db, 2002, diasAtras: 5);
        await db.SaveChangesAsync();

        await SeedData.SeedLembretesDemoAsync(db, banco.TenantId, default, LembretesBanco.AgoraUtc);

        var tipos = await db.Reminders.IgnoreQueryFilters()
            .Where(r => r.TenantId == banco.TenantId)
            .Select(r => r.Type)
            .Distinct()
            .ToListAsync();

        Assert.Contains(ReminderType.MaintenanceDue, tipos);
        Assert.Contains(ReminderType.WarrantyExpiring, tipos);
        Assert.Contains(ReminderType.PostDeliveryFollowUp, tipos);
        Assert.Contains(ReminderType.Custom, tipos);
    }

    [Fact]
    public async Task Seed_UsaAsMesmasChavesDosJobs()
    {
        using var banco = new LembretesBanco();
        using var db = banco.NovoSemTenant();

        var garantia = banco.Garantia(db, diasParaVencer: 9);
        await db.SaveChangesAsync();

        await SeedData.SeedLembretesDemoAsync(db, banco.TenantId, default, LembretesBanco.AgoraUtc);

        var semeado = await db.Reminders.IgnoreQueryFilters()
            .FirstAsync(r => r.Type == ReminderType.WarrantyExpiring);

        // Se a chave divergisse, o WarrantyExpiringJob criaria um SEGUNDO lembrete da mesma garantia
        // no primeiro tick e o cliente receberia o aviso duas vezes.
        Assert.Equal(ChavesDeLembrete.Garantia(garantia.Id), semeado.DedupeKey);
    }

    [Fact]
    public async Task Seed_PosEntregaNasceComUmEnviadoEUmNaFila()
    {
        using var banco = new LembretesBanco();
        using var db = banco.NovoSemTenant();

        banco.OsEntregue(db, 2003, diasAtras: 5);
        banco.OsEntregue(db, 2004, diasAtras: 9);
        await db.SaveChangesAsync();

        await SeedData.SeedLembretesDemoAsync(db, banco.TenantId, default, LembretesBanco.AgoraUtc);

        var posEntrega = await db.Reminders.IgnoreQueryFilters()
            .Where(r => r.Type == ReminderType.PostDeliveryFollowUp)
            .ToListAsync();

        Assert.Equal(2, posEntrega.Count);
        Assert.Contains(posEntrega, r => r.Status == ReminderStatus.Sent);
        Assert.Contains(posEntrega, r => r.Status == ReminderStatus.Pending);
    }

    [Fact]
    public async Task Seed_SemHistorico_NaoCriaNadaAlemDoManual()
    {
        using var banco = new LembretesBanco();
        using var db = banco.NovoSemTenant();

        // Oficina nova: nenhum plano, nenhuma garantia, nenhuma entrega.
        await SeedData.SeedLembretesDemoAsync(db, banco.TenantId, default, LembretesBanco.AgoraUtc);

        var lembretes = await db.Reminders.IgnoreQueryFilters()
            .Where(r => r.TenantId == banco.TenantId)
            .ToListAsync();

        Assert.All(lembretes, r => Assert.True(r.Type is ReminderType.Custom or ReminderType.MileageUpdate));
    }
}
