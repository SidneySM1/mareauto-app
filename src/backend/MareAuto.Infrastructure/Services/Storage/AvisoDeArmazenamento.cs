using MareAuto.Domain.Abstractions;
using MareAuto.Infrastructure.Services.Aws;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace MareAuto.Infrastructure.Services.Storage;

/// <summary>
/// Diz no ARRANQUE qual armazenamento está em uso.
///
/// <para>
/// <b>Por que um serviço hospedado e não um log dentro da fábrica.</b> O <see cref="IFileStorage"/>
/// é singleton com fábrica, e fábrica de singleton só roda quando alguém RESOLVE o serviço — o
/// primeiro upload, que pode ser dias depois da subida. O log sairia no meio da madrugada, num
/// request qualquer, longe do arranque onde quem subiu está olhando. Hospedado, roda no
/// <c>StartAsync</c> e força a resolução ali.
/// </para>
///
/// <para>
/// <b>Por que isso merece um aviso e não uma linha discreta.</b> No disco local o arquivo vive no
/// volume do contêiner. Recriar o contêiner sem volume apaga TODA foto de check-in, assinatura de
/// entrega e PDF de orçamento — e nada reclama: a linha no banco continua lá, com a chave apontando
/// para um arquivo que não existe mais. Descobrir isso depois que a foto sumiu é tarde; a foto do
/// check-in é a defesa da oficina quando o cliente diz que o risco não estava lá.
/// </para>
/// </summary>
public sealed class AvisoDeArmazenamento : IHostedService
{
    private readonly IFileStorage _storage;
    private readonly ConfiguracaoDaAws _aws;
    private readonly ILogger<AvisoDeArmazenamento> _log;

    public AvisoDeArmazenamento(IFileStorage storage, ConfiguracaoDaAws aws, ILogger<AvisoDeArmazenamento> log)
    {
        _storage = storage;
        _aws = aws;
        _log = log;
    }

    public Task StartAsync(CancellationToken cancellationToken)
    {
        if (_storage is S3FileStorage)
        {
            _log.LogInformation(
                "Armazenamento de arquivos: S3 — bucket {Bucket}, região {Regiao}, endpoint {Endpoint}. "
                + "Fotos, anexos, assinaturas e PDFs vão para lá, com prefixo tenants/{{tenantId}}/ por oficina.",
                _aws.S3Bucket, _aws.Region, _aws.S3Endpoint);

            return Task.CompletedTask;
        }

        // Aviso, não informação: é o modo em que o arquivo pode desaparecer.
        var raiz = _storage is LocalFileStorage local ? local.Raiz : "(desconhecida)";
        _log.LogWarning(
            "Armazenamento de arquivos: DISCO LOCAL em {Raiz}. TODO arquivo gravado aqui (foto de check-in, "
            + "assinatura de entrega, PDF de orçamento) SOME se o contêiner for recriado sem volume nesse caminho — "
            + "e o sistema não reclama: a linha no banco fica apontando para arquivo que não existe mais. "
            + "Para usar o bucket da plataforma, defina {ChaveAccessKey}, {ChaveSecretKey} e {ChaveS3Bucket} "
            + "(por variável de ambiente: Aws__AccessKey, Aws__SecretKey, Aws__S3Bucket).",
            raiz, ConfiguracaoDaAws.ChaveAccessKey, ConfiguracaoDaAws.ChaveSecretKey, ConfiguracaoDaAws.ChaveS3Bucket);

        // Credencial sem bucket é quase sempre erro de digitação no deploy, não escolha: a pessoa
        // configurou a AWS e acha que o arquivo está no bucket.
        if (_aws.TemCredencial && _aws.S3Bucket is null)
            _log.LogWarning(
                "A credencial da AWS está configurada, mas {ChaveS3Bucket} está vazio — por isso o armazenamento "
                + "caiu no disco local. Se a intenção era usar o bucket, preencha Aws__S3Bucket.",
                ConfiguracaoDaAws.ChaveS3Bucket);

        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
