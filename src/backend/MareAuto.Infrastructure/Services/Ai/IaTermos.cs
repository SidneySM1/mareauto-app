using MareAuto.Domain.Enums;
using MareAuto.Infrastructure.Services.Catalog;

namespace MareAuto.Infrastructure.Services.Ai;

/// <summary>
/// O vocabulário de balcão: o que o cliente DIZ ("faz um barulho quando freio") traduzido para o que
/// o catálogo CHAMA ("pastilha", "disco") e para o sistema do carro ("freios").
///
/// Serve a três coisas, e é por isso que mora num lugar só:
/// <list type="number">
///   <item>escolher quais itens do catálogo vão ao prompt da IA-02 (<see cref="IaContextoLoader"/>);</item>
///   <item>o FALLBACK da IA-02, que é busca textual no catálogo (IA.md §5);</item>
///   <item>o FALLBACK da IA-01, que precisa chutar o sistema provável e as verificações (IA.md §4).</item>
/// </list>
///
/// A lista é curta de propósito: cobre as queixas que aparecem todo dia numa oficina brasileira, sem
/// virar um dicionário que ninguém mantém. Quando não casa nada, o fallback diz "não deu" em vez de
/// inventar — o mecânico preenche na mão, que é o caminho que sempre existiu.
/// </summary>
public static class IaTermos
{
    /// <summary>Sistemas aceitos pela IA-01 (IA.md §4, lista fechada).</summary>
    public static readonly string[] Sistemas =
    [
        "motor", "freios", "suspensao", "eletrica", "arrefecimento", "transmissao",
        "direcao", "ar_condicionado", "escapamento", "alimentacao", "outro",
    ];

    /// <summary>Probabilidades aceitas nas hipóteses da IA-01 (IA.md §4).</summary>
    public static readonly string[] Probabilidades = ["alta", "media", "baixa"];

    /// <summary>Urgências aceitas pela IA-01 (IA.md §4). <c>nao_dirigir</c> sugere <c>Priority=Urgent</c>.</summary>
    public static readonly string[] Urgencias = ["baixa", "media", "alta", "nao_dirigir"];

    /// <summary>Objetivos aceitos pela IA-03 (IA.md §6).</summary>
    public static readonly string[] Objetivos =
    [
        "avisar_atraso", "explicar_orcamento", "pedir_autorizacao_item", "cobrar_com_delicadeza",
        "agradecer", "confirmar_agendamento", "livre",
    ];

    /// <summary>Palavra de queixa mínima que vale como termo de busca (abaixo disso é "do", "com", "uma").</summary>
    private const int TamanhoMinimoDaPalavra = 4;

    /// <summary>Uma pista do balcão: o que o cliente diz, o sistema que isso costuma ser e o que conferir.</summary>
    /// <param name="Pistas">Pedaços de texto que a queixa pode conter.</param>
    /// <param name="Sistema">Sistema de <see cref="Sistemas"/>.</param>
    /// <param name="Termos">Palavras do catálogo que esta queixa costuma puxar.</param>
    /// <param name="Verificacoes">O que o mecânico confere primeiro — vira a lista do fallback da IA-01.</param>
    /// <param name="Perguntas">O que falta saber para fechar o diagnóstico.</param>
    public sealed record Pista(
        string[] Pistas,
        string Sistema,
        string[] Termos,
        string[] Verificacoes,
        string[] Perguntas);

