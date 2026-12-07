using System.Text.Json;
using System.Text.Json.Serialization;

namespace MareAuto.Infrastructure.Services.Niveis;

/// <summary>
/// PORTA SÓ DE LEITURA do lado cliente dos níveis (NIVEIS §4). Quem consome nível —
/// <c>orcamento</c> (desconto), <c>agenda</c> (prioridade), <c>radar</c> (peso e modelo de mensagem),
/// <c>garantia</c> (dias e km extras), <c>clientes</c>, <c>os</c> e <c>busca</c> (o selo nas listas) —
/// fala com esta interface e nunca com <c>CustomerTier</c>, <c>CustomerTierState</c> ou
/// <c>CustomerVipSettings</c>. É o mesmo padrão de porta que <c>agenda</c> e <c>pesquisa</c> usam
/// para falar com <c>os</c>.
///
/// Duas coisas que esta porta resolve ANTES de devolver, para ninguém reimplementar errado:
/// <list type="number">
///   <item><b>O melhor dos dois, benefício por benefício</b> (NIVEIS §2.4): com degrau e Cliente+
///     concedendo ao mesmo tempo, vale o maior de cada um — nunca a soma. Somar daria 25% de desconto
///     a quem é Ouro e Cliente+ sem ninguém ter decidido isso. Cada linha diz a
///     <see cref="BeneficioEfetivo.Fonte"/> ("degrau" ou "vip"), que é o que a ficha do cliente mostra.</item>
///   <item><b>O selo em lote</b> (<see cref="SelosAsync"/>): API §25 é explícita em que card do
///     cliente, cabeçalho da OS, card do Radar e resultado de busca recebem o selo EMBUTIDO no DTO do
///     próprio módulo. Uma chamada por linha de lista seria N+1 no celular da recepção.</item>
/// </list>
///
/// Com o módulo desligado vale a implementação NEUTRA (<see cref="TierReaderNeutro"/>): sem selo e
/// sem benefício, e tudo continua funcionando. Quem chama não precisa saber da flag.
/// </summary>
public interface ITierReader
{
    /// <summary>
    /// O lado cliente dos níveis está ligado nesta oficina (<c>TiersEnabled</c> e
    /// <c>CustomerTiersEnabled</c>)? <c>false</c> na implementação neutra. Quem chama usa isto só
    /// para não desenhar o espaço do selo — as outras chamadas já degradam em silêncio.
    /// </summary>
    Task<bool> LigadoAsync(Guid tenantId, CancellationToken ct);

    /// <summary>Selo de um cliente; <c>null</c> com o módulo desligado ou cliente sem estado calculado.</summary>
    Task<SeloDoCliente?> SeloAsync(Guid tenantId, Guid clienteId, CancellationToken ct);

    /// <summary>
    /// Selos de vários clientes numa consulta. Cliente sem selo simplesmente não aparece no
    /// dicionário — quem chama trata ausência como "sem selo", nunca como erro.
    /// </summary>
    Task<IReadOnlyDictionary<Guid, SeloDoCliente>> SelosAsync(
        Guid tenantId, IReadOnlyCollection<Guid> clienteIds, CancellationToken ct);

    /// <summary>
    /// Benefícios EFETIVOS do cliente, já resolvidos pelo melhor-dos-dois. Nunca devolve
    /// <c>null</c>: sem nível, devolve <see cref="BeneficiosEfetivos.Nenhum"/>.
    /// </summary>
    Task<BeneficiosEfetivos> BeneficiosAsync(Guid tenantId, Guid clienteId, CancellationToken ct);
}

/// <summary>O degrau dentro do selo (API §25: <c>{degrau:{nome,cor,ordem}, vip:bool}</c>).</summary>
public sealed record DegrauDoSelo(Guid Id, string Nome, string Cor, int Ordem);

