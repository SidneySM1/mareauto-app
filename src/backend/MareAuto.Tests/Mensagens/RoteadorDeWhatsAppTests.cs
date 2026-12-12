using MareAuto.Domain.Abstractions;
using MareAuto.Domain.Enums;
using MareAuto.Infrastructure.Services.Integrations;
using MareAuto.Infrastructure.Services.Messaging;
using MareAuto.Infrastructure.Services.Meta;
using MareAuto.Infrastructure.Workers;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace MareAuto.Tests.Mensagens;

/// <summary>
/// Roteamento por canal (<c>docs/meta-templates.md</c> §7.6): cliente pela Cloud API da Meta quando a
/// oficina a configurou, grupo SEMPRE pela uazapi — a Meta não envia para grupo — e nada desaparece
/// em silêncio quando ninguém atende o canal.
/// </summary>
public sealed class RoteadorDeWhatsAppTests : MensagensTestBase
{
    private const string Grupo = "120363000000000000@g.us";
    private const string Celular = "5585999990000";

    /// <summary>Enviador de mentira: só o que o roteador olha (nome do provedor e se atende grupo).</summary>
    private sealed class EnviadorFake(string provedor, bool atendeGrupo) : IWhatsAppSender
    {
        public string Provedor { get; } = provedor;
        public bool AtendeGrupo { get; } = atendeGrupo;

        public Task<SendResult> SendTextAsync(Guid t, string d, string texto, CancellationToken ct) =>
            Task.FromResult(SendResult.Sucesso("fake"));
        public Task<SendResult> SendTemplateAsync(Guid t, string d, PedidoDeTemplate p, CancellationToken ct) =>
            Task.FromResult(SendResult.Sucesso("fake"));
        public Task<SendResult> SendMediaAsync(Guid t, string d, MediaMessage m, CancellationToken ct) =>
            Task.FromResult(SendResult.Sucesso("fake"));
        public Task<WhatsAppStatus> GetStatusAsync(Guid t, CancellationToken ct) =>
            Task.FromResult(new WhatsAppStatus(true, "connected", null, null));
        public Task<IReadOnlyList<WhatsAppGroup>> ListGroupsAsync(Guid t, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<WhatsAppGroup>>([]);
    }

    /// <summary>Integrações de mentira: só a lista de providers habilitados nesta oficina.</summary>
    private sealed class IntegracoesFake(params string[] habilitados) : IIntegrationSettingsReader
    {
        private readonly HashSet<string> _habilitados = new(habilitados, StringComparer.OrdinalIgnoreCase);

        public Task<IntegrationSnapshot<TConfig, TSecrets>?> GetAsync<TConfig, TSecrets>(
            Guid tenantId, string provider, CancellationToken ct)
            where TConfig : class, new()
            where TSecrets : class, new() =>
            Task.FromResult<IntegrationSnapshot<TConfig, TSecrets>?>(null);

        public bool IsConfigured(Guid tenantId, string provider) => _habilitados.Contains(provider);
        public void Invalidate(Guid tenantId, string provider) { }
    }

    private static readonly EnviadorFake Uazapi = new(IntegrationProviders.Uazapi, atendeGrupo: true);
    private static readonly EnviadorFake Meta = new(IntegrationProviders.Meta, atendeGrupo: false);

    private static RoteadorDeWhatsApp Roteador(IEnumerable<IWhatsAppSender> enviadores, params string[] habilitados) =>
        new(enviadores, NullLogger<RoteadorDeWhatsApp>.Instance, new IntegracoesFake(habilitados));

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
    public void Cliente_com_a_Meta_habilitada_sai_por_template_na_Meta()
    {
        var rota = Roteador([Uazapi, Meta], IntegrationProviders.Meta, IntegrationProviders.Uazapi)
            .Escolher(TenantId, Celular, Guid.CreateVersion7(), "service_order.ready", Parametros("service_order.ready"));

        Assert.Same(Meta, rota.Enviador);
        Assert.True(rota.PorTemplate);
        Assert.Equal("koryumm_service_order_ready", rota.NomeDoTemplate);
    }

