using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace MareAuto.Infrastructure.Services.Aws;

/// <summary>
/// Assinatura SigV4 da AWS feita à mão, compartilhada por S3 e SES.
///
/// <para>
/// <b>Por que não o AWS SDK.</b> A decisão é a mesma que o <c>S3FileStorage</c> já tomou e
/// escreveu: o SDK traria dezenas de pacotes para quatro operações de bucket — e o SES acrescenta
/// UMA (<c>SendEmail</c> da API v2). Trazer o SDK agora seria desfazer aquela escolha por causa de
/// um único POST.
/// </para>
///
/// <para>
/// <b>Por que isto existe como arquivo próprio.</b> A mecânica estava dentro do
/// <c>S3FileStorage</c>. Um segundo serviço assinando do mesmo jeito significaria duas cópias de
/// um algoritmo que erra em silêncio: assinatura errada não dá exceção de compilação, dá
/// <c>403 SignatureDoesNotMatch</c> em produção. Uma cópia só, e os dois serviços passam a
/// depender do mesmo teste.
/// </para>
///
/// <para>
/// O que varia entre os dois chamadores é só o <i>servico</i> do escopo (<c>s3</c> ou <c>ses</c>) —
/// e é por isso que ele é parâmetro, não constante.
/// </para>
/// </summary>
public static class AssinaturaSigV4
{
    public const string Algoritmo = "AWS4-HMAC-SHA256";

    /// <summary>SHA-256 do corpo vazio. Constante porque GET, HEAD e DELETE assinam sempre este.</summary>
    public const string CorpoVazioSha256 = "e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855";

    /// <summary>
    /// Os três cabeçalhos que esta casa assina. É o mínimo que a AWS aceita mais o
    /// <c>x-amz-content-sha256</c>, que o S3 exige — assinar o mesmo conjunto nos dois serviços
    /// mantém uma única requisição canônica para testar.
    /// </summary>
    public const string CabecalhosAssinados = "host;x-amz-content-sha256;x-amz-date";

    /// <summary>
    /// Assina a requisição pelo cabeçalho <c>Authorization</c> e põe <c>x-amz-date</c>,
    /// <c>x-amz-content-sha256</c> e <c>Host</c> no pedido.
    /// </summary>
    /// <param name="agora">
    /// Instante da assinatura. Existe para o teste poder fixar o relógio: com
    /// <c>DateTime.UtcNow</c> por dentro, a assinatura muda a cada segundo e não há valor conhecido
    /// para comparar.
    /// </param>
    public static void AssinarComCabecalho(HttpRequestMessage req, string corpoSha256, string servico,
        string regiao, string accessKey, string secretKey, DateTime? agora = null)
    {
        var uri = req.RequestUri ?? throw new ArgumentException("Requisição sem URL para assinar.", nameof(req));
        var instante = agora ?? DateTime.UtcNow;
        var carimbo = Carimbo(instante);
        var dia = Dia(instante);
        var escopo = Escopo(dia, regiao, servico);
        var host = uri.IsDefaultPort ? uri.Host : $"{uri.Host}:{uri.Port}";

        req.Headers.TryAddWithoutValidation("x-amz-content-sha256", corpoSha256);
        req.Headers.TryAddWithoutValidation("x-amz-date", carimbo);
        req.Headers.Host = host;

        // Query vazia na linha 3: nenhum chamador daqui assina parâmetros por cabeçalho (o S3 põe
        // tudo no caminho e o SES no corpo). Quem precisar de query assina pela URL, em GetUrl.
        var canonica = string.Join('\n',
            req.Method.Method,
            CaminhoCanonico(uri),
            string.Empty,
            $"host:{host}",
            $"x-amz-content-sha256:{corpoSha256}",
            $"x-amz-date:{carimbo}",
            string.Empty,
            CabecalhosAssinados,
            corpoSha256);

        var assinatura = Assinar(canonica, carimbo, escopo, dia, regiao, servico, secretKey);

        req.Headers.TryAddWithoutValidation("Authorization",
            $"{Algoritmo} Credential={accessKey}/{escopo}, SignedHeaders={CabecalhosAssinados}, Signature={assinatura}");
    }

    /// <summary>
    /// Fecha a conta: hash da requisição canônica, string a assinar e HMAC com a chave derivada.
    /// Público porque a URL pré-assinada do S3 monta a própria requisição canônica (payload não
    /// assinado, query assinada) e só reusa este fim.
    /// </summary>
    public static string Assinar(string requisicaoCanonica, string carimbo, string escopo, string dia,
        string regiao, string servico, string secretKey)
    {
        var paraAssinar = string.Join('\n', Algoritmo, carimbo, escopo,
            Sha256Hex(Encoding.UTF8.GetBytes(requisicaoCanonica)));
        return Hex(Hmac(ChaveDeAssinatura(secretKey, dia, regiao, servico), paraAssinar));
    }

    /// <summary>Carimbo de tempo do SigV4 (<c>yyyyMMddTHHmmssZ</c>), sempre em UTC.</summary>
    public static string Carimbo(DateTime instante) =>
        instante.ToString("yyyyMMddTHHmmssZ", CultureInfo.InvariantCulture);

    /// <summary>Dia do escopo (<c>yyyyMMdd</c>).</summary>
    public static string Dia(DateTime instante) =>
        instante.ToString("yyyyMMdd", CultureInfo.InvariantCulture);

    /// <summary>Escopo da credencial: <c>{dia}/{regiao}/{servico}/aws4_request</c>.</summary>
    public static string Escopo(string dia, string regiao, string servico) =>
        $"{dia}/{regiao}/{servico}/aws4_request";

    /// <summary>Cada segmento do caminho codificado individualmente (a barra não é escapada).</summary>
    public static string CaminhoCanonico(Uri uri) =>
        "/" + string.Join('/', uri.AbsolutePath.TrimStart('/').Split('/').Select(Uri.EscapeDataString));

    /// <summary>
    /// Chave derivada do SigV4: quatro HMACs em cadeia (dia → região → serviço → <c>aws4_request</c>).
    /// A secret key nunca assina direto, e é essa cadeia que amarra a assinatura a um dia, a uma
    /// região e a um serviço — trocar qualquer um invalida.
    /// </summary>
    public static byte[] ChaveDeAssinatura(string secretKey, string dia, string regiao, string servico)
    {
        var k = Hmac(Encoding.UTF8.GetBytes("AWS4" + secretKey), dia);
        k = Hmac(k, regiao);
        k = Hmac(k, servico);
        return Hmac(k, "aws4_request");
    }

    public static byte[] Hmac(byte[] chave, string dados) =>
        HMACSHA256.HashData(chave, Encoding.UTF8.GetBytes(dados));

    public static string Sha256Hex(byte[] dados) => Hex(SHA256.HashData(dados));

    public static string Hex(byte[] dados) => Convert.ToHexStringLower(dados);
}
