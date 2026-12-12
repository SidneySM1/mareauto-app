using System.Text;
using System.Text.Json;
using MareAuto.Domain.Abstractions;
using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;
using MareAuto.Infrastructure.Data;
using MareAuto.Infrastructure.Services.Messaging;
using MareAuto.Infrastructure.Services.Meta;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

// A base dos testes já tem um MEMBRO chamado `Tenant` (o dublê de ICurrentTenant); o apelido deixa
// claro, em toda assinatura daqui, que se fala da ENTIDADE oficina.
using Oficina = MareAuto.Domain.Entities.Tenant;

namespace MareAuto.Tests.Mensagens;

/// <summary>
/// Webhook de entrada da WhatsApp Cloud API (Meta) — docs/meta-templates.md §6.4 e §7.3.
///
/// O que estes testes guardam, em ordem de importância:
/// <list type="number">
///   <item><b>assinatura errada não processa NADA</b> (o corpo é a chave de aprovar orçamento de
///     verdade: sem conferência, qualquer um que descobrisse a URL aprovaria serviço no nome de um
///     cliente alheio);</item>
///   <item><b><c>APROVO</c> por botão vale igual a APROVO digitado</b> — rótulo e payload são
///     campos separados na Cloud API, então o botão diz "Aprovar tudo" e entrega APROVO;</item>
///   <item><b><c>SIM</c> continua NÃO aprovando</b>, nem digitado nem por payload. Foi deixado de
///     fora de propósito: "sim" responde a qualquer pergunta da conversa.</item>
/// </list>
///
/// Os corpos são do formato real da Meta (envelope <c>entry[].changes[].value</c>, <c>wamid.…</c>,
/// timestamp em segundos do Unix como string) — nenhum campo inventado.
/// </summary>
public sealed class MetaWebhookTests : MensagensTestBase
{
    private const string Segredo = "segredo-de-teste-com-mais-de-32-caracteres";

    /// <summary>App secret do app da Meta (é o que assina o corpo).</summary>
    private const string AppSecret = "a1b2c3d4e5f60718293a4b5c6d7e8f90";

    private const string Numero = "5585999990000";

    // ───────────────────────── dublês ─────────────────────────

    private sealed class LookupFake : IMessagingLookup
    {
        public ClienteMensagens? Cliente { get; set; }
        public OsMensagens? Os { get; set; }
        public bool MarketingDesligado { get; private set; }

        public Task<ClienteMensagens?> ClienteAsync(Guid t, Guid c, CancellationToken ct) => Task.FromResult(Cliente);

        public Task<IReadOnlyList<ClienteMensagens>> ClientesPorTelefoneAsync(Guid t, string tel, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<ClienteMensagens>>(Cliente is null ? [] : [Cliente]);

        public Task<OsMensagens?> OsAbertaDoClienteAsync(Guid t, Guid c, CancellationToken ct) => Task.FromResult(Os);
        public Task<OsMensagens?> OsAsync(Guid t, Guid id, CancellationToken ct) => Task.FromResult(Os);

        public Task<bool> MarcarClienteRespondeuAsync(Guid t, Guid os, DateTime q, CancellationToken ct) =>
            Task.FromResult(true);

        public Task<bool> DesligarMarketingAsync(Guid t, Guid c, CancellationToken ct)
        {
            MarketingDesligado = true;
            return Task.FromResult(true);
        }
    }

    /// <summary>Porta de ORC-12: conta as chamadas — é como se prova que o botão aprovou (ou não).</summary>
    private sealed class AprovacaoFake : IAprovacaoPorResposta
    {
        public ResultadoDaAprovacaoPorResposta Resposta { get; set; } =
            new(MotivoDaAprovacaoPorResposta.Aprovado, 2, 730m);

        public PedidoDeAprovacaoPorResposta? Recebido { get; private set; }
        public int Chamadas { get; private set; }

        public Task<ResultadoDaAprovacaoPorResposta> TentarAprovarAsync(
            PedidoDeAprovacaoPorResposta pedido, CancellationToken ct = default)
        {
            Chamadas++;
            Recebido = pedido;
            return Task.FromResult(Resposta);
        }
    }

