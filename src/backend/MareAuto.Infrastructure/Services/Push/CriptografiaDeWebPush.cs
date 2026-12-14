using System.Buffers.Binary;
using System.Security.Cryptography;
using MareAuto.Infrastructure.Services.Security;

namespace MareAuto.Infrastructure.Services.Push;

/// <summary>
/// Criptografia do corpo do push: <c>aes128gcm</c> (RFC 8188) com a derivação de chave do Web Push
/// (RFC 8291). O serviço de push do navegador é um intermediário que NÃO pode ler a mensagem — e é
/// por isso que isto existe: o título e o corpo do aviso ("Fiesta ABC-1D23 pronto para entrega")
/// saem daqui cifrados com a chave que só aquele aparelho tem.
///
/// <para>
/// <b>Por que à mão e não um pacote de Web Push.</b> O que falta no .NET para fazer isto são três
/// coisas, e as três já vêm na BCL: ECDH P-256 (<c>ECDiffieHellman.DeriveRawSecretAgreement</c>),
/// HKDF-SHA256 (<c>HKDF.DeriveKey</c>) e AES-128-GCM (<c>AesGcm</c>). O arquivo inteiro cabe em uma
/// tela e é coberto por teste com o vetor da própria RFC. Uma dependência a mais custaria
/// atualização, auditoria de licença e superfície de CVE para não escrever estas 40 linhas.
/// </para>
///
/// <para>
/// Formato do corpo (RFC 8188 §2.1), que é exatamente o que vai no <c>POST</c>:
/// <c>sal(16) ‖ rs(4, big-endian) ‖ tamanho do keyid(1) ‖ chave pública efêmera(65) ‖ cifra</c>,
/// onde a cifra é <c>AES-128-GCM(texto ‖ 0x02)</c> — o <c>0x02</c> é o delimitador de ÚLTIMO
/// registro. Um único registro: a carga do push tem algumas centenas de bytes e nenhum serviço
/// aceita mais que 4 KB, então partir em vários registros seria complexidade sem uso.
/// </para>
/// </summary>
public static class CriptografiaDeWebPush
{
    public const int TamanhoDoSal = 16;

    /// <summary>Tamanho de registro anunciado no cabeçalho. 4096 é o teto que os serviços aceitam.</summary>
    public const int TamanhoDoRegistro = 4096;

    /// <summary>Tag do GCM (16) + delimitador de último registro (1).</summary>
    private const int Sobrecarga = 17;

    /// <summary>Quanto de texto claro cabe num registro.</summary>
    public const int MaximoDeConteudo = TamanhoDoRegistro - Sobrecarga;

    /// <summary>Ponto P-256 não comprimido: <c>0x04</c> + X(32) + Y(32).</summary>
    public const int TamanhoDaChavePublica = 65;

    /// <summary>Cifra com sal e chave efêmera NOVOS — o caminho de produção.</summary>
    public static byte[] Cifrar(ReadOnlySpan<byte> conteudo, string p256dhBase64Url, string authBase64Url)
    {
        using var efemero = ECDiffieHellman.Create(ECCurve.NamedCurves.nistP256);
        return Cifrar(conteudo, Base64Url.Decode(p256dhBase64Url), Base64Url.Decode(authBase64Url),
            RandomNumberGenerator.GetBytes(TamanhoDoSal), efemero);
    }

