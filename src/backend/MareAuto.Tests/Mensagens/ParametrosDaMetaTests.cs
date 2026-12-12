using MareAuto.Domain.Abstractions;
using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;
using MareAuto.Domain.Events;
using MareAuto.Infrastructure.Data;
using MareAuto.Infrastructure.Services.Common;
using MareAuto.Infrastructure.Services.Integrations;
using MareAuto.Infrastructure.Services.Messaging;
using MareAuto.Infrastructure.Services.Meta;
using MareAuto.Infrastructure.Services.Schedule;
using MareAuto.Infrastructure.Services.Security;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;

namespace MareAuto.Tests.Mensagens;

/// <summary>
/// Os parâmetros do template da Meta (<c>docs/meta-templates.md</c> §5): a ORDEM, que é contrato com
/// o template aprovado, e o saneamento, que é a diferença entre a mensagem sair e a Meta recusar o
/// envio inteiro por causa de um valor vazio ou com quebra de linha.
/// </summary>
public sealed class ParametrosDaMetaTests : MensagensTestBase
{
    // ───────────────────────── a ordem ─────────────────────────

    /// <summary>
    /// Os dois catálogos — nome do template e ordem dos parâmetros — têm de falar do mesmo conjunto
    /// de eventos e da mesma quantidade de <c>{{n}}</c>. Se um crescer sem o outro, é aqui que se
    /// descobre, e não num envio recusado pela Meta.
    /// </summary>
    [Fact]
    public void Cada_template_da_Meta_tem_a_quantidade_certa_de_parametros()
    {
        foreach (var template in TemplatesDaMeta.Todos)
        {
            var nomes = ParametrosDaMeta.Nomes(template.EventKey);
            Assert.NotNull(nomes);
            Assert.Equal(template.Parametros, nomes!.Count);
        }

        Assert.Equal(TemplatesDaMeta.Todos.Count, ParametrosDaMeta.Eventos.Count());
    }

    [Fact]
    public void Evento_fora_do_catalogo_nao_tem_parametros()
    {
        Assert.Null(ParametrosDaMeta.Nomes("evento.que.nao.existe"));
        Assert.Null(ParametrosDaMeta.Json("evento.que.nao.existe", new Dictionary<string, object?>(), null));
    }

    /// <summary>
    /// <c>koryumm_service_order_ready</c>: <c>{{1}}</c> primeiro nome, <c>{{2}}</c> modelo,
    /// <c>{{3}}</c> placa, <c>{{4}}</c> total, <c>{{5}}</c> horário — e o dinheiro formatado igual ao
    /// do corpo que fica no histórico.
    /// </summary>
    [Fact]
    public void Ordem_de_service_order_ready_segue_o_catalogo()
    {
        var vars = new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            ["cliente.primeiroNome"] = "Sidney",
            ["veiculo.modelo"] = "Civic",
            ["veiculo.placa"] = "ABC-1D23",
            ["os.total"] = 1289.90m,
            ["oficina.horario"] = "seg a sex, 8h às 18h",
            ["os.link"] = "https://app.mareauto.local/p/os/abc",
        };

        var parametros = ParametrosDaMeta.Ler(ParametrosDaMeta.Json("service_order.ready", vars, null));