    /// <summary>
    /// Linha de integração <c>meta</c> com o que der: o app secret pode estar do lado secreto ou,
    /// por engano de configuração, no lado de config — a leitura aceita os dois.
    /// </summary>
    private sealed class IntegracoesFake : IIntegrationSettingsReader
    {
        private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

        public string SecretsJson { get; set; } = "{}";
        public string ConfigJson { get; set; } = "{}";
        public bool Habilitado { get; set; } = true;
        public bool SemLinha { get; set; }

        public Task<IntegrationSnapshot<TConfig, TSecrets>?> GetAsync<TConfig, TSecrets>(
            Guid tenantId, string provider, CancellationToken ct)
            where TConfig : class, new()
            where TSecrets : class, new()
        {
            if (SemLinha) return Task.FromResult<IntegrationSnapshot<TConfig, TSecrets>?>(null);

            var cfg = JsonSerializer.Deserialize<TConfig>(ConfigJson, Json) ?? new TConfig();
            var sec = JsonSerializer.Deserialize<TSecrets>(SecretsJson, Json) ?? new TSecrets();
            return Task.FromResult<IntegrationSnapshot<TConfig, TSecrets>?>(
                new IntegrationSnapshot<TConfig, TSecrets>(Habilitado, cfg, sec, IntegrationStatus.Unknown, null, null));
        }

        public bool IsConfigured(Guid tenantId, string provider) => Habilitado;
        public void Invalidate(Guid tenantId, string provider) { }
    }

    // ───────────────────────── montagem ─────────────────────────

    private (InboundWebhookService Servico, Oficina Tenant) Montar(AppDbContext db, LookupFake lookup,
        IAprovacaoPorResposta? aprovacao = null)
    {
        var chaves = new WebhookTenantKey(Segredo);
        var servico = new InboundWebhookService(db, lookup, chaves,
            NullLogger<InboundWebhookService>.Instance, aprovacao);
        var oficina = db.Tenants.IgnoreQueryFilters().First(t => t.Id == TenantId);
        return (servico, oficina);
    }

    private static LookupFake ComOsAguardando(Guid clienteId, Guid osId) => new()
    {
        Cliente = new ClienteMensagens(clienteId, "Sidney Mota", Numero, true, true, true),
        Os = new OsMensagens(osId, 1240, clienteId, "QuoteSent", null, null, null),
    };

    private static Task<RecepcaoDaMeta.Resultado> ReceberAsync(InboundWebhookService servico, Oficina oficina,
        string corpo, string? assinatura = null, string? appSecret = AppSecret)
    {
        var bytes = Encoding.UTF8.GetBytes(corpo);
        return RecepcaoDaMeta.ReceberAsync(servico, oficina,
            assinatura ?? WebhookDaMeta.Assinar(bytes, AppSecret), bytes, appSecret, null, default);
    }

    // ───────────────────────── corpos reais da Meta ─────────────────────────

    /// <summary>Toque numa resposta rápida de TEMPLATE: chega em <c>messages[].button</c>.</summary>
    private static string CorpoDeBotaoDeTemplate(string payload, string rotulo) => $$"""
    {
      "object": "whatsapp_business_account",
      "entry": [
        {
          "id": "102290129340398",
          "changes": [
            {
              "value": {
                "messaging_product": "whatsapp",
                "metadata": { "display_phone_number": "558533334444", "phone_number_id": "106540352242922" },
                "contacts": [ { "profile": { "name": "Sidney Mota" }, "wa_id": "{{Numero}}" } ],
                "messages": [
                  {
                    "context": { "from": "558533334444", "id": "wamid.HBgMNTU4NTMzMzM0NDQ0FQIAERgSNEVCMEE3RkYxQkE4NjJCMEFBAA==" },
                    "from": "{{Numero}}",
                    "id": "wamid.HBgNNTU4NTk5OTk5MDAwMBUCABIYFjNFQjBDNDQxNkQ2RTA3NTE4NjJDAA==",
                    "timestamp": "1765000000",
                    "type": "button",
                    "button": { "payload": "{{payload}}", "text": "{{rotulo}}" }
                  }
                ]
              },
              "field": "messages"
            }
          ]
        }
      ]
    }
    """;

