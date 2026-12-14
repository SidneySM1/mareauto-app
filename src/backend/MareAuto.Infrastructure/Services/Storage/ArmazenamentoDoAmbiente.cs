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
/// <b>Disco local é SÓ DESENVOLVIMENTO.</b> Em qualquer outro ambiente, faltar S3 passou a ser
/// falha de arranque, não degradação (13/12/2026, decisão do dono: "não existe modo sem S3").
/// </para>
///
/// <para>
/// Antes isto caía no disco do container em silêncio, e o silêncio era o problema: o volume é de
/// UMA máquina, sem backup automático, e um deploy com o env incompleto gravaria foto e vídeo lá
/// sem ninguém notar — até o dia de precisar de uma foto que não está mais em lugar nenhum. Pior
/// ainda, as fotos já no bucket somem da tela no mesmo instante, porque a chave passa a ser
/// procurada no disco. Recusar subir transforma um estrago mudo em um deploy vermelho.
/// </para>
/// </summary>
public static class ArmazenamentoDoAmbiente
{
    /// <summary>
    /// S3 quando há credencial E bucket (<see cref="ConfiguracaoDaAws.S3Configurado"/>). Sem eles,
    /// disco local em <c>Development</c> e <b>exceção em qualquer outro ambiente</b>.
    /// </summary>
    /// <remarks>
    /// A região e o endpoint saem da mesma configuração: o endpoint tem padrão derivado da região
    /// (<c>https://s3.{região}.amazonaws.com</c>) e continua configurável, porque o
    /// <see cref="S3FileStorage"/> fala com qualquer bucket compatível — é assim que um MinIO local
    /// entra sem conta na AWS.
    /// </remarks>
    /// <exception cref="InvalidOperationException">
    /// Fora de <c>Development</c>, quando falta credencial ou bucket.
    /// </exception>
    public static IFileStorage Escolher(
        ConfiguracaoDaAws aws, IConfiguration cfg, IHttpClientFactory http, IHostEnvironment? env = null)
    {
        if (aws.S3Configurado)
            return new S3FileStorage(http, aws.S3Endpoint, aws.S3Bucket!, aws.Region, aws.AccessKey!, aws.SecretKey!);

        if (ExigeS3(env)) throw new InvalidOperationException(Recusa(aws));

        return new LocalFileStorage(cfg, env);
    }

    /// <summary>
    /// Se este ambiente obriga S3. Só <c>Development</c> escapa — e `null` TAMBÉM obriga: ambiente
    /// indefinido é quase sempre um processo real mal configurado, e errar para o lado de recusar
    /// custa um arranque vermelho, enquanto errar para o outro custa os arquivos.
    /// </summary>
    public static bool ExigeS3(IHostEnvironment? env) => !(env?.IsDevelopment() ?? false);

    /// <summary>
    /// A mensagem da recusa. Separada e pública porque é ela que a pessoa vai ler às 7h da manhã com
    /// a API fora do ar: tem de dizer o que falta, onde se põe e como conferir — não "storage não
    /// configurado".
    /// </summary>
    public static string Recusa(ConfiguracaoDaAws aws)
    {
        var faltando = new List<string>();
        if (string.IsNullOrWhiteSpace(aws.AccessKey)) faltando.Add(ConfiguracaoDaAws.ChaveAccessKey);
        if (string.IsNullOrWhiteSpace(aws.SecretKey)) faltando.Add(ConfiguracaoDaAws.ChaveSecretKey);
        if (string.IsNullOrWhiteSpace(aws.S3Bucket)) faltando.Add(ConfiguracaoDaAws.ChaveS3Bucket);

        return "O armazenamento em S3 é obrigatório fora de Development e não está configurado. "
            + $"Falta: {string.Join(", ", faltando)}. "
            + "Esses valores vêm de `MAREAUTO_AWS_*` em `~/mareauto/.env` na EC2 e são mapeados para "
            + "`Aws__*` pelo compose do neohub. Confira com: "
            + "docker exec mareauto-api printenv | grep -i '^Aws__'  (tem de listar as seis). "
            + "Ver docs/DEPLOY.md §5. A API recusa subir de propósito: cair no disco do container "
            + "gravaria arquivo sem backup e esconderia os que já estão no bucket.";
    }
}
