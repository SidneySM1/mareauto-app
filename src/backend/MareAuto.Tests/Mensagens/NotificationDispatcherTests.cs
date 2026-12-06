using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;
using MareAuto.Domain.Events;
using MareAuto.Infrastructure.Data;
using MareAuto.Infrastructure.Services.Common;
using MareAuto.Infrastructure.Services.Messaging;
using MareAuto.Infrastructure.Services.Security;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;

namespace MareAuto.Tests.Mensagens;

/// <summary>
/// Pipeline completo (MSG-01; NOTIFICACOES §8): sino para a equipe, consentimento/opt-out do cliente,
/// teto de marketing e agendamento pela janela. Nada aqui chama a uazapi.
/// </summary>
public sealed class NotificationDispatcherTests : MensagensTestBase
{
    /// <summary>Ponte falsa para clientes/OS: os dois módulos são de outro dono.</summary>
    private sealed class LookupFake : IMessagingLookup
    {
        public ClienteMensagens? Cliente { get; set; }
        public OsMensagens? Os { get; set; }

        public Task<ClienteMensagens?> ClienteAsync(Guid t, Guid c, CancellationToken ct) => Task.FromResult(Cliente);
        public Task<IReadOnlyList<ClienteMensagens>> ClientesPorTelefoneAsync(Guid t, string tel, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<ClienteMensagens>>(Cliente is null ? [] : [Cliente]);
        public Task<OsMensagens?> OsAbertaDoClienteAsync(Guid t, Guid c, CancellationToken ct) => Task.FromResult(Os);
        public Task<OsMensagens?> OsAsync(Guid t, Guid id, CancellationToken ct) => Task.FromResult(Os);
        public Task<bool> MarcarClienteRespondeuAsync(Guid t, Guid os, DateTime q, CancellationToken ct) => Task.FromResult(true);
        public Task<bool> DesligarMarketingAsync(Guid t, Guid c, CancellationToken ct)
        {
            if (Cliente is not null) Cliente = Cliente with { MarketingPermitido = false };
            return Task.FromResult(true);
        }
    }