    /// <summary>Toque num botão de mensagem INTERATIVA: chega em <c>interactive.button_reply</c>.</summary>
    private static string CorpoDeBotaoInterativo(string id, string titulo) => $$"""
    {
      "object": "whatsapp_business_account",
      "entry": [
        {
          "id": "102290129340398",
          "changes": [
            {
              "value": {
                "messaging_product": "whatsapp",
                "metadata": { "display_phone_number": "558533334444", "phone_number_id": "106540352242922" },
                "contacts": [ { "profile": { "name": "Sidney Mota" }, "wa_id": "{{Numero}}" } ],
                "messages": [
                  {
                    "from": "{{Numero}}",
                    "id": "wamid.HBgNNTU4NTk5OTk5MDAwMBUCABIYFjNFQjBGN0UyMkIyRkM3QzRDNkE5AA==",
                    "timestamp": "1765000100",
                    "type": "interactive",
                    "interactive": {
                      "type": "button_reply",
                      "button_reply": { "id": "{{id}}", "title": "{{titulo}}" }
                    }
                  }
                ]
              },
              "field": "messages"
            }
          ]
        }
      ]
    }
    """;

    /// <summary>Texto digitado pelo cliente.</summary>
    private static string CorpoDeTexto(string texto) => $$"""
    {
      "object": "whatsapp_business_account",
      "entry": [
        {
          "id": "102290129340398",
          "changes": [
            {
              "value": {
                "messaging_product": "whatsapp",
                "metadata": { "display_phone_number": "558533334444", "phone_number_id": "106540352242922" },
                "contacts": [ { "profile": { "name": "Sidney Mota" }, "wa_id": "{{Numero}}" } ],
                "messages": [
                  {
                    "from": "{{Numero}}",
                    "id": "wamid.HBgNNTU4NTk5OTk5MDAwMBUCABIYFjNFQjBBMUMyQTEwQTUzRTk3MkYzAA==",
                    "timestamp": "1765000200",
                    "type": "text",
                    "text": { "body": "{{texto}}" }
                  }
                ]
              },
              "field": "messages"
            }
          ]
        }
      ]
    }
    """;

    /// <summary>POST que só traz <c>statuses</c> — acontece a cada mensagem que a oficina manda.</summary>
    private const string CorpoSoDeStatus = """
    {
      "object": "whatsapp_business_account",
      "entry": [
        {
          "id": "102290129340398",
          "changes": [
            {
              "value": {
                "messaging_product": "whatsapp",
                "metadata": { "display_phone_number": "558533334444", "phone_number_id": "106540352242922" },
                "statuses": [
                  {
                    "id": "wamid.HBgNNTU4NTk5OTk5MDAwMBUCABEYEjczQTRGNTFEOEI0MkIxQzZCNQA=",
                    "status": "delivered",
                    "timestamp": "1765000300",
                    "recipient_id": "5585999990000",
                    "conversation": { "id": "e4f1c6b0f0a84f2ab0a0f3a7b1c2d3e4", "origin": { "type": "utility" } },
                    "pricing": { "billable": true, "pricing_model": "CBP", "category": "utility" }
                  },
                  {
                    "id": "wamid.HBgNNTU4NTk5OTk5MDAwMBUCABEYEjgwQjFFNUQ0QzNBMkYxRDZFNwA=",
                    "status": "failed",
                    "timestamp": "1765000301",
                    "recipient_id": "5585999990000",
                    "errors": [
                      {
                        "code": 131049,
                        "title": "This message was not delivered to maintain healthy ecosystem engagement.",
                        "error_data": { "details": "Message failed to send because of a limit on marketing messages." }
                      }
                    ]
                  }
                ]
              },
              "field": "messages"
            }
          ]
        }
      ]
    }
    """;

    // ───────────────────────── leitura do formato ─────────────────────────

