namespace MareAuto.Infrastructure.Services.Meta;

/// <summary>
/// Um template aprovado na Meta, do ponto de vista de QUEM ENVIA. Não é o corpo da submissão
/// (esse está em <c>docs/meta-templates.json</c>) — é só o que o envio precisa saber para montar
/// os <c>components</c> certos: quantos parâmetros o corpo tem, se há cabeçalho de mídia, se há
/// botão de URL com sufixo e quais <c>payload</c> os botões de resposta rápida devem carregar.
/// </summary>
/// <param name="EventKey">Chave do evento do sistema (<c>quote.sent</c>), como está em <c>notification_rules</c>.</param>
/// <param name="Nome">Nome aprovado na Meta (<c>koryumm_quote_sent</c>).</param>
/// <param name="Marketing">
/// <c>MARKETING</c> na Meta (os 6 com <c>is_marketing = true</c>). Guardado aqui porque categoria
/// decide preço e opt-in, e porque se a Meta recategorizar algum, é aqui que se corrige.
/// </param>
/// <param name="CabecalhoDeMidia">
/// <c>document</c>, <c>image</c> ou <c>null</c>. Quando não é nulo, o arquivo é OBRIGATÓRIO no
/// envio: template com cabeçalho de mídia é promessa de anexo em toda mensagem, e sem o anexo a
/// Meta recusa o envio inteiro.
/// </param>
/// <param name="Parametros">Quantidade de <c>{{n}}</c> no corpo. Serve para o log avisar divergência antes da Meta.</param>
/// <param name="TemBotaoUrl">
/// Há botão de URL, e a variável dele é SUFIXO do endereço. Quando verdadeiro, o envio precisa do
/// token em <c>PedidoDeTemplate.ParametroDoBotao</c>. O índice é sempre <c>0</c>: em todos os 28
/// templates o botão de URL é o primeiro da lista — as respostas rápidas vêm depois porque a Meta
/// exige que elas fiquem AGRUPADAS (ela recusa <c>[QR, URL, QR]</c>).
/// </param>
/// <param name="RespostasRapidas">
/// <c>payload</c> de cada botão de resposta rápida, na ordem em que foram declarados no template.
/// O rótulo que o cliente lê fica no template; o <c>payload</c> vai no ENVIO e é o que chega no
/// webhook (<c>messages[].button.payload</c>). É o que deixa o botão dizer "Aprovar tudo" e ainda
/// entregar <c>APROVO</c> ao backend, sem relaxar <c>PalavrasDeAprovacao</c>.
/// </param>
public sealed record TemplateDaMeta(
    string EventKey,
    string Nome,
    bool Marketing,
    string? CabecalhoDeMidia,
    int Parametros,
    bool TemBotaoUrl,
    IReadOnlyList<string> RespostasRapidas)
{
    /// <summary>Índice do botão de URL dentro de <c>buttons</c> — sempre 0 (ver <see cref="TemBotaoUrl"/>).</summary>
    public const int IndiceDoBotaoUrl = 0;

    /// <summary>Índice da primeira resposta rápida: 1 quando há botão de URL antes dela, 0 quando não há.</summary>
    public int PrimeiraRespostaRapida => TemBotaoUrl ? 1 : 0;
}

/// <summary>
/// Catálogo dos 28 templates aprovados em desenho (<c>docs/meta-templates.md</c> §4) e o mapa
/// <c>eventKey → template</c>.
///
/// Existe porque na Cloud API o nome do template, a presença de mídia e o <c>payload</c> de cada
/// botão são contrato FIXO, acordado com a Meta na aprovação: quem enfileira a mensagem não pode
/// inventar. O despachante traz os VALORES (parâmetros, token do botão, PDF); o que é estrutura
/// vem daqui.
///
/// <para>
/// Fonte única do nome: <c>koryumm_</c> + a chave do evento com <c>.</c> virando <c>_</c>
/// (<see cref="NomeDoEvento"/>) — o mesmo que gerou o <c>.json</c> da submissão. A lista está
/// escrita à mão, e não derivada do arquivo, porque o que vale é o que a META APROVOU: se um
/// template for recusado ou recategorizado, a verdade muda aqui e não no documento.
/// </para>
/// </summary>
public static class TemplatesDaMeta
{
    /// <summary>Prefixo exigido em todos os nomes (a Meta só aceita minúscula, dígito e <c>_</c>).</summary>
    public const string Prefixo = "koryumm_";