/// <summary>
/// Os DOIS selos lado a lado (NIVEIS §2.5). O de Cliente+ é visualmente distinto do degrau — não é
/// "um degrau acima", é outra coisa —, por isso ele traz nome e cor próprios em vez de reusar os do
/// degrau. Nenhum dos dois aparece nas páginas públicas que o cliente abre (NIVEIS §1.5).
/// </summary>
/// <param name="Degrau">Degrau efetivo (o fixado na mão enquanto vale, senão o calculado); nulo antes do primeiro cálculo.</param>
/// <param name="DegrauManual">O degrau veio de override humano — a tela mostra o motivo no tooltip.</param>
/// <param name="Vip">A marca Cliente+ está valendo.</param>
/// <param name="VipNome">Como a oficina chamou a marca ("Cliente+", "Parceiro").</param>
/// <param name="VipCor">Cor da marca.</param>
public sealed record SeloDoCliente(
    DegrauDoSelo? Degrau,
    bool DegrauManual,
    bool Vip,
    string? VipNome,
    string? VipCor);

/// <summary>De onde veio o benefício efetivo (API §25.2: <c>fonte: "degrau" | "vip"</c>).</summary>
public static class FonteDeBeneficio
{
    public const string Degrau = "degrau";
    public const string Vip = "vip";
}

/// <summary>Uma linha da lista <c>beneficios</c> de <c>GET /api/niveis/clientes/{id}</c>.</summary>
/// <param name="Chave">Chave estável (<c>descontoPercentual</c>), para quem consome não comparar rótulo.</param>
/// <param name="Rotulo">Como a tela escreve ("Desconto automático").</param>
/// <param name="Valor">Número, booleano ou lista de texto — o valor que VENCEU.</param>
/// <param name="Fonte">"degrau" ou "vip": de qual das duas marcas veio o valor vencedor.</param>
public sealed record BeneficioEfetivo(string Chave, string Rotulo, object? Valor, string Fonte);

/// <summary>
/// Benefícios do cliente já resolvidos. Os campos tipados existem para quem CONSOME decidir
/// (o orçamento quer o percentual, a agenda quer a prioridade); <see cref="Linhas"/> existe para a
/// tela mostrar a lista com a fonte de cada um.
/// </summary>
/// <param name="DescontoPercentual">Percentual sugerido no orçamento. O desconto manual da OS continua valendo, e o maior vence.</param>
/// <param name="PrioridadeAgenda">Peso no encaixe e na lista de espera (0 = sem prioridade).</param>
/// <param name="GarantiaDias">Dias somados à garantia padrão na entrega.</param>
/// <param name="GarantiaKm">Km somados à garantia padrão na entrega.</param>
/// <param name="Cortesias">Lista para a recepção oferecer no check-in (leva-e-traz, lavagem, café).</param>
/// <param name="PesoRadar">Peso extra na fila do Radar.</param>
/// <param name="AvisarSubida">Avisar o cliente quando sobe — só com consentimento de marketing.</param>
/// <param name="ModeloDeMensagemRadar">Chave de <c>MessageTemplate</c> própria para o Radar; nula = o padrão.</param>
/// <param name="Linhas">A mesma coisa em lista, cada linha com a fonte.</param>
public sealed record BeneficiosEfetivos(
    decimal DescontoPercentual,
    int PrioridadeAgenda,
    int GarantiaDias,
    int GarantiaKm,
    IReadOnlyList<string> Cortesias,
    int PesoRadar,
    bool AvisarSubida,
    string? ModeloDeMensagemRadar,
    IReadOnlyList<BeneficioEfetivo> Linhas)
{
    public static readonly BeneficiosEfetivos Nenhum =
        new(0m, 0, 0, 0, [], 0, false, null, []);
}

/// <summary>
/// Os benefícios de UMA fonte (um degrau ou a marca Cliente+), como ficam gravados em
/// <c>BenefitsJson</c>. Cada um liga ou desliga por conta própria (NIVEIS §1.4): benefício ausente é
/// benefício desligado, e não "herdado do degrau de baixo" — herança silenciosa seria impossível de
/// explicar na tela.
/// </summary>
public sealed class BeneficiosDeNivel
{
    /// <summary>Teto de cortesias por fonte: a lista é para a recepção LER no balcão.</summary>
    public const int MaximoDeCortesias = 10;

