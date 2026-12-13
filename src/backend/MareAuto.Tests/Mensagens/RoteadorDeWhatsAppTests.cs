using MareAuto.Domain.Abstractions;
using MareAuto.Domain.Enums;
using MareAuto.Infrastructure.Services.Integrations;
using MareAuto.Infrastructure.Services.Messaging;
using MareAuto.Infrastructure.Services.Meta;
using MareAuto.Infrastructure.Workers;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;

namespace MareAuto.Tests.Mensagens;

/// <summary>
/// Roteamento por canal (<c>docs/meta-templates.md</c> §7.6): cliente pela Cloud API da Meta quando
/// a PLATAFORMA a configurou no ambiente (o número oficial não é da oficina), grupo SEMPRE pela
/// uazapi — a Meta não envia para grupo — e nada desaparece em silêncio quando ninguém atende o
/// canal.
/// </summary>
public sealed class RoteadorDeWhatsAppTests : MensagensTestBase
{
    private const string Grupo = "120363000000000000@g.us";
    private const string Celular = "5585999990000";

    /// <summary>
    /// Enviador de mentira: só o que o roteador olha (nome do provedor, se atende grupo e, para o
    /// banner, o estado da sessão). <see cref="ConsultasDeStatus"/> conta as consultas, porque "não
    /// perguntar à Meta" é parte do contrato — <c>GetStatusAsync</c> dela bate na Graph API.
    /// </summary>
    private sealed class EnviadorFake(string provedor, bool atendeGrupo, WhatsAppStatus? status = null) : IWhatsAppSender
    {
        private readonly WhatsAppStatus _status = status ?? new WhatsAppStatus(true, "connected", null, null);

        public int ConsultasDeStatus { get; private set; }

        public string Provedor { get; } = provedor;
        public bool AtendeGrupo { get; } = atendeGrupo;

        public Task<SendResult> SendTextAsync(Guid t, string d, string texto, CancellationToken ct) =>
            Task.FromResult(SendResult.Sucesso("fake"));
        public Task<SendResult> SendTemplateAsync(Guid t, string d, PedidoDeTemplate p, CancellationToken ct) =>
            Task.FromResult(SendResult.Sucesso("fake"));
        public Task<SendResult> SendMediaAsync(Guid t, string d, MediaMessage m, CancellationToken ct) =>
            Task.FromResult(SendResult.Sucesso("fake"));
        public Task<WhatsAppStatus> GetStatusAsync(Guid t, CancellationToken ct)
        {
            ConsultasDeStatus++;
            return Task.FromResult(_status);
        }
        public Task<IReadOnlyList<WhatsAppGroup>> ListGroupsAsync(Guid t, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<WhatsAppGroup>>([]);
    }

    /// <summary>
    /// Integrações de mentira: só a lista de providers habilitados nesta oficina. Vale para a
    /// uazapi, que é por tenant — a Meta NÃO passa mais por aqui.
    /// </summary>
    private sealed class IntegracoesFake(params string[] habilitados) : IIntegrationSettingsReader
    {
        private readonly HashSet<string> _habilitados = new(habilitados, StringComparer.OrdinalIgnoreCase);

        public Task<IntegrationSnapshot<TConfig, TSecrets>?> GetAsync<TConfig, TSecrets>(
            Guid tenantId, string provider, CancellationToken ct)
            where TConfig : class, new()
            where TSecrets : class, new() =>
            Task.FromResult<IntegrationSnapshot<TConfig, TSecrets>?>(null);

        public bool IsConfigured(Guid tenantId, string provider)
        {
            // O roteador não tem mais o que perguntar sobre a Meta: ela é configuração de
            // plataforma (ConfiguracaoDaMeta, do ambiente) e não tem linha no banco. Se alguém
            // reintroduzir a consulta, este teste explica por que ela está errada.
            Assert.NotEqual(IntegrationProviders.Meta, provider);
            return _habilitados.Contains(provider);
        }

        public void Invalidate(Guid tenantId, string provider) { }
    }

    private static readonly EnviadorFake Uazapi = new(IntegrationProviders.Uazapi, atendeGrupo: true);
    private static readonly EnviadorFake Meta = new(IntegrationProviders.Meta, atendeGrupo: false);

