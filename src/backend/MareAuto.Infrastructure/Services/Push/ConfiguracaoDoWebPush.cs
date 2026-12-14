using System.Security.Cryptography;
using MareAuto.Infrastructure.Services.Security;
using Microsoft.Extensions.Configuration;

namespace MareAuto.Infrastructure.Services.Push;

/// <summary>
/// Chaves VAPID lidas do AMBIENTE — seção <c>WebPush</c> do <c>IConfiguration</c>, portanto
/// <c>WebPush__PublicKey</c>, <c>WebPush__PrivateKey</c>, <c>WebPush__Subject</c> nas variáveis do
/// contêiner. Mesmo arranjo de <c>ConfiguracaoDaAws</c> e <c>ConfiguracaoDaMeta</c>, e pelo mesmo
/// motivo: nenhum segredo entra no código nem no commit.
///
/// <para>
/// <b>Por que é da PLATAFORMA e não integração por tenant.</b> O par VAPID identifica quem ENVIA o
/// push para o serviço do navegador (FCM, Mozilla, Windows Push), não a oficina. Trocar o par por
/// tenant invalidaria toda inscrição já feita naquele tenant no dia em que alguém mexesse na tela, e
/// pedir a uma oficina mecânica que gerasse um par de chaves ECDSA P-256 não é pedido que se faça.
/// Por isso não recebe <c>tenantId</c> e é registrada como <c>Singleton</c>.
/// </para>
///
/// <para>
/// <b>Vazio é um estado legítimo, e é o padrão.</b> Sem par configurado, <see cref="Configurado"/> é
/// <c>false</c>, o <c>PushWorker</c> nem sai do lugar e o endpoint de inscrição recusa com um texto
/// que explica — o sino in-app continua funcionando exatamente como antes. O sistema NÃO finge que
/// mandou push.
/// </para>
///
/// <para>
/// <b>Chave malformada é tratada como ausente, mas com o motivo escrito</b> (<see cref="Problema"/>).
/// Uma chave VAPID errada só daria sinal lá na frente, num <c>401</c> do FCM dentro do worker, com
/// mensagem de serviço de terceiro. Conferir o formato no arranque é o que transforma isso num
/// recado legível para quem configurou.
/// </para>
/// </summary>
public sealed class ConfiguracaoDoWebPush
{
    /// <summary>Seção do <c>IConfiguration</c> (<c>WebPush__*</c> por variável de ambiente).</summary>
    public const string Secao = "WebPush";

    // Em constante porque são contrato com o compose e com o `.env`: quem renomear aqui renomeia lá.
    public const string ChavePublicaCfg = Secao + ":PublicKey";
    public const string ChavePrivadaCfg = Secao + ":PrivateKey";
    public const string ChaveSubjectCfg = Secao + ":Subject";

    /// <summary>Ponto P-256 não comprimido: <c>0x04</c> + X(32) + Y(32).</summary>
    public const int TamanhoDaChavePublica = 65;

    /// <summary>O escalar privado de P-256.</summary>
    public const int TamanhoDaChavePrivada = 32;

    public ConfiguracaoDoWebPush(IConfiguration cfg)
    {
        ChavePublica = Valor(cfg, ChavePublicaCfg);
        ChavePrivada = Valor(cfg, ChavePrivadaCfg);
        // `mailto:` é o que todo serviço de push aceita; o padrão existe para a chave do ambiente
        // poder ficar só com o par e ainda assim o cabeçalho VAPID sair válido.
        Subject = Valor(cfg, ChaveSubjectCfg) ?? "mailto:suporte@mareauto.site";
        Problema = Conferir(ChavePublica, ChavePrivada, Subject);
    }

    /// <summary>Chave pública VAPID em base64url (é ela que o navegador recebe em `applicationServerKey`).</summary>
    public string? ChavePublica { get; }

    /// <summary>Chave privada VAPID em base64url (32 bytes). NUNCA sai da API.</summary>
    public string? ChavePrivada { get; }

    /// <summary>Contato do remetente: <c>mailto:</c> ou <c>https:</c>, exigido pelo VAPID.</summary>
    public string Subject { get; }

    /// <summary>Por que a configuração não serve; <c>null</c> quando serve (ou quando está vazia).</summary>
    public string? Problema { get; }

    /// <summary>Dá para assinar e mandar push. Senão, só o sino.</summary>
    public bool Configurado => ChavePublica is not null && ChavePrivada is not null && Problema is null;

    /// <summary>
    /// O par como <c>ECParameters</c>, pronto para o <c>ECDsa</c> do JWT. Lança se não estiver
    /// configurado — quem chama já conferiu <see cref="Configurado"/>.
    /// </summary>
    public ECParameters Par()
    {
        if (!Configurado) throw new InvalidOperationException("WebPush sem chaves VAPID válidas no ambiente.");

        var publica = Base64Url.Decode(ChavePublica!);
        return new ECParameters
        {
            Curve = ECCurve.NamedCurves.nistP256,
            Q = new ECPoint { X = publica[1..33], Y = publica[33..65] },
            D = Base64Url.Decode(ChavePrivada!),
        };
    }

    /// <summary>
    /// Confere FORMATO, não validade criptográfica: tamanho e prefixo das chaves e esquema do
    /// subject. Pura e pública para o teste cobrir cada recusa sem montar um <c>IConfiguration</c>.
    /// </summary>
    public static string? Conferir(string? publica, string? privada, string? subject)
    {
        // Vazio é o padrão, não é erro: nada configurado = push desligado, e isso é legítimo.
        if (publica is null && privada is null) return null;

        if (publica is null) return $"{ChavePublicaCfg} não foi configurada (a privada veio sozinha).";
        if (privada is null) return $"{ChavePrivadaCfg} não foi configurada (a pública veio sozinha).";

        if (!Base64Url.TryDecode(publica, out var bytesPublica))
            return $"{ChavePublicaCfg} não é base64url.";
        if (bytesPublica.Length != TamanhoDaChavePublica || bytesPublica[0] != 0x04)
            return $"{ChavePublicaCfg} precisa ter {TamanhoDaChavePublica} bytes começando em 0x04 (ponto P-256 não comprimido); veio com {bytesPublica.Length}.";

        if (!Base64Url.TryDecode(privada, out var bytesPrivada))
            return $"{ChavePrivadaCfg} não é base64url.";
        if (bytesPrivada.Length != TamanhoDaChavePrivada)
            return $"{ChavePrivadaCfg} precisa ter {TamanhoDaChavePrivada} bytes; veio com {bytesPrivada.Length}.";

        if (string.IsNullOrWhiteSpace(subject) || (!subject.StartsWith("mailto:", StringComparison.OrdinalIgnoreCase)
                                                   && !subject.StartsWith("https://", StringComparison.OrdinalIgnoreCase)))
            return $"{ChaveSubjectCfg} precisa ser um mailto: ou https:.";

        return null;
    }

    private static string? Valor(IConfiguration cfg, string chave)
    {
        var valor = cfg[chave];
        return string.IsNullOrWhiteSpace(valor) ? null : valor.Trim();
    }
}