    private static readonly IConfiguration Config = new ConfigurationBuilder()
        .AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["App:BaseUrl"] = "https://app.mareauto.local",
            ["PublicLinks:Secret"] = "segredo-de-teste-com-mais-de-32-caracteres",
        })
        .Build();

    private NotificationDispatcher Criar(AppDbContext db, IMessagingLookup lookup) =>
        new(db,
            new RecipientResolver(db, lookup),
            new TemplateRenderer(),
            new SendWindowCalculator(),
            new DedupePolicy(db),
            new ActivityLogger(db, Tenant),
            new PublicLinkTokens(Config),
            Config,
            NullLogger<NotificationDispatcher>.Instance);

    /// <summary>Semeia as 58 regras e os templates para o tenant do teste.</summary>
    private async Task SemearAsync(AppDbContext db)
    {
        foreach (var padrao in MessagingSeedDefaults.Eventos)
        {
            db.NotificationRules.Add(MessagingSeedDefaults.NovaRegra(TenantId, padrao));
            foreach (var t in padrao.Templates)
                db.MessageTemplates.Add(MessagingSeedDefaults.NovoTemplate(TenantId, padrao.Key, t));
        }
        await db.SaveChangesAsync();
    }

    private static GenericDomainEvent EventoDeOs(Guid tenantId, string eventKey, Guid clienteId, Guid osId,
        params (string Chave, object? Valor)[] extras)
    {
        var vars = new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            ["os.numero"] = 1234,
            ["os.link"] = "https://app.mareauto.local/p/os/abc",
            ["os.total"] = 1289.90m,
            ["os.previsao"] = "amanhã às 18:00",
            ["os.queixa"] = "barulho na roda",
            ["veiculo.modelo"] = "Civic",
            ["veiculo.placa"] = "ABC-1D23",
            ["veiculo.placaParcial"] = "ABC-1*23",
            ["oficina.horario"] = "seg a sex, 8h às 18h",
            [DomainEventKeys.Link] = $"/os/{osId}",
        };
        foreach (var (chave, valor) in extras) vars[chave] = valor;
        return new GenericDomainEvent(eventKey, tenantId, "ServiceOrder", osId, vars) { CustomerId = clienteId };
    }

    [Fact]
    public async Task Cliente_com_consentimento_entra_na_fila_e_equipe_recebe_o_sino()
    {
        await using var db = NovoDb();
        await SemearAsync(db);
        CriarUsuario(db, UserRole.Receptionist);

        var clienteId = Guid.CreateVersion7();
        var lookup = new LookupFake
        {
            Cliente = new ClienteMensagens(clienteId, "Sidney Mota", "5585999990000", true, true, false),
        };

        await Criar(db, lookup).DispatchAsync(EventoDeOs(TenantId, "service_order.ready", clienteId, Guid.CreateVersion7()), default);
        await db.SaveChangesAsync();

        var fila = await db.OutboxMessages.IgnoreQueryFilters().ToListAsync();
        var mensagem = Assert.Single(fila);
        Assert.Equal(OutboxStatus.Pending, mensagem.Status);
        Assert.Contains("Sidney", mensagem.Body);
        Assert.Contains("ABC-1D23", mensagem.Body);
        Assert.Contains("R$ 1.289,90", mensagem.Body);

        var sino = Assert.Single(await db.Notifications.IgnoreQueryFilters().ToListAsync());
        Assert.Equal("Veículo pronto", sino.Title);
        Assert.StartsWith("/os/", sino.Link);
    }

    [Fact]
    public async Task Opt_out_de_marketing_nasce_suprimido_e_nao_sai()
    {
        await using var db = NovoDb();
        await SemearAsync(db);

        var clienteId = Guid.CreateVersion7();
        // Transacional permitido, marketing NÃO: é o cliente que respondeu SAIR.
        var lookup = new LookupFake
        {
            Cliente = new ClienteMensagens(clienteId, "Ana Lima", "5585988887777", true, true, false),
        };

        await Criar(db, lookup).DispatchAsync(
            EventoDeOs(TenantId, "maintenance.due", clienteId, Guid.CreateVersion7(),
                ("manutencao.item", "troca de óleo"), ("manutencao.previsao", "em 15 dias")), default);
        await db.SaveChangesAsync();

        var mensagem = Assert.Single(await db.OutboxMessages.IgnoreQueryFilters().ToListAsync());
        Assert.Equal(OutboxStatus.Suppressed, mensagem.Status);
        Assert.Equal(SuppressedReason.OptOut, mensagem.SuppressedReason);
        Assert.Null(mensagem.SentAt);
    }

    [Fact]
    public async Task Sem_consentimento_transacional_nada_sai()
    {
        await using var db = NovoDb();
        await SemearAsync(db);

        var clienteId = Guid.CreateVersion7();
        var lookup = new LookupFake
        {
            Cliente = new ClienteMensagens(clienteId, "Zé", "5585977776666", true, false, false),
        };

        await Criar(db, lookup).DispatchAsync(EventoDeOs(TenantId, "service_order.ready", clienteId, Guid.CreateVersion7()), default);
        await db.SaveChangesAsync();

        var mensagem = Assert.Single(await db.OutboxMessages.IgnoreQueryFilters().ToListAsync());
        Assert.Equal(OutboxStatus.Suppressed, mensagem.Status);
        Assert.Equal(SuppressedReason.NoConsent, mensagem.SuppressedReason);
    }

    [Fact]
    public async Task Teto_semanal_de_marketing_suprime_e_avisa_a_recepcao()
    {
        await using var db = NovoDb();
        await SemearAsync(db);
        CriarUsuario(db, UserRole.Receptionist);

        var clienteId = Guid.CreateVersion7();
        for (var i = 0; i < 3; i++)
            db.OutboxMessages.Add(NovaMensagem("radar.matched", "5585999990000", OutboxStatus.Sent, clienteId: clienteId, marketing: true));
        await db.SaveChangesAsync();

        var lookup = new LookupFake
        {
            Cliente = new ClienteMensagens(clienteId, "Sidney", "5585999990000", true, true, true),
        };

        await Criar(db, lookup).DispatchAsync(
            EventoDeOs(TenantId, "warranty.expiring", clienteId, Guid.CreateVersion7(),
                ("garantia.descricao", "pastilhas"), ("garantia.fim", new DateOnly(2026, 12, 20))), default);
        await db.SaveChangesAsync();

        var nova = await db.OutboxMessages.IgnoreQueryFilters()
            .FirstAsync(m => m.EventKey == "warranty.expiring");
        Assert.Equal(OutboxStatus.Suppressed, nova.Status);
        Assert.Equal(SuppressedReason.Limit, nova.SuppressedReason);

        Assert.Contains(await db.Notifications.IgnoreQueryFilters().ToListAsync(), n => n.EventKey == "messaging.limit");
    }

    [Fact]
    public async Task Fora_da_janela_a_mensagem_e_agendada_nunca_descartada()
    {
        await using var db = NovoDb();
        await SemearAsync(db);

        var clienteId = Guid.CreateVersion7();
        var lookup = new LookupFake
        {
            Cliente = new ClienteMensagens(clienteId, "Sidney", "5585999990000", true, true, false),
        };

        await Criar(db, lookup).DispatchAsync(EventoDeOs(TenantId, "service_order.ready", clienteId, Guid.CreateVersion7()), default);
        await db.SaveChangesAsync();

        var mensagem = Assert.Single(await db.OutboxMessages.IgnoreQueryFilters().ToListAsync());
        var local = FusoHorario.ParaLocal(mensagem.ScheduledFor, "America/Sao_Paulo");
        // Qualquer que seja a hora do teste, o horário agendado está DENTRO de 08–20 no fuso do tenant.
        Assert.InRange(local.Hour, 8, 19);
        Assert.Equal(OutboxStatus.Pending, mensagem.Status);
    }

    [Fact]
    public async Task Regra_desligada_nao_despacha_nada()
    {
        await using var db = NovoDb();
        await SemearAsync(db);
        CriarUsuario(db, UserRole.Receptionist);

        var regra = await db.NotificationRules.IgnoreQueryFilters().FirstAsync(r => r.EventKey == "service_order.ready");
        regra.Enabled = false;
        await db.SaveChangesAsync();

        var clienteId = Guid.CreateVersion7();
        var lookup = new LookupFake { Cliente = new ClienteMensagens(clienteId, "Sidney", "5585999990000", true, true, false) };

        await Criar(db, lookup).DispatchAsync(EventoDeOs(TenantId, "service_order.ready", clienteId, Guid.CreateVersion7()), default);
        await db.SaveChangesAsync();

        Assert.Empty(await db.OutboxMessages.IgnoreQueryFilters().ToListAsync());
        Assert.Empty(await db.Notifications.IgnoreQueryFilters().ToListAsync());
    }

    [Fact]
    public async Task Sino_nao_lido_com_a_mesma_chave_e_atualizado_em_vez_de_duplicado()
    {
        await using var db = NovoDb();
        await SemearAsync(db);
        CriarUsuario(db, UserRole.Receptionist);

        var clienteId = Guid.CreateVersion7();
        var osId = Guid.CreateVersion7();
        var lookup = new LookupFake { Cliente = new ClienteMensagens(clienteId, "Sidney", "5585999990000", true, true, false) };
        var dispatcher = Criar(db, lookup);

        await dispatcher.DispatchAsync(EventoDeOs(TenantId, "service_order.ready", clienteId, osId), default);
        await db.SaveChangesAsync();

        // Outro escopo (nova instância): simula um segundo evento igual mais tarde.
        await Criar(db, lookup).DispatchAsync(EventoDeOs(TenantId, "service_order.ready", clienteId, osId), default);
        await db.SaveChangesAsync();

        Assert.Single(await db.Notifications.IgnoreQueryFilters().ToListAsync());
    }

    [Fact]
    public async Task Mensagem_avulsa_usa_o_texto_pronto_e_ignora_o_modelo()
    {
        await using var db = NovoDb();
        await SemearAsync(db);

        var clienteId = Guid.CreateVersion7();
        var lookup = new LookupFake { Cliente = new ClienteMensagens(clienteId, "Sidney", "5585999990000", true, true, false) };

        var evento = new ServiceOrderManualMessageEvent(TenantId, clienteId,
            "Oi Sidney, seu carro está no alinhamento agora.", "5585999990000", null, null);

        await Criar(db, lookup).DispatchAsync(evento, default);
        await db.SaveChangesAsync();

        var mensagem = Assert.Single(await db.OutboxMessages.IgnoreQueryFilters().ToListAsync());
        Assert.Equal("Oi Sidney, seu carro está no alinhamento agora.", mensagem.Body);
    }
}
