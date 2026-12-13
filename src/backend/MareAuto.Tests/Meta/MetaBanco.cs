using System.Net;
using System.Text;
using System.Text.Json;
using MareAuto.Domain.Abstractions;
using MareAuto.Infrastructure.Services.Meta;
using MareAuto.Tests.Veiculos;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;

namespace MareAuto.Tests.Meta;

/// <summary>
/// Dublês dos testes da WhatsApp Cloud API. A rede é um <see cref="HandlerFalso"/> (o mesmo dos
/// testes de veículos e de pagamentos), então o teste mede o PEDIDO que sairia para a Meta —
/// corpo JSON, rota, header — sem nunca tocar em <c>graph.facebook.com</c>.
///
/// <para><b>Nenhum teste deste diretório chama a API real da Meta.</b></para>
/// </summary>
internal static class MetaBanco
{
    public const string PhoneNumberId = "109876543210987";
    public const string Token = "EAAG-token-de-sistema";
    public const string Destino = "5585994308471";
    public const string Wamid = "wamid.HBgNNTU4NTk5NDMwODQ3MRUCABIYEjhDN0Y=";

    /// <summary>Resposta de sucesso da Cloud API, como ela devolve.</summary>
    public static readonly string EnvelopeDeSucesso = $$"""
        {"messaging_product":"whatsapp",
         "contacts":[{"input":"{{Destino}}","wa_id":"{{Destino}}"}],
         "messages":[{"id":"{{Wamid}}","message_status":"accepted"}]}
        """;

    /// <summary>Resposta de <c>GET /{phone-number-id}</c>.</summary>
    public static string EnvelopeDoNumero(string qualidade = "GREEN") => $$"""
        {"id":"{{PhoneNumberId}}","display_phone_number":"+55 85 99430-8471",
         "verified_name":"Maré Auto","quality_rating":"{{qualidade}}"}
        """;

    /// <summary>Corpo de erro da Graph API: é daqui que saem <c>code</c> e <c>error_subcode</c>.</summary>
    public static string EnvelopeDeErro(int codigo, int? subcodigo = null, string mensagem = "erro da meta") =>
        "{\"error\":{\"message\":\"" + mensagem + "\",\"type\":\"OAuthException\",\"code\":" + codigo
        + (subcodigo is null ? string.Empty : ",\"error_subcode\":" + subcodigo)
        + ",\"fbtrace_id\":\"Axk\"}}";

    /// <summary>App secret do app da META (plataforma): é ele que assina o corpo do webhook.</summary>
    public const string AppSecret = "a1b2c3d4e5f60718293a4b5c6d7e8f90";

