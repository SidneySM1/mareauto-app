using MareAuto.Domain.Abstractions;
using MareAuto.Infrastructure.Services.Aws;
using MareAuto.Infrastructure.Services.Storage;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace MareAuto.Tests.Fundacao;

/// <summary>
/// A escolha do armazenamento vem do AMBIENTE, não de uma tela.
///
/// <para>
/// O teste existe porque os dois erros possíveis aqui são SILENCIOSOS. Cair no disco local quando se
/// queria o bucket não dá erro nenhum: o upload funciona, e o arquivo some no próximo contêiner
/// recriado sem volume. E subir o S3 com configuração pela metade (credencial sem bucket) daria um
/// S3 apontando para bucket vazio, que só falha no primeiro upload — em produção, no balcão.
/// </para>
/// </summary>
public class ArmazenamentoDoAmbienteTests
{
    private const string Bucket = "amzn-ma-auto";
    private const string Regiao = "sa-east-1";

    /// <summary>
    /// O mínimo para o <c>LocalFileStorage</c> nascer: ele exige segredo para assinar a URL de
    /// download, e sem isso o construtor estoura antes de qualquer decisão.
    /// </summary>
    private static readonly KeyValuePair<string, string?>[] Base =
    [
        new("Encryption:Key", "chave-de-teste-com-tamanho-suficiente-123456"),
        new("Storage:Root", Path.Combine(Path.GetTempPath(), "mare-auto-testes-storage")),
    ];

