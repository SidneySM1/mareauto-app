using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using MareAuto.Domain.Entities;

namespace MareAuto.Infrastructure.Services.Push;

/// <summary>
/// O que o <c>sw.js</c> recebe dentro do push, já cifrado. CONTRATO COM O FRONT: os nomes dos campos
/// aqui são lidos em <c>public/sw.js</c> (<c>mostrarAviso</c>); quem renomear um, renomeia lá.
///
/// <para>
/// <b>Vai o conteúdo, não só um "tem coisa nova".</b> A alternativa — mandar push vazio e o worker
/// buscar na API — foi descartada: o celular do mecânico recebe o push muitas vezes sem rede boa, e
/// um worker que precisa de uma chamada HTTP (autenticada, com o token que ele não tem) para saber o
/// que escrever acaba mostrando "Nova notificação" genérico. O corpo já vem cifrado ponta a ponta
/// pela RFC 8291; o serviço de push não lê nada disto.
/// </para>
/// </summary>
public sealed record CargaDePush(
    [property: JsonPropertyName("id")] string Id,
    [property: JsonPropertyName("titulo")] string Titulo,
    [property: JsonPropertyName("corpo")] string Corpo,
    [property: JsonPropertyName("link")] string Link,
    [property: JsonPropertyName("tag")] string Tag,
    [property: JsonPropertyName("severidade")] string Severidade)
{
    /// <summary>Teto do título no aviso do sistema; o Android corta por volta disto de qualquer jeito.</summary>
    public const int MaxDoTitulo = 80;

    /// <summary>Teto do corpo. Android mostra ~120 no estado recolhido; 180 cobre o expandido.</summary>
    public const int MaxDoCorpo = 180;

    /// <summary>Para onde o clique leva quando a notificação não trouxe link (não deveria acontecer).</summary>
    public const string LinkPadrao = "/notificacoes";

    private static readonly JsonSerializerOptions Opcoes = new()
    {
        // Sem escapar acento: o corpo é UTF-8 e cifrado, e `ã` no lugar de `ã` só gastaria
        // bytes do limite de 4 KB do serviço de push.
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    /// <summary>
    /// Monta a carga a partir da linha do sino. Pura: é o que o teste exercita (corte do texto, link
    /// ausente, tag de agrupamento).
    /// </summary>
    public static CargaDePush De(Notification n) => new(
        n.Id.ToString(),
        Corta(n.Title, MaxDoTitulo),
        Corta(n.Body, MaxDoCorpo),
        string.IsNullOrWhiteSpace(n.Link) ? LinkPadrao : n.Link,
        // A TAG faz o sistema SUBSTITUIR o aviso anterior da mesma coisa em vez de empilhar: três
        // avisos sobre a OS #96 viram um só na bandeja. A `DedupeKey` já identifica (evento, entidade,
        // pessoa, canal), que é exatamente o agrupamento desejado.
        string.IsNullOrWhiteSpace(n.DedupeKey) ? n.Id.ToString() : n.DedupeKey,
        n.Severity.ToString());

    public string ParaJson() => JsonSerializer.Serialize(this, Opcoes);

    private static string Corta(string texto, int max)
    {
        var limpo = (texto ?? string.Empty).Trim();
        return limpo.Length <= max ? limpo : limpo[..(max - 1)].TrimEnd() + "…";
    }
}