    /// <summary>
    /// As pistas, na ordem em que são testadas. Freios primeiro porque é a queixa em que errar o
    /// sistema custa mais caro.
    /// </summary>
    public static readonly Pista[] Pistas =
    [
        new(["frea", "frei", "freio", "pastilha", "disco", "range", "chiado", "pedal"],
            "freios",
            ["pastilha", "disco", "freio", "fluido de freio"],
            ["Medir a espessura das pastilhas dianteiras e traseiras",
             "Conferir disco (sulco, empenamento e espessura mínima)",
             "Verificar nível e aspecto do fluido de freio",
             "Testar curso e firmeza do pedal"],
            ["O barulho aparece com o freio frio ou quente?",
             "O pedal está baixo ou esponjoso?"]),

        new(["oleo", "óleo", "lubrifica", "revisao", "revisão", "troca de oleo", "fumaca", "fumaça", "consumo de oleo"],
            "motor",
            ["oleo", "filtro de oleo", "filtro"],
            ["Conferir nível e aspecto do óleo do motor",
             "Procurar vazamento no cárter, tampa de válvulas e retentores",
             "Verificar a data e o km da última troca no histórico"],
            ["Há quanto tempo foi a última troca de óleo?",
             "Precisa completar óleo entre as trocas?"]),

        new(["agua", "água", "aquec", "esquenta", "radiador", "ferve", "temperatura", "ventoinha"],
            "arrefecimento",
            ["arrefecimento", "radiador", "aditivo", "valvula termostatica", "bomba de agua"],
            ["Verificar nível e aspecto do líquido de arrefecimento",
             "Testar o funcionamento da ventoinha e do sensor de temperatura",
             "Procurar vazamento em mangueiras, radiador e bomba d'água",
             "Conferir a válvula termostática"],
            ["Esquenta no trânsito parado ou também na estrada?",
             "Já precisou completar água/aditivo recentemente?"]),

        new(["falha", "falhando", "engasga", "perda de forca", "perda de força", "injecao", "injeção",
             "tranco", "morre", "marcha lenta"],
            "alimentacao",
            ["vela", "bico injetor", "filtro de combustivel", "bobina"],
            ["Ler os códigos de falha com o scanner",
             "Inspecionar velas e bobinas",
             "Testar pressão de combustível e vazão dos bicos",
             "Conferir filtro de combustível e de ar"],
            ["Acontece com o motor frio ou quente?",
             "Em qual combustível aconteceu (gasolina, etanol ou GNV)?"]),

        new(["suspensao", "suspensão", "barulho", "lombada", "amortecedor", "batendo", "estalo", "buraco"],
            "suspensao",
            ["amortecedor", "bandeja", "pivo", "bieleta", "coxim", "mola"],
            ["Inspecionar amortecedores, coxins e molas",
             "Verificar folga em bieletas, pivôs e terminais",
             "Conferir buchas da bandeja e da barra estabilizadora",
             "Teste de rodagem em lombada para localizar o ruído"],
            ["O barulho aparece em lombada, em buraco ou em curva?",
             "Pegou um buraco forte recentemente?"]),

        new(["ar condicionado", "ar-condicionado", "nao gela", "não gela", "ar quente", "climatizador", "cheiro"],
            "ar_condicionado",
            ["ar condicionado", "filtro de cabine", "gas", "compressor"],
            ["Medir pressões de alta e baixa do sistema",
             "Verificar carga de gás e vazamento",
             "Trocar/avaliar o filtro de cabine",
             "Testar o acionamento do compressor e do eletroventilador"],
            ["Parou de gelar de uma vez ou foi perdendo?",
             "Faz algum barulho ao ligar o ar?"]),

        new(["direcao", "direção", "volante", "puxando", "alinha", "pneu", "vibra", "tremor"],
            "direcao",
            ["alinhamento", "balanceamento", "pneu", "terminal de direcao", "caixa de direcao"],
            ["Conferir pressão e desgaste dos quatro pneus",
             "Verificar folga em terminais e caixa de direção",
             "Avaliar alinhamento e balanceamento",
             "Checar nível do fluido da direção hidráulica (quando houver)"],
            ["A vibração aparece em qual velocidade?",
             "O carro puxa para um lado ao frear ou ao soltar o volante?"]),

        new(["bateria", "nao pega", "não pega", "arranque", "descarreg", "luz do painel", "eletric",
             "farol", "lampada", "lâmpada", "vidro eletrico", "seta"],
            "eletrica",
            ["bateria", "alternador", "motor de partida", "lampada", "fusivel", "scanner"],
            ["Testar bateria (tensão em repouso e sob carga)",
             "Medir a corrente de carga do alternador",
             "Conferir fuga de corrente com o carro desligado",
             "Inspecionar chicote, fusíveis e aterramentos"],
            ["Já foi preciso chupeta nos últimos dias?",
             "O carro fica muitos dias parado?"]),

        new(["embreagem", "pesada", "patina", "cambio", "câmbio", "marcha", "transmissao", "transmissão", "trepida"],
            "transmissao",
            ["embreagem", "cabo de embreagem", "fluido do cambio", "coxim do cambio"],
            ["Testar ponto de engate e patinação da embreagem",
             "Conferir nível e aspecto do óleo do câmbio",
             "Verificar coxins e curso do cabo/atuador",
             "Avaliar trocas de marcha em rodagem"],
            ["A marcha engata com dificuldade a frio ou a quente?",
             "O carro é usado em muito trânsito ou em ladeira?"]),

        new(["correia", "dentada", "tensor", "apito", "chiado no motor"],
            "motor",
            ["correia", "tensor", "bomba de agua", "correia de acessorios"],
            ["Inspecionar correia dentada e de acessórios (trincas, folga e desgaste)",
             "Conferir tensores e polias",
             "Verificar o histórico de troca da correia"],
            ["Sabe quando a correia foi trocada pela última vez?",
             "O apito aparece ao ligar ou com o motor quente?"]),

        new(["escapamento", "ronco", "catalisador", "cheiro de gasolina", "fumaca preta", "fumaça preta"],
            "escapamento",
            ["escapamento", "catalisador", "sonda lambda", "coletor"],
            ["Inspecionar escapamento do coletor ao silenciador",
             "Procurar furo, solda aberta e abraçadeira solta",
             "Ler códigos de falha da sonda lambda e do catalisador"],
            ["O ronco apareceu de repente?",
             "Bateu o carro embaixo recentemente?"]),

        new(["limpador", "palheta", "para-brisa", "parabrisa", "agua no vidro"],
            "outro",
            ["palheta", "limpador", "reservatorio"],
            ["Avaliar estado das palhetas",
             "Testar o motor e o esguicho do limpador",
             "Conferir nível do reservatório"],
            ["As palhetas estão riscando ou deixando faixa?"]),
    ];