    /// <summary>Único idioma do catálogo. Vai em <c>template.language.code</c>.</summary>
    public const string Idioma = "pt_BR";

    /// <summary>Cabeçalho de mídia: PDF do orçamento.</summary>
    public const string MidiaDocumento = "document";

    /// <summary>Cabeçalho de mídia: foto da entrada do veículo.</summary>
    public const string MidiaImagem = "image";

    // payload dos botões de resposta rápida (docs/meta-templates.md §6.4). Os quatro primeiros já
    // são reconhecidos pelo InboundWebhookService; AGENDAR e REMARCAR são novos e, sem tratamento,
    // caem no caminho genérico (InboundMessage + inbound.customer_replied) — degradação aceitável.
    private const string Aprovo = "APROVO";
    private const string Autorizo = "AUTORIZO";
    private const string Confirmar = "CONFIRMAR";
    private const string Parar = "PARAR";
    private const string Agendar = "AGENDAR";
    private const string Remarcar = "REMARCAR";

    /// <summary>Os 28 templates, em ordem alfabética de nome (igual ao <c>.json</c> da submissão).</summary>
    public static readonly IReadOnlyList<TemplateDaMeta> Todos =
    [
        Utilitario("appointment.created", 7),
        Utilitario("appointment.reminder_24h", 4, respostas: [Confirmar, Remarcar]),
        Utilitario("appointment.rescheduled_or_cancelled", 4),

        Marketing("customer.birthday", 2, respostas: [Parar]),
        Marketing("customer.tier_up", 3, respostas: [Parar]),
        Marketing("customer.vip_granted", 3, respostas: [Parar]),
        Marketing("maintenance.due", 5, respostas: [Agendar, Parar]),

        Utilitario("payment.pending", 5, botaoUrl: true),
        Utilitario("payment.received", 4, botaoUrl: true),
        Utilitario("post_delivery.follow_up", 2, botaoUrl: true),

        Utilitario("quote.additional_authorization", 4, midia: MidiaDocumento, botaoUrl: true, respostas: [Autorizo]),
        // O MEIO DO SERVIÇO TAMBÉM LEVA O LINK (14/12/2026).
        //
        // Sete avisos ao cliente levavam a página pública e estes três não — justamente os
        // que chegam enquanto o carro ESTÁ na oficina e o cliente está esperando: orçamento
        // aprovado, esperando peça e previsão mudou. Ele só recebia link de novo quando o
        // carro ficava pronto. Nenhum deles prometia link, então não mentiam; faltava.
        Utilitario("quote.approved", 4, botaoUrl: true),
        Utilitario("quote.reminder", 2, botaoUrl: true, respostas: [Aprovo]),
        Utilitario("quote.sent", 6, midia: MidiaDocumento, botaoUrl: true, respostas: [Aprovo]),

        Marketing("radar.matched", 4, respostas: [Agendar, Parar]),
        Utilitario("receivable.overdue", 5, botaoUrl: true),

        // TODO AVISO AO CLIENTE QUE TEM OS LEVA O LINK (14/12/2026).
        //
        // A mensagem sai do número da PLATAFORMA, não do da oficina. Quem responde ali não
        // está falando com a oficina — e a oficina não fica sabendo. O link é o caminho de
        // volta: a página pública tem "Falar com a oficina", com o WhatsApp real dela.
        //
        // Por isso o botão deixou de ser conforto e virou regra: todo template de cliente
        // cujo evento publica `os.link` tem botão. Os que não têm (agenda, manutenção,
        // garantia, níveis, Radar) é porque o evento não tem OS — não por escolha.
        Utilitario("service_order.cancelled", 3, botaoUrl: true),
        Utilitario("service_order.checked_in", 5, botaoUrl: true),
        Utilitario("service_order.checkin_photos", 3, midia: MidiaImagem, botaoUrl: true),
        Utilitario("service_order.delivered", 2, botaoUrl: true),
        Utilitario("service_order.eta_changed", 3, botaoUrl: true),
        Utilitario("service_order.in_progress", 4, botaoUrl: true),
        // SEM BOTÃO, e isto é uma decisão, não um esquecimento (15/12/2026).
        //
        // Ele ganhou botão em 14/12 junto com os outros oito, e foi o único que quebrou: o evento
        // `ServiceOrderManualMessageEvent` existe TAMBÉM sem OS (mensagem avulsa a um cliente pela
        // tela de Mensagens, lembrete pessoal sem OS), e sem OS não há link público nenhum. Botão
        // na Meta é tudo-ou-nada: o template exige o parâmetro do sufixo em TODO envio, e os
        // envios sem OS seriam recusados para sempre — caindo na uazapi, que é só do grupo.
        //
        // Visto ao vivo: a mensagem de recebimento da OS #98 chegou pela uazapi, marcada
        // "Enviada", com o erro guardado em `LastError` e ninguém olhando.
        //
        // O texto é escrito por uma pessoa: quem quiser mandar link, escreve. E o aviso de
        // recebimento já traz o link no corpo (`Rotulos.AvisoDeRecebimento`).
        Utilitario("service_order.manual_message", 5),
        Utilitario("service_order.ready", 5, botaoUrl: true),
        // COM BOTÃO, como o `service_order.ready` logo acima. O dono recebeu este aviso em
        // 14/12/2026 e relatou: "não tem ação, link, nem nada". Era verdade — a primeira
        // mensagem de "está pronto" leva o botão e a COBRANÇA de retirada não levava,
        // justamente a que vai para quem ainda não veio buscar. Ela pergunta "quer combinar
        // um horário?" e não dava como responder nada.
        Utilitario("service_order.ready_not_collected", 4, botaoUrl: true),
        Utilitario("service_order.waiting_parts", 3, botaoUrl: true),

        Utilitario("survey.sent", 2, botaoUrl: true),
        Marketing("warranty.expiring", 4, respostas: [Agendar, Parar]),
    ];