    /// <summary>
    /// Cifra com sal e chave efêmera DADOS. Existe para o teste poder reproduzir o vetor da
    /// RFC 8291 §5 — sem poder fixar os dois, o resultado é diferente a cada execução e o único
    /// teste possível seria decifrar com o mesmo código que cifrou, que não prova nada sobre a
    /// interoperabilidade com o navegador.
    /// </summary>
    public static byte[] Cifrar(ReadOnlySpan<byte> conteudo, byte[] chaveDoNavegador, byte[] segredoDoNavegador,
        byte[] sal, ECDiffieHellman efemero)
    {
        ArgumentOutOfRangeException.ThrowIfGreaterThan(conteudo.Length, MaximoDeConteudo, nameof(conteudo));
        if (chaveDoNavegador.Length != TamanhoDaChavePublica || chaveDoNavegador[0] != 0x04)
            throw new ArgumentException($"p256dh precisa ter {TamanhoDaChavePublica} bytes começando em 0x04.", nameof(chaveDoNavegador));
        if (sal.Length != TamanhoDoSal)
            throw new ArgumentException($"O sal precisa ter {TamanhoDoSal} bytes.", nameof(sal));

        var publicaDoRemetente = PontoNaoComprimido(efemero.ExportParameters(false).Q);

        // `DeriveRawSecretAgreement` devolve a coordenada X do ponto compartilhado SEM passar por
        // KDF nenhum — que é precisamente o que a RFC 8291 pede como IKM do primeiro HKDF. Os outros
        // `Derive*` da BCL já aplicam hash ou HKDF por conta própria e dariam outro valor.
        using var doNavegador = ImportarPublica(chaveDoNavegador);
        var segredoCompartilhado = efemero.DeriveRawSecretAgreement(doNavegador.PublicKey);

        // RFC 8291 §3.3: o `info` amarra as DUAS chaves públicas, nesta ordem (navegador, remetente).
        // Trocar a ordem gera uma chave que o navegador não reproduz, e o sintoma é um push aceito
        // pelo serviço que simplesmente não aparece no aparelho — sem erro em lugar nenhum.
        var info = Juntar("WebPush: info\0"u8, chaveDoNavegador, publicaDoRemetente);
        var ikm = HKDF.DeriveKey(HashAlgorithmName.SHA256, segredoCompartilhado, 32, segredoDoNavegador, info);

        var chave = HKDF.DeriveKey(HashAlgorithmName.SHA256, ikm, 16, sal, "Content-Encoding: aes128gcm\0"u8.ToArray());
        var nonce = HKDF.DeriveKey(HashAlgorithmName.SHA256, ikm, 12, sal, "Content-Encoding: nonce\0"u8.ToArray());

        var registro = new byte[conteudo.Length + 1];
        conteudo.CopyTo(registro);
        registro[^1] = 0x02; // delimitador de último registro (RFC 8188 §2)

        var cifra = new byte[registro.Length];
        var tag = new byte[16];
        using (var gcm = new AesGcm(chave, tag.Length))
            gcm.Encrypt(nonce, registro, cifra, tag);

        var corpo = new byte[TamanhoDoSal + 4 + 1 + publicaDoRemetente.Length + cifra.Length + tag.Length];
        var destino = corpo.AsSpan();
        sal.CopyTo(destino);
        BinaryPrimitives.WriteUInt32BigEndian(destino[TamanhoDoSal..], TamanhoDoRegistro);
        destino[TamanhoDoSal + 4] = (byte)publicaDoRemetente.Length;
        publicaDoRemetente.CopyTo(destino[(TamanhoDoSal + 5)..]);
        cifra.CopyTo(destino[(TamanhoDoSal + 5 + publicaDoRemetente.Length)..]);
        tag.CopyTo(destino[(TamanhoDoSal + 5 + publicaDoRemetente.Length + cifra.Length)..]);
        return corpo;
    }

    /// <summary>
    /// Monta um <c>ECDiffieHellman</c> com a chave privada dada — usado pelo teste para reproduzir o
    /// remetente do vetor da RFC.
    /// </summary>
    public static ECDiffieHellman Efemero(byte[] publica, byte[] privada) =>
        ECDiffieHellman.Create(new ECParameters
        {
            Curve = ECCurve.NamedCurves.nistP256,
            Q = new ECPoint { X = publica[1..33], Y = publica[33..65] },
            D = privada,
        });

    /// <summary>
    /// Devolve o DONO da chave, não a chave: um <c>ECDiffieHellmanPublicKey</c> obtido de um objeto
    /// já descartado é terreno de comportamento específico de plataforma, e o jeito de não depender
    /// disso é o chamador segurar o dono vivo até terminar a derivação.
    /// </summary>
    private static ECDiffieHellman ImportarPublica(byte[] ponto) =>
        ECDiffieHellman.Create(new ECParameters
        {
            Curve = ECCurve.NamedCurves.nistP256,
            Q = new ECPoint { X = ponto[1..33], Y = ponto[33..65] },
        });

    private static byte[] PontoNaoComprimido(ECPoint q)
    {
        var bytes = new byte[TamanhoDaChavePublica];
        bytes[0] = 0x04;
        q.X!.CopyTo(bytes, 1);
        q.Y!.CopyTo(bytes, 33);
        return bytes;
    }

    private static byte[] Juntar(ReadOnlySpan<byte> a, ReadOnlySpan<byte> b, ReadOnlySpan<byte> c)
    {
        var saida = new byte[a.Length + b.Length + c.Length];
        a.CopyTo(saida);
        b.CopyTo(saida.AsSpan(a.Length));
        c.CopyTo(saida.AsSpan(a.Length + b.Length));
        return saida;
    }
}