    [Fact]
    public void Ler_acha_numero_e_payload_do_botao_de_template()
    {
        var leitura = WebhookDaMeta.Ler(CorpoDeBotaoDeTemplate("APROVO", "Aprovar tudo"));

        var m = Assert.Single(leitura.Mensagens);
        Assert.Equal(Numero, m.Numero);
        // O conteúdo é o PAYLOAD, não o rótulo: é o payload que o backend reconhece como palavra.
        Assert.Equal("APROVO", m.Conteudo);
        Assert.Equal("button", m.Tipo);
        Assert.StartsWith("wamid.", m.MessageId);
        // Carimbo da Meta: segundos do Unix, em string.
        Assert.Equal(DateTimeOffset.FromUnixTimeSeconds(1765000000).UtcDateTime, m.Quando);
        Assert.Equal("106540352242922", leitura.PhoneNumberId);
        Assert.Empty(leitura.Status);
    }

    [Fact]
    public void Ler_acha_o_id_do_botao_interativo_e_o_texto_digitado()
    {
        Assert.Equal("CONFIRMAR",
            Assert.Single(WebhookDaMeta.Ler(CorpoDeBotaoInterativo("CONFIRMAR", "Confirmar")).Mensagens).Conteudo);

        Assert.Equal("pode fazer",
            Assert.Single(WebhookDaMeta.Ler(CorpoDeTexto("pode fazer")).Mensagens).Conteudo);
    }

    [Fact]
    public void Ler_corpo_que_nao_e_do_formato_da_meta_devolve_vazio()
    {
        Assert.Empty(WebhookDaMeta.Ler("isto não é json").Mensagens);
        Assert.Empty(WebhookDaMeta.Ler("""{"from":"5585999990000","text":"oi"}""").Mensagens);
        Assert.Empty(WebhookDaMeta.Ler(null).Mensagens);
    }

    // ───────────────────────── o botão vale como palavra ─────────────────────────

    [Fact]
    public async Task Payload_APROVO_de_botao_aprova_igual_ao_APROVO_digitado()
    {
        // O achado que este teste fixa: na Cloud API o rótulo e o payload são campos separados, então
        // o botão diz "Aprovar tudo" (que soa bem para o cliente) e entrega APROVO ao backend — sem
        // relaxar PalavrasDeAprovacao.
        await using var db = NovoDb();
        var clienteId = Guid.CreateVersion7();
        var osId = Guid.CreateVersion7();
        var aprovacao = new AprovacaoFake();
        var (servico, oficina) = Montar(db, ComOsAguardando(clienteId, osId), aprovacao);

        var r = await ReceberAsync(servico, oficina, CorpoDeBotaoDeTemplate("APROVO", "Aprovar tudo"));
        await db.SaveChangesAsync();

        Assert.True(r.AssinaturaOk);
        Assert.Equal(1, r.Mensagens);
        Assert.Equal(1, aprovacao.Chamadas);
        Assert.Equal(osId, aprovacao.Recebido!.Value.OsId);
        Assert.Equal("APROVO", aprovacao.Recebido!.Value.TextoDaResposta);
        Assert.Equal(Numero, aprovacao.Recebido!.Value.Telefone);
        Assert.Equal(InboundMessage.InterpretacaoAprovacao,
            Assert.Single(r.Processadas).Interpretacao);
    }

    [Fact]
    public async Task O_texto_digitado_continua_valendo_na_meta()
    {
        // O botão SOMA, não substitui: quem responde "aprovo" na mão tem de seguir aprovando.
        await using var db = NovoDb();
        var clienteId = Guid.CreateVersion7();
        var aprovacao = new AprovacaoFake();
        var (servico, oficina) = Montar(db, ComOsAguardando(clienteId, Guid.CreateVersion7()), aprovacao);

        var r = await ReceberAsync(servico, oficina, CorpoDeTexto("aprovo"));
        await db.SaveChangesAsync();

        Assert.Equal(1, aprovacao.Chamadas);
        Assert.Equal(InboundMessage.InterpretacaoAprovacao, Assert.Single(r.Processadas).Interpretacao);
    }

