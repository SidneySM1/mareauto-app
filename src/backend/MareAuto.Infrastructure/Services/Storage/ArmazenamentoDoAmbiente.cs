using MareAuto.Domain.Abstractions;
using MareAuto.Infrastructure.Services.Aws;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;

namespace MareAuto.Infrastructure.Services.Storage;

/// <summary>
/// Escolhe o <see cref="IFileStorage"/> a partir do AMBIENTE. Um lugar só, e é este.
///
/// <para>
/// <b>Deixou de ser configuração de oficina.</b> Antes o endpoint, o bucket, a região e as duas
/// chaves eram perguntados num card da tela de Integrações e guardados em <c>integration_settings</c>
/// por tenant. O bucket é DA PLATAFORMA — o anexo de toda oficina vive nele, separado por prefixo
/// de tenant na chave —, e esperar que o dono de uma oficina mecânica crie bucket e usuário IAM é
/// garantir que o sistema fique sem foto nenhuma, sem erro visível, até alguém reclamar que a foto
/// não aparece. Mesma decisão e mesmo motivo da <see cref="ConfiguracaoDaAws"/>.
/// </para>
///
/// <para>
/// <b>Sem credencial o padrão é disco local</b>, e isso é um estado legítimo: é o que faz a máquina
/// do desenvolvedor e o primeiro arranque funcionarem sem conta na AWS. O que não pode é ser
/// silencioso — ver <see cref="AvisoDeArmazenamento"/>.
/// </para>
/// </summary>
public static class ArmazenamentoDoAmbiente
{
    /// <summary>
    /// S3 quando há credencial E bucket (<see cref="ConfiguracaoDaAws.S3Configurado"/>); disco local
    /// em qualquer outro caso.
    /// </summary>
    /// <remarks>
    /// A região e o endpoint saem da mesma configuração: o endpoint tem padrão derivado da região
    /// (<c>https://s3.{região}.amazonaws.com</c>) e continua configurável, porque o
    /// <see cref="S3FileStorage"/> fala com qualquer bucket compatível — é assim que um MinIO local
    /// entra sem conta na AWS.
    /// </remarks>
    public static IFileStorage Escolher(
        ConfiguracaoDaAws aws, IConfiguration cfg, IHttpClientFactory http, IHostEnvironment? env = null) =>
        aws.S3Configurado
            ? new S3FileStorage(http, aws.S3Endpoint, aws.S3Bucket!, aws.Region, aws.AccessKey!, aws.SecretKey!)
            : new LocalFileStorage(cfg, env);
}
