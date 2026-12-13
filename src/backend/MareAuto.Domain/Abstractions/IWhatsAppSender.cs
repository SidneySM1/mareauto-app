namespace MareAuto.Domain.Abstractions;

/// <summary>
/// Envio de WhatsApp independente de provedor (NOTIFICACOES §7; PLANO §6 decisão 55).
/// v1: única implementação <c>UazapiWhatsAppSender</c> (módulo <c>integracoes</c>) sobre
/// <see cref="IUazapiClient"/>. <c>OutboxWorker</c>, <c>IntegrationHealthWorker</c> e os
/// endpoints de teste dependem só desta interface.
/// </summary>
public interface IWhatsAppSender
{
    /// <summary>
    /// Qual provedor é este. O roteador usa para escolher, e o log usa para dizer por onde a
    /// mensagem saiu — sem isso, "falhou ao enviar" não diz se foi a sessão ou a Meta.
    /// </summary>
    string Provedor { get; }

    /// <summary>
    /// Se este provedor consegue falar com GRUPO. A Cloud API da Meta NÃO consegue, e é por isso
    /// que a uazapi continua no sistema: não é redundância, é a única que atende o canal de grupo.
    /// </summary>
    bool AtendeGrupo { get; }

    Task<SendResult> SendTextAsync(Guid tenantId, string destination, string text, CancellationToken ct);

    /// <summary>
    /// Envia um TEMPLATE APROVADO. É o único jeito de iniciar conversa na Meta; na uazapi, que
    /// manda texto livre, a implementação cai no <paramref name="pedido"/>.<c>CorpoRenderizado</c>
    /// e o resultado é o mesmo que hoje.
    /// </summary>
    Task<SendResult> SendTemplateAsync(Guid tenantId, string destination, PedidoDeTemplate pedido, CancellationToken ct);
    Task<SendResult> SendMediaAsync(Guid tenantId, string destination, MediaMessage media, CancellationToken ct);
    Task<WhatsAppStatus> GetStatusAsync(Guid tenantId, CancellationToken ct);
    Task<IReadOnlyList<WhatsAppGroup>> ListGroupsAsync(Guid tenantId, CancellationToken ct);
}

/// <summary>
/// Resultado de um envio. <see cref="Retryable"/> segue NOTIFICACOES §7-e: 429/5xx/rede → true;
/// 4xx (≠ 429) → false (Failed imediato).
/// </summary>
public sealed record SendResult(
    bool Ok,
    string? ProviderMessageId,
    int? StatusCode,
    string? Error,
    bool Retryable,
    bool ProblemaDeTemplate = false)
{
    public static SendResult Sucesso(string? providerMessageId, int statusCode = 200) =>
        new(true, providerMessageId, statusCode, null, false);

    /// <param name="problemaDeTemplate">
    /// A recusa é DO TEMPLATE, não da mensagem: nome que não existe na conta, template ainda em
    /// aprovação, pausado por qualidade, ou parâmetro diferente do aprovado (família <c>132xxx</c>
    /// da Meta, e também o que o próprio sistema barra antes de enviar).
    ///
    /// <para>
    /// Importa porque o remédio é outro: repetir não adianta — o template não vai ficar aprovado
    /// porque tentamos de novo — mas o TEXTO ainda pode sair pela sessão (uazapi), que manda texto
    /// livre. Quem decide isso é o <c>OutboxWorker</c>; aqui só se diz o que aconteceu.
    /// </para>
    /// </param>
    public static SendResult Falha(int? statusCode, string erro, bool retryable, bool problemaDeTemplate = false) =>
        new(false, null, statusCode, erro, retryable, problemaDeTemplate);
}

/// <summary>Mídia para <c>POST /send/media</c>: tipo <c>image|document|video|audio</c>.</summary>
/// <summary>
/// Um envio por template: o nome aprovado na Meta, os parâmetros em ORDEM e o corpo já
/// renderizado como alternativa para provedor que manda texto livre.
/// </summary>
/// <param name="Nome">Nome do template aprovado (ex.: <c>koryumm_service_order_ready</c>).</param>
/// <param name="Idioma">Código do idioma do template (<c>pt_BR</c>).</param>
/// <param name="Parametros">Valores do corpo, na ordem de <c>{{1}}</c>, <c>{{2}}</c>…</param>
/// <param name="CorpoRenderizado">
/// O mesmo texto que a uazapi enviaria. Guardado junto de propósito: é o que permite trocar de
/// provedor sem reescrever quem chama, e é o que a tela de Mensagens mostra.
/// </param>
/// <param name="Midia">
/// Cabeçalho de mídia, quando o template tem um (PDF do orçamento, fotos do check-in).
/// </param>
/// <param name="ParametroDoBotao">
/// Sufixo variável do botão de URL, quando o template tem um — na Meta a variável do botão só
/// pode ser o FIM da URL, então aqui vai só o token, não o endereço inteiro.
/// </param>
public sealed record PedidoDeTemplate(
    string Nome,
    string Idioma,
    IReadOnlyList<string> Parametros,
    string CorpoRenderizado,
    MediaMessage? Midia = null,
    string? ParametroDoBotao = null);

public sealed record MediaMessage(
    string Url,
    string Type,
    string? Caption = null,
    string? FileName = null);

/// <summary>
/// Estado da sessão. <see cref="State"/> ∈ <c>connected|connecting|disconnected|hibernated|unknown</c>;
/// <see cref="Configured"/> falso quando o tenant não tem a integração preenchida.
/// </summary>
public sealed record WhatsAppStatus(
    bool Configured,
    string State,
    string? PairedNumber,
    string? Detail)
{
    public bool Connected => Configured && string.Equals(State, "connected", StringComparison.OrdinalIgnoreCase);

    public static readonly WhatsAppStatus NaoConfigurado = new(false, "unknown", null, "Integração de WhatsApp não configurada.");
}

public sealed record WhatsAppGroup(string Jid, string Name);