    /// <summary>
    /// AMBIENTE DE DESENVOLVIMENTO, explícito — e isto mudou em 13/12/2026.
    ///
    /// <para>
    /// Estes testes exercitam o caminho do DISCO LOCAL, que a partir de agora só existe em
    /// <c>Development</c>: fora dele, faltar S3 virou falha de arranque, não degradação (decisão do
    /// dono: "não existe modo sem S3"). Antes o parâmetro era omitido e o padrão `null` caía no
    /// disco; hoje `null` RECUSA, porque ambiente indefinido é quase sempre processo real mal
    /// configurado. A recusa tem suíte própria em <c>ArmazenamentoObrigatorioTests</c>.
    /// </para>
    /// </summary>
    private sealed class Desenvolvimento : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = "Development";
        public string ApplicationName { get; set; } = "MareAuto.Tests";
        public string ContentRootPath { get; set; } = Path.GetTempPath();
        public Microsoft.Extensions.FileProviders.IFileProvider ContentRootFileProvider { get; set; } = null!;
    }

    private static IFileStorage Escolher(params KeyValuePair<string, string?>[] ambiente)
    {
        var cfg = new ConfigurationBuilder().AddInMemoryCollection([.. Base, .. ambiente]).Build();
        return ArmazenamentoDoAmbiente.Escolher(new ConfiguracaoDaAws(cfg), cfg, new FabricaDeClientesVazia(), new Desenvolvimento());
    }

    private static KeyValuePair<string, string?>[] Credencial =>
    [
        new(ConfiguracaoDaAws.ChaveAccessKey, "AKIAEXEMPLO"),
        new(ConfiguracaoDaAws.ChaveSecretKey, "segredo-de-teste"),
    ];

    [Fact]
    public void Sem_credencial_fica_no_disco_local()
    {
        var storage = Escolher();

        Assert.IsType<LocalFileStorage>(storage);
        Assert.Equal("Local", storage.Provider);
    }

    [Fact]
    public void Com_credencial_e_bucket_vai_para_o_S3()
    {
        var storage = Escolher([.. Credencial, new(ConfiguracaoDaAws.ChaveS3Bucket, Bucket)]);

        Assert.IsType<S3FileStorage>(storage);
        Assert.Equal("S3", storage.Provider);
    }

    /// <summary>
    /// O bucket e a região do dono chegam até a URL assinada. É o fio inteiro: variável de ambiente
    /// → <see cref="ConfiguracaoDaAws"/> → <see cref="S3FileStorage"/> → URL que o cliente abre.
    /// O endpoint não foi informado de propósito: ele tem de sair da região.
    /// </summary>
    [Fact]
    public void A_url_assinada_aponta_para_o_bucket_e_a_regiao_do_ambiente()
    {
        var storage = Escolher([
            .. Credencial,
            new(ConfiguracaoDaAws.ChaveS3Bucket, Bucket),
            new(ConfiguracaoDaAws.ChaveRegion, Regiao),
        ]);

        var url = storage.GetUrl("tenants/0199a1b2c3d47e5f8a9b0c1d2e3f4a5b/os/2026/12/foto.jpg");

        Assert.StartsWith($"https://s3.{Regiao}.amazonaws.com/{Bucket}/", url, StringComparison.Ordinal);
        Assert.Contains($"%2F{Regiao}%2Fs3%2Faws4_request", url, StringComparison.Ordinal);
    }

    /// <summary>
    /// Configuração pela metade NÃO vira S3. Credencial sem bucket é o caso real: alguém põe as
    /// chaves no deploy e esquece o nome do bucket. Melhor disco local com aviso no arranque do que
    /// um S3 que só falha no primeiro upload.
    /// </summary>
    [Fact]
    public void Credencial_sem_bucket_continua_no_disco_local() =>
        Assert.IsType<LocalFileStorage>(Escolher(Credencial));

    [Fact]
    public void Bucket_sem_credencial_continua_no_disco_local() =>
        Assert.IsType<LocalFileStorage>(Escolher([new(ConfiguracaoDaAws.ChaveS3Bucket, Bucket)]));

    /// <summary>Espaço em branco não é configuração: a <c>ConfiguracaoDaAws</c> trata vazio como ausente.</summary>
    [Fact]
    public void Credencial_em_branco_nao_conta() =>
        Assert.IsType<LocalFileStorage>(Escolher([
            new(ConfiguracaoDaAws.ChaveAccessKey, "   "),
            new(ConfiguracaoDaAws.ChaveSecretKey, ""),
            new(ConfiguracaoDaAws.ChaveS3Bucket, Bucket),
        ]));

    /// <summary>
    /// Endpoint informado vence o derivado da região — é como a máquina do desenvolvedor aponta para
    /// um MinIO local sem conta na AWS.
    /// </summary>
    [Fact]
    public void Endpoint_informado_substitui_o_da_aws()
    {
        var storage = Escolher([
            .. Credencial,
            new(ConfiguracaoDaAws.ChaveS3Bucket, Bucket),
            new(ConfiguracaoDaAws.ChaveS3Endpoint, "http://localhost:9000"),
        ]);

        Assert.StartsWith($"http://localhost:9000/{Bucket}/", storage.GetUrl("brand-logos/fiat.svg"), StringComparison.Ordinal);
    }

    // ───────────────────────── O aviso no arranque ─────────────────────────

    /// <summary>
    /// No disco local o arranque tem de AVISAR, não informar: é o modo em que o arquivo desaparece
    /// se o contêiner for recriado sem volume, e sem erro nenhum depois. A mensagem diz onde está a
    /// raiz e quais variáveis preencher para usar o bucket.
    /// </summary>
    [Fact]
    public async Task O_disco_local_sai_no_arranque_como_aviso()
    {
        var (nivel, mensagem) = await Avisar();

        Assert.Equal(LogLevel.Warning, nivel);
        Assert.Contains("DISCO LOCAL", mensagem, StringComparison.Ordinal);
        Assert.Contains("volume", mensagem, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("Aws__S3Bucket", mensagem, StringComparison.Ordinal);
    }

    /// <summary>Com S3, o arranque diz em QUAL bucket e em qual região os arquivos estão caindo.</summary>
    [Fact]
    public async Task O_s3_sai_no_arranque_com_bucket_e_regiao()
    {
        var (nivel, mensagem) = await Avisar([
            .. Credencial,
            new(ConfiguracaoDaAws.ChaveS3Bucket, Bucket),
            new(ConfiguracaoDaAws.ChaveRegion, Regiao),
        ]);

        Assert.Equal(LogLevel.Information, nivel);
        Assert.Contains(Bucket, mensagem, StringComparison.Ordinal);
        Assert.Contains(Regiao, mensagem, StringComparison.Ordinal);
    }

    private static async Task<(LogLevel Nivel, string Mensagem)> Avisar(params KeyValuePair<string, string?>[] ambiente)
    {
        var cfg = new ConfigurationBuilder().AddInMemoryCollection([.. Base, .. ambiente]).Build();
        var aws = new ConfiguracaoDaAws(cfg);
        var log = new LogDeMentira();

        await new AvisoDeArmazenamento(ArmazenamentoDoAmbiente.Escolher(aws, cfg, new FabricaDeClientesVazia(), new Desenvolvimento()), aws, log)
            .StartAsync(CancellationToken.None);

        return (log.Primeiro.Nivel, log.Primeiro.Mensagem);
    }

    /// <summary>Nenhuma requisição sai nestes testes; a fábrica existe só para o construtor.</summary>
    private sealed class FabricaDeClientesVazia : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new();
    }

    /// <summary>Guarda o que foi registrado, já com os parâmetros substituídos.</summary>
    private sealed class LogDeMentira : ILogger<AvisoDeArmazenamento>
    {
        private readonly List<(LogLevel Nivel, string Mensagem)> _linhas = [];

        public (LogLevel Nivel, string Mensagem) Primeiro => _linhas[0];

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter) =>
            _linhas.Add((logLevel, formatter(state, exception)));
    }
}
