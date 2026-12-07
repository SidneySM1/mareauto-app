using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;
using MareAuto.Domain.Events;
using MareAuto.Infrastructure.Data;
using MareAuto.Infrastructure.Services.Common;
using MareAuto.Domain.Abstractions;
using MareAuto.Infrastructure.Services.Integrations;
using MareAuto.Infrastructure.Services.Messaging;
using MareAuto.Infrastructure.Services.Schedule;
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

    // ───────────────────────── grupo da oficina e mídia ─────────────────────────

    /// <summary>
    /// Leitor de integração com o JID do grupo que o teste quiser — é a configuração de
    /// Integrações › WhatsApp (<c>UazapiConfig.GrupoJid</c>).
    /// </summary>
    private sealed class IntegracoesFake(string? grupoJid, bool habilitado = true) : IIntegrationSettingsReader
    {
        public Task<IntegrationSnapshot<TConfig, TSecrets>?> GetAsync<TConfig, TSecrets>(
            Guid tenantId, string provider, CancellationToken ct)
            where TConfig : class, new()
            where TSecrets : class, new()
        {
            var config = new TConfig();
            if (config is UazapiConfig uazapi) uazapi.GrupoJid = grupoJid;

            return Task.FromResult<IntegrationSnapshot<TConfig, TSecrets>?>(
                new IntegrationSnapshot<TConfig, TSecrets>(habilitado, config, new TSecrets(), IntegrationStatus.Ok, null, null));
        }

        public bool IsConfigured(Guid tenantId, string provider) => habilitado;

        public void Invalidate(Guid tenantId, string provider) { }
    }

    private NotificationDispatcher CriarComGrupo(AppDbContext db, IMessagingLookup lookup, string? grupoJid,
        bool habilitado = true) =>
        new(db,
            new RecipientResolver(db, lookup),
            new TemplateRenderer(),
            new SendWindowCalculator(),
            new DedupePolicy(db),
            new ActivityLogger(db, Tenant),
            new PublicLinkTokens(Config),
            Config,
            NullLogger<NotificationDispatcher>.Instance,
            new IntegracoesFake(grupoJid, habilitado));

    private static ClienteMensagens ClienteDemo(Guid id) => new(id, "Sidney Mota", "5585999990000", true, true, false);

    [Fact]
    public async Task Grupo_da_oficina_configurado_em_integracoes_vale_para_as_regras_sem_jid()
    {
        await using var db = NovoDb();
        await SemearAsync(db);
        var clienteId = Guid.CreateVersion7();
        var lookup = new LookupFake { Cliente = ClienteDemo(clienteId) };

        // Nenhuma regra tem GroupJid: antes disto, ligar o grupo exigia colar o mesmo JID em 6 regras
        // — e a sétima, acrescentada depois, nasceria muda.
        await CriarComGrupo(db, lookup, "12036304@g.us")
            .DispatchAsync(EventoDeOs(TenantId, "service_order.checked_in", clienteId, Guid.CreateVersion7()), default);
        await db.SaveChangesAsync();

        var paraOGrupo = await db.OutboxMessages.IgnoreQueryFilters()
            .Where(m => m.Destination == "12036304@g.us").ToListAsync();

        Assert.Single(paraOGrupo);
        // Texto de GRUPO: placa parcial, nunca a placa inteira (MSG-09).
        Assert.Contains("ABC-1*23", paraOGrupo[0].Body);
        Assert.DoesNotContain("ABC-1D23", paraOGrupo[0].Body);
    }

    [Fact]
    public async Task Sem_grupo_configurado_nenhuma_mensagem_de_grupo_sai()
    {
        await using var db = NovoDb();
        await SemearAsync(db);
        var clienteId = Guid.CreateVersion7();
        var lookup = new LookupFake { Cliente = ClienteDemo(clienteId) };

        // Mandar para um grupo que a oficina não escolheu seria vazar movimento de OS numa conversa
        // qualquer: sem JID, o canal de grupo simplesmente não produz mensagem.
        await CriarComGrupo(db, lookup, grupoJid: null)
            .DispatchAsync(EventoDeOs(TenantId, "service_order.checked_in", clienteId, Guid.CreateVersion7()), default);
        await db.SaveChangesAsync();

        Assert.Empty(await db.OutboxMessages.IgnoreQueryFilters()
            .Where(m => m.Destination.EndsWith("@g.us")).ToListAsync());
    }

    [Fact]
    public async Task Integracao_do_whatsapp_desligada_nao_manda_para_o_grupo()
    {
        await using var db = NovoDb();
        await SemearAsync(db);
        var clienteId = Guid.CreateVersion7();
        var lookup = new LookupFake { Cliente = ClienteDemo(clienteId) };

        await CriarComGrupo(db, lookup, "12036304@g.us", habilitado: false)
            .DispatchAsync(EventoDeOs(TenantId, "service_order.checked_in", clienteId, Guid.CreateVersion7()), default);
        await db.SaveChangesAsync();

        Assert.Empty(await db.OutboxMessages.IgnoreQueryFilters()
            .Where(m => m.Destination.EndsWith("@g.us")).ToListAsync());
    }

    [Fact]
    public async Task Jid_da_regra_ganha_do_grupo_da_oficina()
    {
        await using var db = NovoDb();
        await SemearAsync(db);
        var clienteId = Guid.CreateVersion7();
        var lookup = new LookupFake { Cliente = ClienteDemo(clienteId) };

        // Um evento pode ir para um grupo DIFERENTE (ex.: só o dos mecânicos): a regra manda.
        var regra = await db.NotificationRules.IgnoreQueryFilters()
            .FirstAsync(r => r.EventKey == "service_order.checked_in");
        regra.GroupJid = "99999@g.us";
        await db.SaveChangesAsync();

        await CriarComGrupo(db, lookup, "12036304@g.us")
            .DispatchAsync(EventoDeOs(TenantId, "service_order.checked_in", clienteId, Guid.CreateVersion7()), default);
        await db.SaveChangesAsync();

        var destinos = await db.OutboxMessages.IgnoreQueryFilters()
            .Where(m => m.Destination.EndsWith("@g.us")).Select(m => m.Destination).ToListAsync();

        Assert.Equal(["99999@g.us"], destinos);
    }

    [Fact]
    public async Task Fotos_da_entrada_viram_mensagem_de_midia_com_a_foto_anexada()
    {
        await using var db = NovoDb();
        await SemearAsync(db);
        var clienteId = Guid.CreateVersion7();
        var lookup = new LookupFake { Cliente = ClienteDemo(clienteId) };

        var url = "https://oficina.exemplo/api/arquivos/tenants/x/os/frente.jpg?t=1.abc";
        await Criar(db, lookup).DispatchAsync(
            EventoDeOs(TenantId, "service_order.checkin_photos", clienteId, Guid.CreateVersion7(),
                (DomainEventKeys.MidiaUrl, url), (DomainEventKeys.MidiaTipo, "image"), (DomainEventKeys.MidiaNome, "frente.jpg")),
            default);
        await db.SaveChangesAsync();

        var mensagem = Assert.Single(await db.OutboxMessages.IgnoreQueryFilters()
            .Where(m => m.EventKey == "service_order.checkin_photos").ToListAsync());

        Assert.Equal(OutboxChannel.WhatsAppMedia, mensagem.Channel);
        Assert.Equal(url, mensagem.MediaUrl);
        Assert.Equal("image", mensagem.MediaType);
        Assert.Equal("frente.jpg", mensagem.MediaName);
        // O corpo é a LEGENDA da foto e leva o link do álbum: só UMA mídia vai anexada, porque seis
        // mensagens seguidas no mesmo número é o caminho curto para a Meta bloquear o chip.
        Assert.Contains("registramos", mensagem.Body);
        Assert.Contains("/p/os/abc", mensagem.Body);
    }

    [Fact]
    public async Task Sem_url_publica_as_fotos_saem_como_texto_e_nao_quebram()
    {
        await using var db = NovoDb();
        await SemearAsync(db);
        var clienteId = Guid.CreateVersion7();
        var lookup = new LookupFake { Cliente = ClienteDemo(clienteId) };

        // É o que acontece sem `Storage:PublicBaseUrl`: o provedor não conseguiria buscar a imagem,
        // então a mensagem vale como texto em vez de falhar inteira.
        await Criar(db, lookup).DispatchAsync(
            EventoDeOs(TenantId, "service_order.checkin_photos", clienteId, Guid.CreateVersion7()), default);
        await db.SaveChangesAsync();

        var mensagem = Assert.Single(await db.OutboxMessages.IgnoreQueryFilters()
            .Where(m => m.EventKey == "service_order.checkin_photos").ToListAsync());

        Assert.Equal(OutboxChannel.WhatsAppText, mensagem.Channel);
        Assert.Null(mensagem.MediaUrl);
        Assert.Contains("registramos", mensagem.Body);
    }

    // ───────────────────── {{link.agenda}} (AGE-06) ─────────────────────
    // O aviso de revisão (`maintenance.due`) é a mensagem que vai para MAIS gente sem ninguém pedir.
    // Ela carregava `{{link.agenda}}` resolvido para "/p/agenda" — rota que nunca existiu no front.
    // Estes dois testes trancam o antes e o depois: com link publicado, vai o link real; sem link,
    // a frase inteira sai do texto em vez de virar um link quebrado.

    /// <summary>Semeia a configuração do link público já pronta para ligar (serviço + categoria).</summary>
    private PublicBookingSettings LinkPublico(AppDbContext db, bool ligado)
    {
        var config = PublicBookingSeedDefaults.Nova(TenantId);
        config.Enabled = ligado;
        config.AllowedServiceIds = [Guid.CreateVersion7()];
        db.PublicBookingSettings.Add(config);
        return config;
    }

    [Fact]
    public async Task Aviso_de_revisao_leva_o_link_publico_de_agendamento()
    {
        await using var db = NovoDb();
        await SemearAsync(db);
        CriarUsuario(db, UserRole.Receptionist);
        var config = LinkPublico(db, ligado: true);
        await db.SaveChangesAsync();

        var clienteId = Guid.CreateVersion7();
        var lookup = new LookupFake { Cliente = new ClienteMensagens(clienteId, "Sidney Mota", "5585999990000", true, true, true) };

        await Criar(db, lookup).DispatchAsync(
            EventoDeOs(TenantId, "maintenance.due", clienteId, Guid.CreateVersion7(),
                ("manutencao.item", "troca de óleo"), ("manutencao.previsao", "em 15 dias")),
            default);
        await db.SaveChangesAsync();

        var mensagem = Assert.Single(await db.OutboxMessages.IgnoreQueryFilters().Where(m => m.Channel != OutboxChannel.Email).ToListAsync());
        Assert.Contains("escolha um horário", mensagem.Body);
        Assert.Contains("https://app.mareauto.local/p/agendar/", mensagem.Body);
        // Mesmo token do serviço: o que a tela de Configurações mostra é o que o cliente recebe.
        Assert.Contains(new PublicLinkTokens(Config).Create(PublicBookingSettings.EscopoDoLink, config.Id, config.PublicTokenVersion), mensagem.Body);
    }

    [Fact]
    public async Task Sem_link_publico_o_aviso_de_revisao_sai_sem_a_frase_do_link()
    {
        await using var db = NovoDb();
        await SemearAsync(db);
        CriarUsuario(db, UserRole.Receptionist);
        // Caso real da oficina que nunca abriu a tela: nem linha de configuração existe.
        await db.SaveChangesAsync();

        var clienteId = Guid.CreateVersion7();
        var lookup = new LookupFake { Cliente = new ClienteMensagens(clienteId, "Sidney Mota", "5585999990000", true, true, true) };

        await Criar(db, lookup).DispatchAsync(
            EventoDeOs(TenantId, "maintenance.due", clienteId, Guid.CreateVersion7(),
                ("manutencao.item", "troca de óleo"), ("manutencao.previsao", "em 15 dias")),
            default);
        await db.SaveChangesAsync();

        var mensagem = Assert.Single(await db.OutboxMessages.IgnoreQueryFilters().Where(m => m.Channel != OutboxChannel.Email).ToListAsync());
        Assert.DoesNotContain("/p/agenda", mensagem.Body);
        Assert.DoesNotContain("escolha um horário", mensagem.Body);
        // O resto da mensagem continua de pé — e o convite para responder no WhatsApp também.
        Assert.Contains("troca de óleo", mensagem.Body);
        Assert.Contains("Responda aqui", mensagem.Body);
    }

    [Fact]
    public async Task Link_publico_desligado_nao_vira_link_na_mensagem()
    {
        await using var db = NovoDb();
        await SemearAsync(db);
        CriarUsuario(db, UserRole.Receptionist);
        LinkPublico(db, ligado: false);
        await db.SaveChangesAsync();

        var clienteId = Guid.CreateVersion7();
        var lookup = new LookupFake { Cliente = new ClienteMensagens(clienteId, "Sidney Mota", "5585999990000", true, true, true) };

        await Criar(db, lookup).DispatchAsync(
            EventoDeOs(TenantId, "maintenance.due", clienteId, Guid.CreateVersion7(),
                ("manutencao.item", "troca de óleo"), ("manutencao.previsao", "em 15 dias")),
            default);
        await db.SaveChangesAsync();

        var mensagem = Assert.Single(await db.OutboxMessages.IgnoreQueryFilters().Where(m => m.Channel != OutboxChannel.Email).ToListAsync());
        Assert.DoesNotContain("/p/agendar", mensagem.Body);
    }
}