    /// <summary>Verificações que valem para qualquer queixa — é o que o fallback entrega quando nada casa.</summary>
    public static readonly string[] VerificacoesGerais =
    [
        "Ouvir a queixa com o cliente e reproduzir o problema em rodagem",
        "Ler os códigos de falha com o scanner",
        "Inspeção visual do vão do motor, por baixo e dos quatro pneus",
        "Conferir níveis (óleo, arrefecimento, freio) e procurar vazamento",
    ];

    /// <summary>Perguntas gerais ao cliente quando a queixa não dá pista de sistema.</summary>
    public static readonly string[] PerguntasGerais =
    [
        "Quando o problema começou?",
        "Acontece sempre ou só em alguma situação (frio, quente, chuva, carga)?",
        "Apareceu alguma luz no painel?",
    ];

    /// <summary>
    /// Termos de busca da queixa: palavras com 4 letras ou mais, já sem acento, mais os sinônimos de
    /// catálogo das pistas que casaram.
    /// </summary>
    public static List<string> Extrair(string? texto)
    {
        var normalizado = CatalogText.Normalizar(texto);
        if (normalizado.Length == 0) return [];

        var termos = normalizado
            .Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Where(p => p.Length >= TamanhoMinimoDaPalavra)
            .Distinct(StringComparer.Ordinal)
            .ToList();

        foreach (var pista in Casadas(normalizado))
            foreach (var termo in pista.Termos)
            {
                var limpo = CatalogText.Normalizar(termo);
                if (limpo.Length > 0 && !termos.Contains(limpo, StringComparer.Ordinal)) termos.Add(limpo);
            }

        return termos;
    }

    /// <summary>Pistas cujas palavras aparecem na queixa (já normalizada), na ordem da tabela.</summary>
    public static List<Pista> Casadas(string queixaNormalizada) =>
        Pistas
            .Where(p => p.Pistas.Any(pista => queixaNormalizada.Contains(CatalogText.Normalizar(pista), StringComparison.Ordinal)))
            .ToList();

    /// <summary>Pistas de um texto cru (normaliza antes).</summary>
    public static List<Pista> PistasDe(string? texto) => Casadas(CatalogText.Normalizar(texto));

    /// <summary>O <c>SearchText</c> do catálogo contém algum dos termos.</summary>
    public static bool Casa(string textoDeBusca, IReadOnlyList<string> termos)
    {
        if (termos.Count == 0 || textoDeBusca.Length == 0) return false;
        foreach (var termo in termos)
            if (textoDeBusca.Contains(termo, StringComparison.Ordinal)) return true;
        return false;
    }

    /// <summary>Valor da lista fechada, ou o padrão quando a IA inventou.</summary>
    public static string NaLista(string? valor, string[] aceitos, string padrao)
    {
        if (string.IsNullOrWhiteSpace(valor)) return padrao;
        var limpo = CatalogText.Normalizar(valor).Replace(' ', '_');
        return aceitos.Contains(limpo, StringComparer.Ordinal) ? limpo : padrao;
    }

    /// <summary>Status da OS em pt-BR (CONTEXTO §6). Existe aqui porque <c>Rotulos</c> é da API e a Infrastructure não a referencia.</summary>
    public static string StatusDaOs(ServiceOrderStatus status) => status switch
    {
        ServiceOrderStatus.Contact => "Contato",
        ServiceOrderStatus.Scheduled => "Agendado",
        ServiceOrderStatus.CheckedIn => "Recebido",
        ServiceOrderStatus.Diagnosing => "Em diagnóstico",
        ServiceOrderStatus.QuoteSent => "Orçamento enviado",
        ServiceOrderStatus.Approved => "Aprovado",
        ServiceOrderStatus.InProgress => "Em execução",
        ServiceOrderStatus.WaitingParts => "Aguardando peças",
        ServiceOrderStatus.Ready => "Pronto",
        ServiceOrderStatus.Delivered => "Entregue",
        ServiceOrderStatus.Cancelled => "Cancelado",
        _ => status.ToString(),
    };

    /// <summary>Urgência do item do orçamento em pt-BR, para o prompt da IA-03.</summary>
    public static string UrgenciaDoItem(Urgency urgencia) => urgencia switch
    {
        Urgency.Safety => "seguranca",
        Urgency.Optional => "opcional",
        _ => "recomendado",
    };

    /// <summary>Situação do item para o prompt da IA-03 ("pendente" é o que se pede autorização).</summary>
    public static string SituacaoDoItem(ApprovalStatus status) => status switch
    {
        ApprovalStatus.Approved => "aprovado",
        ApprovalStatus.Rejected => "recusado",
        ApprovalStatus.Deferred => "adiado",
        _ => "pendente",
    };
}