    /// <summary>
    /// A <see cref="ConfiguracaoDaMeta"/> como ela nasce em produção: de um
    /// <see cref="IConfiguration"/>. Aqui o <see cref="IConfiguration"/> é em MEMÓRIA, com as mesmas
    /// chaves do ambiente (<c>Meta:PhoneNumberId</c>, <c>Meta:Token</c>…), então o teste exercita a
    /// leitura de verdade — inclusive "chave ausente".
    ///
    /// <para>
    /// Não existe mais dublê de <see cref="IIntegrationSettingsReader"/> nestes testes, e isso é a
    /// mudança: o número oficial é da PLATAFORMA, não da oficina, e nada aqui depende de tenant.
    /// </para>
    /// </summary>
    public static ConfiguracaoDaMeta Config(
        string? phoneNumberId = PhoneNumberId,
        string? token = Token,
        string? apiVersion = null,
        string? appSecret = AppSecret,
        string? verifyToken = null,
        string? wabaId = "222333444555666") =>
        new(Ambiente(new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase)
        {
            [ConfiguracaoDaMeta.ChavePhoneNumberId] = phoneNumberId,
            [ConfiguracaoDaMeta.ChaveToken] = token,
            [ConfiguracaoDaMeta.ChaveApiVersion] = apiVersion,
            [ConfiguracaoDaMeta.ChaveAppSecret] = appSecret,
            [ConfiguracaoDaMeta.ChaveWebhookVerifyToken] = verifyToken,
            [ConfiguracaoDaMeta.ChaveWabaId] = wabaId,
        }));

    /// <summary>Um <see cref="IConfiguration"/> em memória com só o que o teste disse.</summary>
    public static IConfiguration Ambiente(IDictionary<string, string?> chaves) =>
        new ConfigurationBuilder().AddInMemoryCollection(chaves).Build();

    /// <summary>Ambiente SEM nenhuma chave da Meta — o servidor que não configurou nada.</summary>
    public static ConfiguracaoDaMeta SemConfiguracao() =>
        new(Ambiente(new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase)));

    /// <summary>Cliente de verdade com a rede trocada pelo dublê.</summary>
    public static (MetaCloudClient Cliente, HandlerFalso Rede) MontarCliente(
        Func<HttpRequestMessage, HttpResponseMessage>? responder = null,
        ConfiguracaoDaMeta? config = null)
    {
        var handler = new HandlerFalso(responder ?? (_ => Resposta(HttpStatusCode.OK, EnvelopeDeSucesso)));
        return (new MetaCloudClient(new FabricaFalsa(handler), config ?? Config(),
            NullLogger<MetaCloudClient>.Instance), handler);
    }

    /// <summary>Sender de verdade sobre cliente de verdade, com a rede trocada pelo dublê.</summary>
    public static (MetaWhatsAppSender Sender, HandlerFalso Rede) Montar(
        Func<HttpRequestMessage, HttpResponseMessage>? responder = null,
        ConfiguracaoDaMeta? config = null)
    {
        var (cliente, handler) = MontarCliente(responder, config);

        var sender = new MetaWhatsAppSender(
            cliente, new MemoryCache(new MemoryCacheOptions()), NullLogger<MetaWhatsAppSender>.Instance);

        return (sender, handler);
    }

    public static HttpResponseMessage Resposta(HttpStatusCode status, string corpo) =>
        new(status) { Content = new StringContent(corpo, Encoding.UTF8, "application/json") };

    /// <summary>O corpo que o sender mandou, já como árvore JSON.</summary>
    public static JsonElement CorpoEnviado(HandlerFalso rede)
    {
        Assert.NotEmpty(rede.Corpos);
        return JsonDocument.Parse(rede.Corpos[^1]).RootElement.Clone();
    }

    /// <summary>Os <c>components</c> do template enviado.</summary>
    public static List<JsonElement> Componentes(JsonElement corpo) =>
        corpo.GetProperty("template").GetProperty("components").EnumerateArray().ToList();

    /// <summary>O componente de um tipo (<c>header</c>, <c>body</c>) ou de um <c>sub_type</c> de botão.</summary>
    public static JsonElement Componente(JsonElement corpo, string tipo, string? subTipo = null) =>
        Componentes(corpo).Single(c =>
            c.GetProperty("type").GetString() == tipo &&
            (subTipo is null || (c.TryGetProperty("sub_type", out var s) && s.GetString() == subTipo)));

    /// <summary>Os textos dos parâmetros de um componente, na ordem em que saíram.</summary>
    public static string[] Textos(JsonElement componente) =>
        componente.GetProperty("parameters").EnumerateArray()
            .Select(p => p.GetProperty("text").GetString() ?? string.Empty)
            .ToArray();

    /// <summary>Pedido de template pronto, para o teste mudar só o que lhe interessa.</summary>
    public static PedidoDeTemplate Pedido(
        string nome,
        string[]? parametros = null,
        MediaMessage? midia = null,
        string? botao = null,
        string corpoRenderizado = "corpo renderizado") =>
        new(nome, TemplatesDaMeta.Idioma, parametros ?? ["Sidney"], corpoRenderizado, midia, botao);
}