    public const int TamanhoCortesia = 60;

    [JsonPropertyName("descontoPercentual")]
    public decimal? DescontoPercentual { get; set; }

    [JsonPropertyName("prioridadeAgenda")]
    public int? PrioridadeAgenda { get; set; }

    [JsonPropertyName("garantiaDias")]
    public int? GarantiaDias { get; set; }

    [JsonPropertyName("garantiaKm")]
    public int? GarantiaKm { get; set; }

    [JsonPropertyName("cortesias")]
    public List<string>? Cortesias { get; set; }

    [JsonPropertyName("pesoRadar")]
    public int? PesoRadar { get; set; }

    [JsonPropertyName("avisarSubida")]
    public bool? AvisarSubida { get; set; }

    [JsonPropertyName("modeloDeMensagemRadar")]
    public string? ModeloDeMensagemRadar { get; set; }

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    /// <summary>Lê o JSON guardado; nunca lança (JSON ilegível vira "sem benefício").</summary>
    public static BeneficiosDeNivel Ler(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return new BeneficiosDeNivel();
        try
        {
            return JsonSerializer.Deserialize<BeneficiosDeNivel>(json, Json) ?? new BeneficiosDeNivel();
        }
        catch (JsonException)
        {
            return new BeneficiosDeNivel();
        }
    }

    public static string Gravar(BeneficiosDeNivel? b) =>
        b is null ? "{}" : JsonSerializer.Serialize(b, Json);

    /// <summary>Normaliza o que veio da tela: percentual de 0 a 100, nada negativo, cortesias limpas.</summary>
    public BeneficiosDeNivel Normalizar()
    {
        if (DescontoPercentual is { } d) DescontoPercentual = Math.Clamp(Math.Round(d, 2), 0m, 100m);
        if (PrioridadeAgenda is { } p) PrioridadeAgenda = Math.Clamp(p, 0, 100);
        if (GarantiaDias is { } dias) GarantiaDias = Math.Clamp(dias, 0, 3650);
        if (GarantiaKm is { } km) GarantiaKm = Math.Clamp(km, 0, 1_000_000);
        if (PesoRadar is { } peso) PesoRadar = Math.Clamp(peso, 0, 100);

        if (Cortesias is not null)
        {
            Cortesias = Cortesias
                .Select(c => c?.Trim() ?? string.Empty)
                .Where(c => c.Length > 0)
                .Select(c => c.Length > TamanhoCortesia ? c[..TamanhoCortesia] : c)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .Take(MaximoDeCortesias)
                .ToList();
            if (Cortesias.Count == 0) Cortesias = null;
        }

        if (ModeloDeMensagemRadar is not null)
        {
            var chave = ModeloDeMensagemRadar.Trim();
            ModeloDeMensagemRadar = chave.Length == 0 ? null : chave.Length > 80 ? chave[..80] : chave;
        }

        return this;
    }

    // ───────────────────────── O melhor dos dois (NIVEIS §2.4) ─────────────────────────