    [Fact]
    public async Task SIM_nao_aprova_nem_digitado_nem_por_payload()
    {
        // SIM ficou de fora de PalavrasDeAprovacao de propósito: responde a qualquer pergunta da
        // conversa ("é esse o carro?", "posso ligar agora?"), e aprovar serviço por engano custa
        // dinheiro de alguém. O botão não é brecha para isso.
        await using var db = NovoDb();
        var clienteId = Guid.CreateVersion7();
        var aprovacao = new AprovacaoFake();
        var (servico, oficina) = Montar(db, ComOsAguardando(clienteId, Guid.CreateVersion7()), aprovacao);

        await ReceberAsync(servico, oficina, CorpoDeTexto("SIM"));
        await ReceberAsync(servico, oficina, CorpoDeBotaoDeTemplate("SIM", "Sim"));
        await ReceberAsync(servico, oficina, CorpoDeBotaoInterativo("SIM", "Sim"));
        await db.SaveChangesAsync();

        Assert.Equal(0, aprovacao.Chamadas);
        // E, mesmo sem aprovar, as três mensagens ficaram registradas.
        Assert.Equal(3, await db.InboundMessages.IgnoreQueryFilters().CountAsync());
    }

    [Fact]
    public async Task Payload_PARAR_do_botao_de_marketing_desliga_o_marketing()
    {
        // Os 6 templates MARKETING trocaram o link de opt-out por uma resposta rápida com
        // payload PARAR — que já está em PalavrasDeOptOut e não precisou de regra nova.
        await using var db = NovoDb();
        var lookup = new LookupFake
        {
            Cliente = new ClienteMensagens(Guid.CreateVersion7(), "Ana", Numero, true, true, true),
        };
        var (servico, oficina) = Montar(db, lookup);

        var r = await ReceberAsync(servico, oficina, CorpoDeBotaoDeTemplate("PARAR", "Parar promoções"));
        await db.SaveChangesAsync();

        Assert.True(lookup.MarketingDesligado);
        Assert.Equal(InboundMessage.InterpretacaoOptOut, Assert.Single(r.Processadas).Interpretacao);
    }

    [Fact]
    public async Task Payload_novo_sem_tratamento_cai_no_caminho_generico()
    {
        // AGENDAR e REMARCAR ainda não têm regra: degradam para "cliente respondeu", que é o que
        // uma resposta em texto já faz hoje — não bloqueiam a migração.
        await using var db = NovoDb();
        var clienteId = Guid.CreateVersion7();
        var osId = Guid.CreateVersion7();
        var (servico, oficina) = Montar(db, ComOsAguardando(clienteId, osId));

        var r = await ReceberAsync(servico, oficina, CorpoDeBotaoDeTemplate("AGENDAR", "Quero agendar"));
        await db.SaveChangesAsync();

        Assert.Equal(InboundMessage.InterpretacaoNenhuma, Assert.Single(r.Processadas).Interpretacao);
        Assert.Contains(db.PendingEvents, e => e.EventKey == "inbound.customer_replied");
        var entrada = Assert.Single(await db.InboundMessages.IgnoreQueryFilters().ToListAsync());
        Assert.Equal("AGENDAR", entrada.Text);
        Assert.Equal(osId, entrada.MatchedServiceOrderId);
    }

    // ───────────────────────── assinatura ─────────────────────────