    [Fact]
    public void Cliente_com_a_Meta_desligada_sai_pela_uazapi_em_texto()
    {
        var rota = Roteador([Uazapi, Meta], IntegrationProviders.Uazapi)
            .Escolher(TenantId, Celular, Guid.CreateVersion7(), "service_order.ready", Parametros("service_order.ready"));

        Assert.Same(Uazapi, rota.Enviador);
        Assert.False(rota.PorTemplate);
        Assert.Null(rota.NomeDoTemplate);
    }

    /// <summary>
    /// Sem o módulo de integrações não há como saber se a Meta está habilitada — e na dúvida vale a
    /// uazapi, que manda texto livre e não depende de template aprovado.
    /// </summary>
    [Fact]
    public void Sem_leitor_de_integracoes_o_cliente_sai_pela_uazapi()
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
        var rota = Roteador([Uazapi, Meta], IntegrationProviders.Meta, IntegrationProviders.Uazapi)
            .Escolher(TenantId, Celular, Guid.CreateVersion7(), "evento.sem.template", templateParamsJson: null);

        Assert.Same(Uazapi, rota.Enviador);
        Assert.False(rota.PorTemplate);
    }

    /// <summary>Linha antiga, gravada antes da coluna existir: a Meta recusa template sem parâmetro.</summary>
    [Fact]
    public void Mensagem_sem_parametros_gravados_cai_na_uazapi()
    {
        var rota = Roteador([Uazapi, Meta], IntegrationProviders.Meta, IntegrationProviders.Uazapi)
            .Escolher(TenantId, Celular, Guid.CreateVersion7(), "service_order.ready", templateParamsJson: null);

        Assert.Same(Uazapi, rota.Enviador);
        Assert.False(rota.PorTemplate);
    }

    /// <summary>Evento com template e parâmetros, mas sem uazapi e sem Meta habilitada: ninguém atende.</summary>
    [Fact]
    public void Cliente_sem_nenhum_provedor_que_atenda_e_suprimido_com_motivo()
    {
        var rota = Roteador([Meta])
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
    public void Grupo_sai_pela_uazapi_mesmo_com_a_Meta_habilitada()
    {
        var rota = Roteador([Meta, Uazapi], IntegrationProviders.Meta, IntegrationProviders.Uazapi)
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
        var rota = Roteador([Meta, Uazapi], IntegrationProviders.Meta, IntegrationProviders.Uazapi)
            .Escolher(TenantId, Grupo, Guid.CreateVersion7(), "service_order.ready", Parametros("service_order.ready"));

        Assert.Same(Uazapi, rota.Enviador);
        Assert.Equal(RoteadorDeWhatsApp.Audiencia.Grupo, rota.Audiencia);
    }

    [Fact]
    public void Grupo_sem_provedor_de_sessao_e_suprimido_e_nunca_tentado_na_Meta()
    {
        var rota = Roteador([Meta], IntegrationProviders.Meta)
            .Escolher(TenantId, Grupo, customerId: null, "service_order.ready", Parametros("service_order.ready"));

        Assert.True(rota.Suprimir);
        Assert.Contains("grupo", rota.Motivo, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Grupo_com_a_uazapi_desligada_e_suprimido_com_o_motivo()
    {
        var rota = Roteador([Meta, Uazapi], IntegrationProviders.Meta)
            .Escolher(TenantId, Grupo, customerId: null, "service_order.ready", Parametros("service_order.ready"));

        Assert.True(rota.Suprimir);
        Assert.Contains("uazapi", rota.Motivo, StringComparison.OrdinalIgnoreCase);
    }

    // ───────────────────────── equipe ─────────────────────────

    [Fact]
    public void Equipe_sai_pela_uazapi_mesmo_com_a_Meta_habilitada()
    {
        var rota = Roteador([Meta, Uazapi], IntegrationProviders.Meta, IntegrationProviders.Uazapi)
            .Escolher(TenantId, Celular, customerId: null, "part.low_stock", templateParamsJson: null);

        Assert.Same(Uazapi, rota.Enviador);
        Assert.False(rota.PorTemplate);
        Assert.Equal(RoteadorDeWhatsApp.Audiencia.Equipe, rota.Audiencia);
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