    /// <summary>Rótulos das chaves de benefício, num lugar só (a tela não reescreve a frase).</summary>
    public static readonly IReadOnlyDictionary<string, string> Rotulos = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["descontoPercentual"] = "Desconto automático",
        ["prioridadeAgenda"] = "Prioridade na agenda",
        ["garantiaDias"] = "Garantia estendida (dias)",
        ["garantiaKm"] = "Garantia estendida (km)",
        ["cortesias"] = "Cortesias",
        ["pesoRadar"] = "Peso no Radar",
        ["avisarSubida"] = "Avisar o cliente quando sobe",
        ["modeloDeMensagemRadar"] = "Modelo de mensagem do Radar",
    };

    /// <summary>
    /// Resolve degrau + Cliente+ em um conjunto de benefícios, <b>o melhor de cada um</b> e nunca a
    /// soma (NIVEIS §2.4):
    /// <list type="bullet">
    ///   <item>desconto, prioridade, dias, km e peso: o MAIOR valor, cada um por si — o maior em dias
    ///     e o maior em km podem vir de fontes diferentes, e podem;</item>
    ///   <item>cortesias: UNIÃO das duas listas, sem repetir;</item>
    ///   <item>avisar subida: ligado se qualquer uma das duas liga;</item>
    ///   <item>modelo de mensagem do Radar: o do VIP vence, porque é a marca mais específica.</item>
    /// </list>
    /// Empate vai para o <b>degrau</b>: é a marca que a oficina consegue explicar com a conta aberta,
    /// e a tela mostra uma fonte só por linha.
    /// </summary>
    public static BeneficiosEfetivos Resolver(BeneficiosDeNivel? degrau, BeneficiosDeNivel? vip)
    {
        var d = degrau ?? new BeneficiosDeNivel();
        var v = vip ?? new BeneficiosDeNivel();
        var linhas = new List<BeneficioEfetivo>();

        var desconto = MaiorDecimal("descontoPercentual", d.DescontoPercentual, v.DescontoPercentual, linhas);
        var prioridade = MaiorInt("prioridadeAgenda", d.PrioridadeAgenda, v.PrioridadeAgenda, linhas);
        var dias = MaiorInt("garantiaDias", d.GarantiaDias, v.GarantiaDias, linhas);
        var km = MaiorInt("garantiaKm", d.GarantiaKm, v.GarantiaKm, linhas);

        // União sem repetir. A fonte da LINHA é "degrau" quando o degrau contribuiu com algo, e "vip"
        // quando a lista inteira veio da marca — o detalhe por item não cabe numa linha só, e o que a
        // recepção precisa saber é o que oferecer.
        var cortesias = new List<string>();
        foreach (var c in (d.Cortesias ?? []).Concat(v.Cortesias ?? []))
            if (!cortesias.Contains(c, StringComparer.OrdinalIgnoreCase))
                cortesias.Add(c);
        if (cortesias.Count > 0)
            linhas.Add(new BeneficioEfetivo("cortesias", Rotulos["cortesias"], cortesias,
                d.Cortesias is { Count: > 0 } ? FonteDeBeneficio.Degrau : FonteDeBeneficio.Vip));

        var peso = MaiorInt("pesoRadar", d.PesoRadar, v.PesoRadar, linhas);

        var avisar = (d.AvisarSubida ?? false) || (v.AvisarSubida ?? false);
        if (avisar)
            linhas.Add(new BeneficioEfetivo("avisarSubida", Rotulos["avisarSubida"], true,
                d.AvisarSubida == true ? FonteDeBeneficio.Degrau : FonteDeBeneficio.Vip));

        var modelo = v.ModeloDeMensagemRadar ?? d.ModeloDeMensagemRadar;
        if (modelo is not null)
            linhas.Add(new BeneficioEfetivo("modeloDeMensagemRadar", Rotulos["modeloDeMensagemRadar"], modelo,
                v.ModeloDeMensagemRadar is not null ? FonteDeBeneficio.Vip : FonteDeBeneficio.Degrau));

        return new BeneficiosEfetivos(desconto, prioridade, dias, km, cortesias, peso, avisar, modelo, linhas);
    }

    private static decimal MaiorDecimal(string chave, decimal? doDegrau, decimal? doVip, List<BeneficioEfetivo> linhas)
    {
        var a = doDegrau ?? 0m;
        var b = doVip ?? 0m;
        if (a <= 0m && b <= 0m) return 0m;

        var vence = a >= b ? a : b;
        linhas.Add(new BeneficioEfetivo(chave, Rotulos[chave], vence,
            a >= b ? FonteDeBeneficio.Degrau : FonteDeBeneficio.Vip));
        return vence;
    }

    private static int MaiorInt(string chave, int? doDegrau, int? doVip, List<BeneficioEfetivo> linhas)
    {
        var a = doDegrau ?? 0;
        var b = doVip ?? 0;
        if (a <= 0 && b <= 0) return 0;

        var vence = a >= b ? a : b;
        linhas.Add(new BeneficioEfetivo(chave, Rotulos[chave], vence,
            a >= b ? FonteDeBeneficio.Degrau : FonteDeBeneficio.Vip));
        return vence;
    }
}