    [Fact]
    public async Task Assinatura_errada_recusa_e_NADA_e_processado()
    {
        // O teste que mais importa. Sem conferência, quem descobrisse a URL aprovaria orçamento de
        // cliente alheio — o APROVO aprova de verdade e grava evidência.
        await using var db = NovoDb();
        var clienteId = Guid.CreateVersion7();
        var aprovacao = new AprovacaoFake();
        var (servico, oficina) = Montar(db, ComOsAguardando(clienteId, Guid.CreateVersion7()), aprovacao);
        var corpo = CorpoDeBotaoDeTemplate("APROVO", "Aprovar tudo");

        // Assinado com OUTRO segredo (atacante que conhece o formato, não o app secret).
        var comOutroSegredo = await ReceberAsync(servico, oficina, corpo,
            WebhookDaMeta.Assinar(corpo, "outro-app-secret-qualquer"));
        // Sem header nenhum.
        var semHeader = await ReceberAsync(servico, oficina, corpo, assinatura: string.Empty);
        // Header que não é hex, e header de tamanho certo mas conteúdo errado.
        var lixo = await ReceberAsync(servico, oficina, corpo, "sha256=nao-e-hexadecimal");
        var zerado = await ReceberAsync(servico, oficina, corpo, "sha256=" + new string('0', 64));
        // E o caso perigoso: integração sem app secret salvo. "Não configurado" NÃO é "não confere".
        var semSegredo = await ReceberAsync(servico, oficina, corpo, appSecret: null);

        await db.SaveChangesAsync();

        RecepcaoDaMeta.Resultado[] recusados = [comOutroSegredo, semHeader, lixo, zerado, semSegredo];
        foreach (var r in recusados)
        {
            Assert.False(r.AssinaturaOk);
            Assert.Equal(0, r.Mensagens);
            Assert.Empty(r.Processadas);
        }
        Assert.Equal(0, aprovacao.Chamadas);
        Assert.Empty(await db.InboundMessages.IgnoreQueryFilters().ToListAsync());
        Assert.Empty(db.PendingEvents);
    }

    [Fact]
    public async Task Assinatura_certa_e_aceita_e_grava_a_mensagem_bruta()
    {
        await using var db = NovoDb();
        var (servico, oficina) = Montar(db, new LookupFake());
        var corpo = CorpoDeTexto("oi");

        var r = await ReceberAsync(servico, oficina, corpo, WebhookDaMeta.Assinar(corpo, AppSecret));
        await db.SaveChangesAsync();

        Assert.True(r.AssinaturaOk);
        var entrada = Assert.Single(await db.InboundMessages.IgnoreQueryFilters().ToListAsync());
        Assert.Equal(Numero, entrada.FromNumber);
        Assert.Equal("oi", entrada.Text);
        // O bruto guardado é o corpo da Meta, inteiro — fonte de verdade para reprocessar.
        Assert.Contains("wamid.", entrada.RawJson);
    }

    [Fact]
    public void A_assinatura_e_sobre_os_bytes_que_chegaram()
    {
        // Um byte diferente (um espaço a mais, uma reserialização) invalida a conferência. É por isso
        // que o endpoint lê byte[] e não desserializa antes de conferir.
        var corpo = CorpoDeTexto("oi");
        var assinatura = WebhookDaMeta.Assinar(corpo, AppSecret);

        Assert.True(WebhookDaMeta.AssinaturaConfere(assinatura, corpo, AppSecret));
        Assert.False(WebhookDaMeta.AssinaturaConfere(assinatura, corpo + " ", AppSecret));
        // E o prefixo sha256= é aceito com ou sem, em qualquer caixa.
        Assert.True(WebhookDaMeta.AssinaturaConfere(assinatura.Replace("sha256=", "SHA256="), corpo, AppSecret));
        Assert.True(WebhookDaMeta.AssinaturaConfere(assinatura["sha256=".Length..], corpo, AppSecret));
    }

    // ───────────────────────── verificação da URL (GET) ─────────────────────────

    [Fact]
    public void O_GET_de_verificacao_devolve_o_challenge()
    {
        const string token = "verify-token-da-oficina";

        Assert.Equal("1158201444",
            WebhookDaMeta.DesafioDaVerificacao("subscribe", token, "1158201444", token));

        // Token errado não recebe o desafio: entregá-lo deixaria qualquer um assinar o webhook
        // desta oficina no app dele.
        Assert.Null(WebhookDaMeta.DesafioDaVerificacao("subscribe", "chute", "1158201444", token));
        // Sem verify token salvo, nada passa.
        Assert.Null(WebhookDaMeta.DesafioDaVerificacao("subscribe", token, "1158201444", null));
        // Modo diferente de subscribe, ou sem challenge, também não.
        Assert.Null(WebhookDaMeta.DesafioDaVerificacao("unsubscribe", token, "1158201444", token));
        Assert.Null(WebhookDaMeta.DesafioDaVerificacao("subscribe", token, "", token));
    }

