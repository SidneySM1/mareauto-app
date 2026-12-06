using System.Text.Json;
using MareAuto.Domain.Entities;
using MareAuto.Infrastructure.Services.Messaging;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace MareAuto.Tests.Mensagens;

/// <summary>
/// Webhook de entrada (MSG-11; NOTIFICACOES §8): SAIR vira opt-out, resposta casa a OS e
/// <c>tenantKey</c> inválido não tem efeito (e o endpoint responde 200 de qualquer forma).
/// </summary>
public sealed class InboundWebhookTests : MensagensTestBase
{
    private const string Segredo = "segredo-de-teste-com-mais-de-32-caracteres";

    private sealed class LookupFake : IMessagingLookup
    {
        public ClienteMensagens? Cliente { get; set; }
        public OsMensagens? Os { get; set; }
        public bool MarketingDesligado { get; private set; }
        public Guid? OsMarcada { get; private set; }

        public Task<ClienteMensagens?> ClienteAsync(Guid t, Guid c, CancellationToken ct) => Task.FromResult(Cliente);
        public Task<IReadOnlyList<ClienteMensagens>> ClientesPorTelefoneAsync(Guid t, string tel, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<ClienteMensagens>>(Cliente is null ? [] : [Cliente]);
        public Task<OsMensagens?> OsAbertaDoClienteAsync(Guid t, Guid c, CancellationToken ct) => Task.FromResult(Os);
        public Task<OsMensagens?> OsAsync(Guid t, Guid id, CancellationToken ct) => Task.FromResult(Os);

        public Task<bool> MarcarClienteRespondeuAsync(Guid t, Guid os, DateTime q, CancellationToken ct)
        {
            OsMarcada = os;
            return Task.FromResult(true);
        }

        public Task<bool> DesligarMarketingAsync(Guid t, Guid c, CancellationToken ct)
        {
            MarketingDesligado = true;
            return Task.FromResult(true);
        }
    }

    private static string Corpo(string de, string texto) =>
        JsonSerializer.Serialize(new { from = de, text = texto });

    private (InboundWebhookService Servico, LookupFake Lookup, string TenantKey) Montar(
        MareAuto.Infrastructure.Data.AppDbContext db, LookupFake lookup)
    {
        var chaves = new WebhookTenantKey(Segredo);
        var servico = new InboundWebhookService(db, lookup, chaves, NullLogger<InboundWebhookService>.Instance);
        return (servico, lookup, chaves.Gerar("mare", TenantId, 1));
    }

    [Fact]
    public void Varredura_tolerante_acha_numero_e_texto_em_formatos_diferentes()
    {
        var (n1, t1) = InboundWebhookService.Varrer("""{"from":"5585999990000","text":"oi"}""");
        Assert.Equal("5585999990000", n1);
        Assert.Equal("oi", t1);

        var (n2, t2) = InboundWebhookService.Varrer("""{"key":{"remoteJid":"5585999990000@s.whatsapp.net"},"message":{"conversation":"beleza"}}""");
        Assert.Equal("5585999990000", n2);
        Assert.Equal("beleza", t2);

        var (n3, t3) = InboundWebhookService.Varrer("isto não é json");
        Assert.Null(n3);
        Assert.Null(t3);
    }

    [Fact]
    public void Mensagem_de_grupo_nao_e_tratada_como_cliente()
    {
        var (numero, _) = InboundWebhookService.Varrer("""{"from":"120363000000000000@g.us","text":"oi"}""");

        Assert.Null(numero);
    }

    [Fact]
    public async Task Tenant_key_invalido_nao_tem_efeito()
    {
        await using var db = NovoDb();
        var lookup = new LookupFake();
        var (servico, _, _) = Montar(db, lookup);

        var resultado = await servico.ProcessarAsync("mare-chaveerrada", Corpo("5585999990000", "oi"), default);

        Assert.False(resultado.Aceito);
        Assert.Empty(await db.InboundMessages.IgnoreQueryFilters().ToListAsync());
    }