        Assert.Equal(["Sidney", "Civic", "ABC-1D23", "R$ 1.289,90", "seg a sex, 8h às 18h"], parametros);
    }

    /// <summary>
    /// <c>koryumm_payment_received</c> começa pelo VALOR, não pelo nome do cliente — é o caso que
    /// prova que a ordem vem do template aprovado e não da ordem em que o sistema pensa os dados.
    /// </summary>
    [Fact]
    public void Ordem_de_payment_received_comeca_pelo_valor()
    {
        var vars = new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            ["cliente.primeiroNome"] = "Sidney",
            ["pagamento.valor"] = 600.00m,
            ["pagamento.forma"] = "PIX",
            ["os.numero"] = 1234,
        };

        var parametros = ParametrosDaMeta.Ler(ParametrosDaMeta.Json("payment.received", vars, null));

        Assert.Equal(["R$ 600,00", "PIX", "1234", "Sidney"], parametros);
    }

    // ───────────────────────── o saneamento ─────────────────────────

    /// <summary>
    /// Valor que falta vira travessão. A Meta recusa o envio INTEIRO por um parâmetro vazio: sem
    /// isto, uma oficina que não preencheu o horário de retirada deixaria de avisar que o carro
    /// está pronto.
    /// </summary>
    [Fact]
    public void Parametro_vazio_ou_ausente_vira_travessao()
    {
        var vars = new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            ["cliente.primeiroNome"] = "Sidney",
            ["veiculo.modelo"] = "Civic",
            ["veiculo.placa"] = "   ",   // só espaço
            ["os.total"] = null,          // nulo
            // oficina.horario nem existe no dicionário
        };

        var parametros = ParametrosDaMeta.Ler(ParametrosDaMeta.Json("service_order.ready", vars, null));

        Assert.Equal(["Sidney", "Civic", ParametrosDaMeta.ValorAusente, ParametrosDaMeta.ValorAusente, ParametrosDaMeta.ValorAusente],
            parametros);
        Assert.DoesNotContain(parametros, p => p.Length == 0);
    }

    [Theory]
    [InlineData("1. Pastilhas\n2. Óleo", "1. Pastilhas 2. Óleo")]
    [InlineData("linha\r\noutra", "linha outra")]
    [InlineData("com\ttabulação", "com tabulação")]
    [InlineData("quatro     espaços", "quatro espaços")]
    [InlineData("  sobra espaço  ", "sobra espaço")]
    public void Quebra_de_linha_tabulacao_e_espaco_repetido_somem(string bruto, string esperado) =>
        Assert.Equal(esperado, ParametrosDaMeta.Sanear(bruto));

    [Fact]
    public void Valor_gigante_e_cortado_no_teto_da_Meta()
    {
        var saneado = ParametrosDaMeta.Sanear(new string('a', ParametrosDaMeta.TamanhoMaximoDoValor + 50));

        Assert.Equal(ParametrosDaMeta.TamanhoMaximoDoValor, saneado.Length);
        Assert.EndsWith("…", saneado);
    }

    /// <summary>
    /// <c>radar.matched</c> ainda publica a frase inteira em <c>radar.sugestao</c>
    /// (docs/meta-templates.md §7.2): o parâmetro usa ela, saneada, em vez de mandar um travessão
    /// no lugar do sinal.
    /// </summary>
    [Fact]
    public void Radar_usa_a_sugestao_enquanto_o_sinal_nao_vem_no_evento()
    {
        var vars = new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            ["cliente.primeiroNome"] = "Sidney",
            ["veiculo.modelo"] = "Civic",
            ["oficina.nome"] = "Maré Auto",
            ["radar.sugestao"] = "a revisão de 40 mil está vencida\ne a correia também",
        };

        var parametros = ParametrosDaMeta.Ler(ParametrosDaMeta.Json("radar.matched", vars, null));

        Assert.Equal("a revisão de 40 mil está vencida e a correia também", parametros[3]);
    }

    [Fact]
    public void Coluna_invalida_ou_vazia_nao_estoura_no_worker()
    {
        Assert.Empty(ParametrosDaMeta.Ler(null));
        Assert.Empty(ParametrosDaMeta.Ler("   "));
        Assert.Empty(ParametrosDaMeta.Ler("{isto não é um array}"));
    }

    // ───────────────────────── pelo despachante, com banco ─────────────────────────

    /// <summary>Ponte falsa para clientes/OS (os dois módulos são de outro dono).</summary>
    private sealed class LookupFake : IMessagingLookup
    {
        public ClienteMensagens? Cliente { get; set; }

        public Task<ClienteMensagens?> ClienteAsync(Guid t, Guid c, CancellationToken ct) => Task.FromResult(Cliente);
        public Task<IReadOnlyList<ClienteMensagens>> ClientesPorTelefoneAsync(Guid t, string tel, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<ClienteMensagens>>(Cliente is null ? [] : [Cliente]);
        public Task<OsMensagens?> OsAbertaDoClienteAsync(Guid t, Guid c, CancellationToken ct) => Task.FromResult<OsMensagens?>(null);
        public Task<OsMensagens?> OsAsync(Guid t, Guid id, CancellationToken ct) => Task.FromResult<OsMensagens?>(null);
        public Task<bool> MarcarClienteRespondeuAsync(Guid t, Guid os, DateTime q, CancellationToken ct) => Task.FromResult(true);
        public Task<bool> DesligarMarketingAsync(Guid t, Guid c, CancellationToken ct) => Task.FromResult(true);
    }

    /// <summary>Integrações falsas: a uazapi habilitada com um grupo escolhido, para a linha de grupo nascer.</summary>
    private sealed class IntegracoesFake : IIntegrationSettingsReader
    {
        public Task<IntegrationSnapshot<TConfig, TSecrets>?> GetAsync<TConfig, TSecrets>(
            Guid tenantId, string provider, CancellationToken ct)
            where TConfig : class, new()
            where TSecrets : class, new()
        {
            var config = new TConfig();
            if (config is UazapiConfig uazapi) uazapi.GrupoJid = "120363000000000000@g.us";

            return Task.FromResult<IntegrationSnapshot<TConfig, TSecrets>?>(
                new IntegrationSnapshot<TConfig, TSecrets>(true, config, new TSecrets(), IntegrationStatus.Ok, null, null));
        }

        public bool IsConfigured(Guid tenantId, string provider) => true;
        public void Invalidate(Guid tenantId, string provider) { }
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
            NullLogger<NotificationDispatcher>.Instance,
            new IntegracoesFake());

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

    /// <summary>
    /// O despachante é quem grava os parâmetros, porque é o único ponto em que o dicionário de
    /// variáveis ainda existe. E grava só no canal do CLIENTE: a linha do grupo sai pela uazapi em
    /// texto livre e não tem template na Meta.
    /// </summary>
    [Fact]
    public async Task Despachante_grava_os_parametros_no_cliente_e_nao_no_grupo()
    {
        await using var db = NovoDb();
        await SemearAsync(db);
        CriarUsuario(db, UserRole.Receptionist);

        var clienteId = Guid.CreateVersion7();
        var lookup = new LookupFake
        {
            Cliente = new ClienteMensagens(clienteId, "Sidney Mota", "5585999990000", true, true, false),
        };

        var osId = Guid.CreateVersion7();
        var evento = new GenericDomainEvent("service_order.ready", TenantId, "ServiceOrder", osId,
            new Dictionary<string, object?>(StringComparer.Ordinal)
            {
                ["os.numero"] = 1234,
                ["os.total"] = 1289.90m,
                ["os.link"] = "https://app.mareauto.local/p/os/abc",
                ["veiculo.modelo"] = "Civic",
                ["veiculo.placa"] = "ABC-1D23",
                ["veiculo.placaParcial"] = "ABC-1*23",
                ["oficina.horario"] = "seg a sex, 8h às 18h",
                [DomainEventKeys.Link] = $"/os/{osId}",
            })
        { CustomerId = clienteId };

        await Criar(db, lookup).DispatchAsync(evento, default);
        await db.SaveChangesAsync();

        var fila = await db.OutboxMessages.IgnoreQueryFilters().ToListAsync();

        var doCliente = Assert.Single(fila, m => m.CustomerId == clienteId);
        Assert.Equal(["Sidney", "Civic", "ABC-1D23", "R$ 1.289,90", "seg a sex, 8h às 18h"],
            ParametrosDaMeta.Ler(doCliente.TemplateParamsJson));
        // O corpo renderizado CONTINUA gravado: é o que a uazapi envia e o que a tela mostra.
        Assert.Contains("R$ 1.289,90", doCliente.Body);

        var doGrupo = Assert.Single(fila, m => m.Destination.EndsWith("@g.us", StringComparison.Ordinal));
        Assert.Null(doGrupo.TemplateParamsJson);
    }

    /// <summary>
    /// Segundo evento, com outra ordem e outro formato (data no fuso do tenant), pelo caminho real do
    /// despachante.
    /// </summary>
    [Fact]
    public async Task Despachante_grava_a_ordem_de_warranty_expiring()
    {
        await using var db = NovoDb();
        await SemearAsync(db);

        var clienteId = Guid.CreateVersion7();
        var lookup = new LookupFake
        {
            Cliente = new ClienteMensagens(clienteId, "Sidney Mota", "5585999990000", true, true, true),
        };

        var garantiaId = Guid.CreateVersion7();
        var evento = new GenericDomainEvent("warranty.expiring", TenantId, "Warranty", garantiaId,
            new Dictionary<string, object?>(StringComparer.Ordinal)
            {
                ["garantia.descricao"] = "pastilhas de freio",
                ["garantia.fim"] = new DateOnly(2026, 12, 20),
                ["veiculo.modelo"] = "Civic",
                [DomainEventKeys.Link] = $"/garantias/{garantiaId}",
            })
        { CustomerId = clienteId };

        await Criar(db, lookup).DispatchAsync(evento, default);
        await db.SaveChangesAsync();

        var mensagem = Assert.Single(await db.OutboxMessages.IgnoreQueryFilters()
            .Where(m => m.CustomerId == clienteId).ToListAsync());

        Assert.Equal(["Sidney", "pastilhas de freio", "Civic", "20/12/2026"],
            ParametrosDaMeta.Ler(mensagem.TemplateParamsJson));
    }
}