    // ───────────────────────── statuses ─────────────────────────

    [Fact]
    public async Task Corpo_com_so_statuses_nao_quebra_e_nao_processa_mensagem()
    {
        // Entrega/leitura/falha chegam a cada mensagem que a oficina manda: é o corpo mais comum de
        // todos, e não pode virar InboundMessage nem erro.
        await using var db = NovoDb();
        var aprovacao = new AprovacaoFake();
        var (servico, oficina) = Montar(db, ComOsAguardando(Guid.CreateVersion7(), Guid.CreateVersion7()), aprovacao);

        var r = await ReceberAsync(servico, oficina, CorpoSoDeStatus);
        await db.SaveChangesAsync();

        Assert.True(r.AssinaturaOk);
        Assert.Equal(0, r.Mensagens);
        Assert.Equal(2, r.Status);
        Assert.Equal(0, aprovacao.Chamadas);
        Assert.Empty(await db.InboundMessages.IgnoreQueryFilters().ToListAsync());
    }

    [Fact]
    public void Ler_status_traz_o_id_do_provedor_e_o_motivo_da_falha()
    {
        // É o que ligaria a baixa de entrega ao OutboxMessage.ProviderMessageId quando o dono da
        // fila entrar. Hoje a leitura existe e o valor fica no log.
        var leitura = WebhookDaMeta.Ler(CorpoSoDeStatus);

        Assert.Equal(2, leitura.Status.Count);
        Assert.Equal("delivered", leitura.Status[0].Situacao);
        Assert.StartsWith("wamid.", leitura.Status[0].ProviderMessageId);
        Assert.Equal(Numero, leitura.Status[0].Destino);
        Assert.Null(leitura.Status[0].Erro);

        Assert.Equal("failed", leitura.Status[1].Situacao);
        Assert.Contains("healthy ecosystem", leitura.Status[1].Erro);
    }

    // ───────────────────────── credenciais da integração ─────────────────────────

    [Fact]
    public async Task As_credenciais_saem_da_linha_de_integracao_meta()
    {
        // Os nomes do contrato da tela de Integrações: `appSecret` (MetaSecrets) e
        // `webhookVerifyToken` (META_SEGREDOS no front).
        var integracoes = new IntegracoesFake
        {
            SecretsJson = """{"token":"EAAG…","appSecret":"a1b2c3","webhookVerifyToken":"tok-123"}""",
        };

        var (cred, habilitado) = await WebhookDaMeta.CredenciaisAsync(integracoes, TenantId, default);

        Assert.Equal("a1b2c3", cred.AppSecret);
        Assert.Equal("tok-123", cred.TokenDeVerificacao);
        Assert.True(cred.TemAppSecret);
        Assert.True(habilitado);
    }

    [Fact]
    public async Task O_token_de_verificacao_tambem_e_lido_pelo_nome_curto()
    {
        // Um nome por cada lado da configuração, e o GET de verificação funciona com qualquer um:
        // o que não pode é a verificação falhar por causa de onde alguém gravou o valor.
        var curto = await WebhookDaMeta.CredenciaisAsync(
            new IntegracoesFake { SecretsJson = """{"verifyToken":"tok-curto"}""" }, TenantId, default);
        var naConfig = await WebhookDaMeta.CredenciaisAsync(
            new IntegracoesFake { ConfigJson = """{"webhookVerifyToken":"tok-config"}""" }, TenantId, default);

        Assert.Equal("tok-curto", curto.Credenciais.TokenDeVerificacao);
        Assert.Equal("tok-config", naConfig.Credenciais.TokenDeVerificacao);
    }

    [Fact]
    public async Task Sem_linha_de_integracao_nao_ha_app_secret_e_nada_passa()
    {
        var (cred, habilitado) = await WebhookDaMeta.CredenciaisAsync(
            new IntegracoesFake { SemLinha = true }, TenantId, default);

        Assert.False(cred.TemAppSecret);
        Assert.False(habilitado);
        Assert.False(WebhookDaMeta.AssinaturaConfere("sha256=" + new string('a', 64), "{}", cred.AppSecret));
    }
}