    /// <summary>Ambiente COM a Cloud API da Meta configurada (id do número e token da plataforma).</summary>
    private static ConfiguracaoDaMeta MetaNoAmbiente() =>
        new(new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            [ConfiguracaoDaMeta.ChavePhoneNumberId] = "109876543210987",
            [ConfiguracaoDaMeta.ChaveToken] = "EAAG-token-de-sistema",
        }).Build());

    /// <summary>Ambiente SEM a Meta — o servidor que não configurou o WhatsApp oficial.</summary>
    private static ConfiguracaoDaMeta SemMetaNoAmbiente() =>
        new(new ConfigurationBuilder().Build());

    /// <summary>
    /// O roteador com a Meta configurada no ambiente. <paramref name="habilitados"/> continua sendo
    /// a lista de integrações POR TENANT (na prática, a uazapi).
    /// </summary>
    private static RoteadorDeWhatsApp ComMeta(IEnumerable<IWhatsAppSender> enviadores, params string[] habilitados) =>
        new(enviadores, NullLogger<RoteadorDeWhatsApp>.Instance, new IntegracoesFake(habilitados), MetaNoAmbiente());

    /// <summary>O roteador sem a Meta no ambiente: tudo tem de sair pela sessão.</summary>
    private static RoteadorDeWhatsApp SemMeta(IEnumerable<IWhatsAppSender> enviadores, params string[] habilitados) =>
        new(enviadores, NullLogger<RoteadorDeWhatsApp>.Instance, new IntegracoesFake(habilitados), SemMetaNoAmbiente());

    /// <summary>Parâmetros gravados, como o despachante grava — é o que autoriza o envio por template.</summary>
    private static string Parametros(string eventKey) =>
        ParametrosDaMeta.Json(eventKey, new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            ["cliente.primeiroNome"] = "Sidney",
            ["veiculo.modelo"] = "Civic",
            ["veiculo.placa"] = "ABC-1D23",
            ["os.total"] = 1289.90m,
            ["oficina.horario"] = "seg a sex, 8h às 18h",
        }, null)!;

    // ───────────────────────── cliente ─────────────────────────

    [Fact]
    public void Cliente_com_a_Meta_configurada_no_ambiente_sai_por_template_na_Meta()
    {
        var rota = ComMeta([Uazapi, Meta], IntegrationProviders.Uazapi)
            .Escolher(TenantId, Celular, Guid.CreateVersion7(), "service_order.ready", Parametros("service_order.ready"));

        Assert.Same(Meta, rota.Enviador);
        Assert.True(rota.PorTemplate);
        Assert.Equal("koryumm_service_order_ready", rota.NomeDoTemplate);
    }

    /// <summary>Servidor sem <c>Meta__PhoneNumberId</c>/<c>Meta__Token</c>: a oficina não fica muda.</summary>
    [Fact]
    public void Cliente_sem_a_Meta_no_ambiente_sai_pela_uazapi_em_texto()
    {
        var rota = SemMeta([Uazapi, Meta], IntegrationProviders.Uazapi)
            .Escolher(TenantId, Celular, Guid.CreateVersion7(), "service_order.ready", Parametros("service_order.ready"));

        Assert.Same(Uazapi, rota.Enviador);
        Assert.False(rota.PorTemplate);
        Assert.Null(rota.NomeDoTemplate);
    }

    /// <summary>
    /// Sem nada injetado (nem leitor de integrações, nem configuração da Meta) não há como saber se
    /// a Cloud API existe — e na dúvida vale a uazapi, que manda texto livre e não depende de
    /// template aprovado.
    /// </summary>
    [Fact]
    public void Sem_configuracao_injetada_o_cliente_sai_pela_uazapi()
    {
        var rota = new RoteadorDeWhatsApp([Uazapi, Meta], NullLogger<RoteadorDeWhatsApp>.Instance)
            .Escolher(TenantId, Celular, Guid.CreateVersion7(), "service_order.ready", Parametros("service_order.ready"));

        Assert.Same(Uazapi, rota.Enviador);
        Assert.False(rota.PorTemplate);
    }

    /// <summary>
    /// Evento sem template aprovado NÃO vira mensagem perdida: cai na uazapi, que é por onde ele já
    /// saía antes da migração. Suprimir seria apagar o aviso por causa de uma lacuna do catálogo.
    /// </summary>
    [Fact]
    public void Evento_sem_template_na_Meta_cai_na_uazapi()
    {
        var rota = ComMeta([Uazapi, Meta], IntegrationProviders.Uazapi)
            .Escolher(TenantId, Celular, Guid.CreateVersion7(), "evento.sem.template", templateParamsJson: null);

        Assert.Same(Uazapi, rota.Enviador);
        Assert.False(rota.PorTemplate);
    }

    /// <summary>Linha antiga, gravada antes da coluna existir: a Meta recusa template sem parâmetro.</summary>
    [Fact]
    public void Mensagem_sem_parametros_gravados_cai_na_uazapi()
    {
        var rota = ComMeta([Uazapi, Meta], IntegrationProviders.Uazapi)
            .Escolher(TenantId, Celular, Guid.CreateVersion7(), "service_order.ready", templateParamsJson: null);

        Assert.Same(Uazapi, rota.Enviador);
        Assert.False(rota.PorTemplate);
    }

    /// <summary>Evento com template e parâmetros, mas sem uazapi e sem a Meta no ambiente: ninguém atende.</summary>
    [Fact]
    public void Cliente_sem_nenhum_provedor_que_atenda_e_suprimido_com_motivo()
    {
        var rota = SemMeta([Meta])
            .Escolher(TenantId, Celular, Guid.CreateVersion7(), "service_order.ready", Parametros("service_order.ready"));

        Assert.True(rota.Suprimir);
        Assert.Contains("Meta", rota.Motivo);
    }

    // ───────────────────────── grupo ─────────────────────────

    /// <summary>
    /// O teste que mais importa: mandar grupo para a Cloud API é erro garantido, então nem com a
    /// Meta habilitada o grupo sai por ela.
    /// </summary>
    [Fact]
    public void Grupo_sai_pela_uazapi_mesmo_com_a_Meta_configurada()
    {
        var rota = ComMeta([Meta, Uazapi], IntegrationProviders.Uazapi)
            .Escolher(TenantId, Grupo, customerId: null, "service_order.ready", Parametros("service_order.ready"));

        Assert.Same(Uazapi, rota.Enviador);
        Assert.False(rota.PorTemplate);
        Assert.Equal(RoteadorDeWhatsApp.Audiencia.Grupo, rota.Audiencia);
    }

    /// <summary>
    /// Grupo com CustomerId preenchido (mensagem de OS que também vai ao grupo) continua sendo
    /// grupo: quem decide é o destino, não o cliente da linha.
    /// </summary>
    [Fact]
    public void Jid_de_grupo_manda_mais_que_o_cliente_da_linha()
    {
        var rota = ComMeta([Meta, Uazapi], IntegrationProviders.Uazapi)
            .Escolher(TenantId, Grupo, Guid.CreateVersion7(), "service_order.ready", Parametros("service_order.ready"));

        Assert.Same(Uazapi, rota.Enviador);
        Assert.Equal(RoteadorDeWhatsApp.Audiencia.Grupo, rota.Audiencia);
    }

    [Fact]
    public void Grupo_sem_provedor_de_sessao_e_suprimido_e_nunca_tentado_na_Meta()
    {
        var rota = ComMeta([Meta])
            .Escolher(TenantId, Grupo, customerId: null, "service_order.ready", Parametros("service_order.ready"));

        Assert.True(rota.Suprimir);
        Assert.Contains("grupo", rota.Motivo, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Grupo_com_a_uazapi_desligada_e_suprimido_com_o_motivo()
    {
        var rota = ComMeta([Meta, Uazapi])
            .Escolher(TenantId, Grupo, customerId: null, "service_order.ready", Parametros("service_order.ready"));

        Assert.True(rota.Suprimir);
        Assert.Contains("uazapi", rota.Motivo, StringComparison.OrdinalIgnoreCase);
    }

    // ───────────────────────── equipe ─────────────────────────

    [Fact]
    public void Equipe_sai_pela_uazapi_mesmo_com_a_Meta_configurada()
    {
        var rota = ComMeta([Meta, Uazapi], IntegrationProviders.Uazapi)
            .Escolher(TenantId, Celular, customerId: null, "part.low_stock", templateParamsJson: null);

        Assert.Same(Uazapi, rota.Enviador);
        Assert.False(rota.PorTemplate);
        Assert.Equal(RoteadorDeWhatsApp.Audiencia.Equipe, rota.Audiencia);
    }

    // ───────────────────── "há canal para o cliente?" (banner do Radar) ─────────────────────
    //
    // A pergunta do banner do deck ("WhatsApp desconectado: o Match continua e a mensagem fica na
    // fila de envio") NÃO é "a sessão está pareada". O Radar perguntava a sessão — pedia um
    // `IWhatsAppSender` só, que por ordem de registro é a uazapi — e por isso o aviso continuaria
    // aparecendo numa plataforma com a Meta configurada e funcionando, mentindo para a oficina.

    private static WhatsAppStatus SessaoCaida => new(true, "disconnected", null, "QR Code expirado.");
    private static WhatsAppStatus SessaoSemConfigurar => WhatsAppStatus.NaoConfigurado;

    [Fact]
    public async Task Com_a_Meta_configurada_ha_canal_para_o_cliente_mesmo_sem_sessao_pareada()
    {
        var uazapi = new EnviadorFake(IntegrationProviders.Uazapi, atendeGrupo: true, SessaoCaida);

        Assert.True(await ComMeta([uazapi, Meta]).AtendeClienteAsync(TenantId, default));
    }

    /// <summary>
    /// E sem gastar rede: <c>MetaWhatsAppSender.GetStatusAsync</c> bate na Graph API, e o banner é
    /// lido em toda requisição da fila — a tela que a recepção deixa aberta o dia inteiro.
    /// </summary>
    [Fact]
    public async Task A_Meta_nao_e_consultada_pela_rede_para_responder_o_banner()
    {
        var meta = new EnviadorFake(IntegrationProviders.Meta, atendeGrupo: false);
        var uazapi = new EnviadorFake(IntegrationProviders.Uazapi, atendeGrupo: true, SessaoCaida);

        Assert.True(await ComMeta([uazapi, meta]).AtendeClienteAsync(TenantId, default));

        Assert.Equal(0, meta.ConsultasDeStatus);
        // A sessão também não: a Meta já respondeu, e o estado dela vem do ambiente.
        Assert.Equal(0, uazapi.ConsultasDeStatus);
    }

    [Fact]
    public async Task Sem_a_Meta_no_ambiente_quem_responde_e_a_sessao_conectada()
    {
        var uazapi = new EnviadorFake(IntegrationProviders.Uazapi, atendeGrupo: true);

        Assert.True(await SemMeta([uazapi]).AtendeClienteAsync(TenantId, default));
        Assert.Equal(1, uazapi.ConsultasDeStatus);
    }

    [Fact]
    public async Task Sem_a_Meta_e_com_a_sessao_caida_nao_ha_canal_para_o_cliente()
    {
        var uazapi = new EnviadorFake(IntegrationProviders.Uazapi, atendeGrupo: true, SessaoCaida);

        Assert.False(await SemMeta([uazapi]).AtendeClienteAsync(TenantId, default));
    }

    /// <summary>Oficina que nem preencheu a uazapi: o provedor existe, a integração não.</summary>
    [Fact]
    public async Task Sessao_sem_configurar_nao_e_canal()
    {
        var uazapi = new EnviadorFake(IntegrationProviders.Uazapi, atendeGrupo: true, SessaoSemConfigurar);

        Assert.False(await SemMeta([uazapi]).AtendeClienteAsync(TenantId, default));
    }

    [Fact]
    public async Task Sem_provedor_nenhum_registrado_nao_ha_canal()
    {
        Assert.False(await SemMeta([]).AtendeClienteAsync(TenantId, default));
    }

    // ───────────────────────── a supressão na fila ─────────────────────────

    /// <summary>
    /// Linha que ninguém atende morre com o motivo em <c>LastError</c> (é o que a Fila mostra) e SEM
    /// gastar tentativa: não houve tentativa, houve decisão. E só uma instância suprime.
    /// </summary>
    [Fact]
    public async Task Suprimir_grava_o_motivo_sem_gastar_tentativa()
    {
        await using var db = NovoDb();
        var mensagem = NovaMensagem("service_order.ready", Grupo);
        db.OutboxMessages.Add(mensagem);
        await db.SaveChangesAsync();

        const string motivo = "O grupo da oficina só recebe pela uazapi.";
        Assert.True(await OutboxWorker.SuprimirAsync(db, mensagem.Id, motivo, default));
        Assert.False(await OutboxWorker.SuprimirAsync(db, mensagem.Id, motivo, default));

        await using var leitura = NovoDb();
        var salva = await leitura.OutboxMessages.IgnoreQueryFilters().FirstAsync(m => m.Id == mensagem.Id);
        Assert.Equal(OutboxStatus.Suppressed, salva.Status);
        Assert.Equal(SuppressedReason.Cancelled, salva.SuppressedReason);
        Assert.Equal(motivo, salva.LastError);
        Assert.Equal(0, salva.Attempts);
    }
}
