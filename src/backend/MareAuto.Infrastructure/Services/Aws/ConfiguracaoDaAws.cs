using Microsoft.Extensions.Configuration;

namespace MareAuto.Infrastructure.Services.Aws;

/// <summary>
/// Credenciais da AWS lidas do AMBIENTE — seção <c>Aws</c> do <c>IConfiguration</c>, portanto
/// <c>Aws__AccessKey</c>, <c>Aws__SecretKey</c>… nas variáveis do contêiner.
///
/// <para>
/// <b>Um bloco só para S3 e SES, de propósito.</b> É o mesmo usuário IAM, com uma política que
/// cobre o bucket e o envio de e-mail — o arranjo que o Koryum já usa (<c>AWS__AccessKey</c>,
/// <c>AWS__S3Bucket</c>, <c>AWS__SesFrom</c>). Dois blocos separados dariam a impressão de duas
/// contas e convidariam a configurar uma e esquecer a outra.
/// </para>
///
/// <para>
/// <b>Por que não é integração por tenant.</b> O bucket e o domínio verificado no SES são
/// <b>da plataforma</b>, não da oficina: o anexo de toda oficina vive no mesmo bucket, separado
/// por prefixo de tenant na chave (<c>IFileStorage.NovaChave</c>), e o remetente é o domínio de
/// quem hospeda o sistema. Pedir isso numa tela significaria pedir a uma oficina mecânica que
/// criasse bucket, usuário IAM e registro DNS de verificação — e enquanto não fizesse, o sistema
/// perderia foto e não mandaria convite. Mesma decisão da Meta, pelo mesmo motivo
/// (ver <c>ConfiguracaoDaMeta</c>).
/// </para>
///
/// <para>
/// Como é da plataforma, <b>esta classe não recebe <c>tenantId</c></b> e é registrada como
/// <c>Singleton</c>: a resposta é a mesma para qualquer requisição, e não há nada a decifrar.
/// </para>
///
/// <para>
/// <b>Vazio é um estado legítimo, e é o padrão.</b> Sem chave, o armazenamento cai no disco local
/// (<c>LocalFileStorage</c>) e o e-mail volta a registrar o link no log. É o que faz a máquina do
/// desenvolvedor e o primeiro arranque funcionarem sem conta na AWS — e o que impede uma subida
/// mal configurada de ficar sem foto E sem aviso.
/// </para>
/// </summary>
public sealed class ConfiguracaoDaAws
{
    /// <summary>Seção do <c>IConfiguration</c> (<c>Aws__*</c> por variável de ambiente).</summary>
    public const string Secao = "Aws";

    /// <summary>Região usada quando o ambiente não diz nada. São Paulo, como o resto da infra.</summary>
    public const string RegiaoPadrao = "sa-east-1";

    // Os nomes ficam em constante porque são contrato com o compose e com o `.env`: quem renomear
    // aqui tem de renomear lá, e a mensagem de erro cita este nome.
    public const string ChaveAccessKey = Secao + ":AccessKey";
    public const string ChaveSecretKey = Secao + ":SecretKey";
    public const string ChaveRegion = Secao + ":Region";
    public const string ChaveS3Bucket = Secao + ":S3Bucket";
    public const string ChaveS3Endpoint = Secao + ":S3Endpoint";
    public const string ChaveSesFrom = Secao + ":SesFrom";

    public ConfiguracaoDaAws(IConfiguration cfg)
    {
        AccessKey = Valor(cfg, ChaveAccessKey);
        SecretKey = Valor(cfg, ChaveSecretKey);
        Region = Valor(cfg, ChaveRegion) ?? RegiaoPadrao;
        S3Bucket = Valor(cfg, ChaveS3Bucket);
        S3Endpoint = Valor(cfg, ChaveS3Endpoint) ?? $"https://s3.{Region}.amazonaws.com";
        SesFrom = Valor(cfg, ChaveSesFrom);
    }

    /// <summary>Access key do usuário IAM. Sem ela, nada de AWS é usado.</summary>
    public string? AccessKey { get; }

    /// <summary>Secret key do mesmo usuário.</summary>
    public string? SecretKey { get; }

    /// <summary>Região de S3 e SES. Uma só: o bucket e o domínio verificado vivem juntos.</summary>
    public string Region { get; }

    /// <summary>Bucket dos anexos, fotos e PDFs. Vazio = disco local.</summary>
    public string? S3Bucket { get; }

    /// <summary>
    /// Endpoint do S3. Tem padrão derivado da região, mas continua configurável porque o
    /// <c>S3FileStorage</c> fala com qualquer bucket compatível (MinIO, R2, B2) — e é assim que a
    /// máquina do desenvolvedor aponta para um MinIO local sem conta na AWS.
    /// </summary>
    public string S3Endpoint { get; }

    /// <summary>
    /// Remetente dos e-mails, no formato <c>Nome &lt;caixa@dominio&gt;</c>. O domínio precisa estar
    /// VERIFICADO no SES daquela região, senão todo envio volta em erro — e o erro do SES fala de
    /// identidade, não de domínio, que é o que torna isto difícil de diagnosticar.
    /// </summary>
    public string? SesFrom { get; }

    /// <summary>Tem credencial para falar com a AWS. Não diz nada sobre bucket ou remetente.</summary>
    public bool TemCredencial => AccessKey is not null && SecretKey is not null;

    /// <summary>Dá para guardar arquivo no S3: credencial e bucket. Senão, disco local.</summary>
    public bool S3Configurado => TemCredencial && S3Bucket is not null;

    /// <summary>Dá para mandar e-mail pelo SES: credencial e remetente. Senão, link no log.</summary>
    public bool SesConfigurado => TemCredencial && SesFrom is not null;

    private static string? Valor(IConfiguration cfg, string chave)
    {
        var valor = cfg[chave];
        return string.IsNullOrWhiteSpace(valor) ? null : valor.Trim();
    }
}