    [Fact]
    public async Task Grava_a_mensagem_bruta_mesmo_sem_cliente_conhecido()
    {
        await using var db = NovoDb();
        var lookup = new LookupFake();
        var (servico, _, tenantKey) = Montar(db, lookup);

        var resultado = await servico.ProcessarAsync(tenantKey, Corpo("5585999990000", "oi"), default);
        await db.SaveChangesAsync();

        Assert.True(resultado.Aceito);
        var entrada = Assert.Single(await db.InboundMessages.IgnoreQueryFilters().ToListAsync());
        Assert.Equal("5585999990000", entrada.FromNumber);
        Assert.Equal("oi", entrada.Text);
        Assert.Null(entrada.CustomerId);
    }

    [Fact]
    public async Task Palavra_sair_desliga_o_marketing_e_publica_o_evento()
    {
        await using var db = NovoDb();
        var clienteId = Guid.CreateVersion7();
        var lookup = new LookupFake
        {
            Cliente = new ClienteMensagens(clienteId, "Sidney Mota", "5585999990000", true, true, true),
        };
        var (servico, _, tenantKey) = Montar(db, lookup);

        var resultado = await servico.ProcessarAsync(tenantKey, Corpo("5585999990000", "SAIR"), default);
        await db.SaveChangesAsync();

        Assert.Equal(InboundMessage.InterpretacaoOptOut, resultado.Interpretacao);
        Assert.True(lookup.MarketingDesligado);
        Assert.Contains(db.PendingEvents, e => e.EventKey == "customer.opted_out");
    }

    [Fact]
    public async Task Palavra_parar_tambem_vale_mas_frase_com_sair_nao()
    {
        await using var db = NovoDb();
        var clienteId = Guid.CreateVersion7();
        var lookup = new LookupFake { Cliente = new ClienteMensagens(clienteId, "Ana", "5585999990000", true, true, true) };
        var (servico, _, tenantKey) = Montar(db, lookup);

        var parar = await servico.ProcessarAsync(tenantKey, Corpo("5585999990000", " parar "), default);
        Assert.Equal(InboundMessage.InterpretacaoOptOut, parar.Interpretacao);

        var frase = await servico.ProcessarAsync(tenantKey, Corpo("5585999990000", "quero sair do orçamento"), default);
        Assert.NotEqual(InboundMessage.InterpretacaoOptOut, frase.Interpretacao);
    }

    [Fact]
    public async Task Resposta_casa_a_os_aberta_e_marca_cliente_respondeu()
    {
        await using var db = NovoDb();
        var clienteId = Guid.CreateVersion7();
        var osId = Guid.CreateVersion7();
        var lookup = new LookupFake
        {
            Cliente = new ClienteMensagens(clienteId, "Sidney Mota", "5585999990000", true, true, false),
            Os = new OsMensagens(osId, 1234, clienteId, "QuoteSent", null, "Receptionist", null),
        };
        var (servico, _, tenantKey) = Montar(db, lookup);

        await servico.ProcessarAsync(tenantKey, Corpo("5585999990000", "pode fazer"), default);
        await db.SaveChangesAsync();

        var entrada = Assert.Single(await db.InboundMessages.IgnoreQueryFilters().ToListAsync());
        Assert.Equal(osId, entrada.MatchedServiceOrderId);
        Assert.Equal(osId, lookup.OsMarcada);
        Assert.Contains(db.PendingEvents, e => e.EventKey == "inbound.customer_replied");
    }

    [Fact]
    public async Task Confirmar_e_interpretado_como_confirmacao()
    {
        await using var db = NovoDb();
        var clienteId = Guid.CreateVersion7();
        var lookup = new LookupFake { Cliente = new ClienteMensagens(clienteId, "Ana", "5585999990000", true, true, false) };
        var (servico, _, tenantKey) = Montar(db, lookup);

        var resultado = await servico.ProcessarAsync(tenantKey, Corpo("5585999990000", "Confirmar"), default);

        Assert.Equal(InboundMessage.InterpretacaoConfirmar, resultado.Interpretacao);
    }

    [Fact]
    public void A_chave_do_webhook_muda_ao_rotacionar_a_versao()
    {
        var chaves = new WebhookTenantKey(Segredo);

        var v1 = chaves.Gerar("mare", TenantId, 1);
        var v2 = chaves.Gerar("mare", TenantId, 2);

        Assert.NotEqual(v1, v2);
        Assert.StartsWith("mare-", v1);
        Assert.True(chaves.Conferir(v1, "mare", TenantId, 1));
        Assert.False(chaves.Conferir(v1, "mare", TenantId, 2));
        Assert.Equal("mare", WebhookTenantKey.SlugDe(v1));
    }
}
