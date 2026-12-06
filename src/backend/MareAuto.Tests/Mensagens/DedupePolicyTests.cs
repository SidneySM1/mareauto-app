using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;
using MareAuto.Infrastructure.Services.Messaging;

namespace MareAuto.Tests.Mensagens;

/// <summary>
/// Dedupe, coalescência e teto de marketing (MSG-05; NOTIFICACOES §8): janela em minutos,
/// <c>null</c> = infinita por entidade, as 3 exceções de coalescência e o limite semanal.
/// </summary>
public sealed class DedupePolicyTests : MensagensTestBase
{
    [Fact]
    public void Chave_segue_o_formato_do_documento()
    {
        var tenantId = Guid.Parse("0199e0f0-0000-7000-8000-000000000001");
        var entidadeId = Guid.Parse("0199e0f0-0000-7000-8000-000000000002");

        var chave = DedupePolicy.Chave(tenantId, "service_order.ready", "ServiceOrder", entidadeId, "5585999990000", "WhatsAppCustomer");

        Assert.Equal($"{tenantId}|service_order.ready|ServiceOrder:{entidadeId}|5585999990000|WhatsAppCustomer", chave);
    }

    [Fact]
    public async Task Dedupe_de_60_min_segura_repeticao_e_libera_depois()
    {
        await using var db = NovoDb();
        var politica = new DedupePolicy(db);
        var agora = DateTime.UtcNow;
        const string chave = "chave-de-teste";

        db.OutboxMessages.Add(NovaMensagem("quote.sent", "5585999990000", OutboxStatus.Sent, chave, criadaEm: agora.AddMinutes(-30)));
        await db.SaveChangesAsync();

        Assert.True(await politica.JaFoiAsync(TenantId, chave, 60, agora, default));
        // A mesma linha com 30 min não conta para uma janela de 10 min.
        Assert.False(await politica.JaFoiAsync(TenantId, chave, 10, agora, default));
    }

    [Fact]
    public async Task Dedupe_nulo_e_infinito_por_entidade()
    {
        await using var db = NovoDb();
        var politica = new DedupePolicy(db);
        var agora = DateTime.UtcNow;
        const string chave = "uma-vez-por-os";

        db.OutboxMessages.Add(NovaMensagem("service_order.ready", "5585999990000", OutboxStatus.Sent, chave,
            criadaEm: agora.AddDays(-400)));
        await db.SaveChangesAsync();

        Assert.True(await politica.JaFoiAsync(TenantId, chave, null, agora, default));
    }

    [Fact]
    public async Task Dedupe_zero_nunca_segura()
    {
        await using var db = NovoDb();
        var politica = new DedupePolicy(db);
        const string chave = "sem-dedupe";

        db.OutboxMessages.Add(NovaMensagem("payment.received", "5585999990000", OutboxStatus.Sent, chave));
        await db.SaveChangesAsync();

        Assert.False(await politica.JaFoiAsync(TenantId, chave, 0, DateTime.UtcNow, default));
    }

    [Fact]
    public async Task Coalescencia_suprime_a_mensagem_anterior_ainda_pendente()
    {
        await using var db = NovoDb();
        var politica = new DedupePolicy(db);
        var clienteId = Guid.CreateVersion7();
        var osId = Guid.CreateVersion7();

        var anterior = NovaMensagem("service_order.in_progress", "5585999990000", OutboxStatus.Pending, clienteId: clienteId);
        anterior.EntityId = osId;
        db.OutboxMessages.Add(anterior);
        await db.SaveChangesAsync();

        var coalescidas = await politica.CoalescerAsync(TenantId, "service_order.eta_changed", "ServiceOrder", osId,
            clienteId, 30, DateTime.UtcNow, default);
        await db.SaveChangesAsync();

        Assert.Equal(1, coalescidas);
        Assert.Equal(OutboxStatus.Suppressed, anterior.Status);
        Assert.Equal(SuppressedReason.Coalesced, anterior.SuppressedReason);
    }

    [Theory]
    [InlineData("quote.sent")]
    [InlineData("service_order.ready")]
    [InlineData("payment.received")]
    public async Task As_tres_excecoes_nunca_sao_coalescidas(string eventKey)
    {
        await using var db = NovoDb();
        var politica = new DedupePolicy(db);
        var clienteId = Guid.CreateVersion7();
        var osId = Guid.CreateVersion7();

        var anterior = NovaMensagem(eventKey, "5585999990000", OutboxStatus.Pending, clienteId: clienteId);
        anterior.EntityId = osId;
        db.OutboxMessages.Add(anterior);
        await db.SaveChangesAsync();

        // Nem engolem (o evento novo é a exceção)…
        Assert.Equal(0, await politica.CoalescerAsync(TenantId, eventKey, "ServiceOrder", osId, clienteId, 30, DateTime.UtcNow, default));
        // …nem são engolidas (o evento novo é outro).
        Assert.Equal(0, await politica.CoalescerAsync(TenantId, "service_order.in_progress", "ServiceOrder", osId, clienteId, 30, DateTime.UtcNow, default));
        Assert.Equal(OutboxStatus.Pending, anterior.Status);
    }

    [Fact]
    public async Task Teto_semanal_de_marketing_conta_tres_e_bloqueia_a_quarta()
    {
        await using var db = NovoDb();
        var politica = new DedupePolicy(db);
        var clienteId = Guid.CreateVersion7();
        var agora = DateTime.UtcNow;

        foreach (var evento in DedupePolicy.EventosDeMarketing.Take(3))
            db.OutboxMessages.Add(NovaMensagem(evento, "5585999990000", OutboxStatus.Sent, clienteId: clienteId, marketing: true));
        // Fora da semana: não conta.
        db.OutboxMessages.Add(NovaMensagem("customer.birthday", "5585999990000", OutboxStatus.Sent,
            clienteId: clienteId, marketing: true, criadaEm: agora.AddDays(-10)));
        await db.SaveChangesAsync();

        Assert.Equal(3, await politica.MarketingNaSemanaAsync(TenantId, clienteId, agora, default));
        Assert.True(await politica.EstourouMarketingAsync(TenantId, clienteId, 3, agora, default));
        Assert.False(await politica.EstourouMarketingAsync(TenantId, clienteId, 4, agora, default));
    }

    [Fact]
    public async Task Grupo_agrega_eventos_iguais_em_dois_minutos()
    {
        await using var db = NovoDb();
        var politica = new DedupePolicy(db);
        const string jid = "120363000000000000@g.us";

        db.OutboxMessages.Add(NovaMensagem("service_order.checked_in", jid, OutboxStatus.Pending));
        await db.SaveChangesAsync();

        var paraAgregar = await politica.GrupoParaAgregarAsync(TenantId, "service_order.checked_in", jid, DateTime.UtcNow, default);

        Assert.NotNull(paraAgregar);
    }
}