    private static readonly Dictionary<string, TemplateDaMeta> PorEvento =
        Todos.ToDictionary(t => t.EventKey, StringComparer.OrdinalIgnoreCase);

    private static readonly Dictionary<string, TemplateDaMeta> PorNome =
        Todos.ToDictionary(t => t.Nome, StringComparer.OrdinalIgnoreCase);

    /// <summary>Template do evento, ou <c>null</c> quando o evento não tem template de cliente.</summary>
    public static TemplateDaMeta? PorEventKey(string? eventKey) =>
        eventKey is not null && PorEvento.TryGetValue(eventKey.Trim(), out var t) ? t : null;

    /// <summary>
    /// Template por nome aprovado. O envio chega com o NOME (é o que o <c>PedidoDeTemplate</c>
    /// carrega), então é por aqui que o cliente HTTP descobre mídia e botões.
    /// </summary>
    public static TemplateDaMeta? PorNomeDoTemplate(string? nome) =>
        nome is not null && PorNome.TryGetValue(nome.Trim(), out var t) ? t : null;

    /// <summary>Nome do template do evento, ou <c>null</c> — para quem só quer enfileirar.</summary>
    public static string? Nome(string? eventKey) => PorEventKey(eventKey)?.Nome;

    /// <summary>
    /// A regra de nome, isolada para não haver duas verdades: <c>koryumm_</c> + chave com
    /// <c>.</c> → <c>_</c>, tudo em minúscula.
    /// </summary>
    public static string NomeDoEvento(string eventKey) =>
        Prefixo + eventKey.Trim().ToLowerInvariant().Replace('.', '_');

    private static TemplateDaMeta Utilitario(
        string eventKey, int parametros, string? midia = null, bool botaoUrl = false, string[]? respostas = null) =>
        new(eventKey, NomeDoEvento(eventKey), false, midia, parametros, botaoUrl, respostas ?? []);

    private static TemplateDaMeta Marketing(
        string eventKey, int parametros, string? midia = null, bool botaoUrl = false, string[]? respostas = null) =>
        new(eventKey, NomeDoEvento(eventKey), true, midia, parametros, botaoUrl, respostas ?? []);
}
