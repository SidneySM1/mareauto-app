using System.Security.Cryptography;
using System.Text;
using MareAuto.Domain.Abstractions;
using Microsoft.Extensions.Configuration;

namespace MareAuto.Infrastructure.Services.Security;

/// <summary>
/// <see cref="IEncryptionService"/> com AES-256-GCM (nonce de 12 bytes por valor, tag de 16).
/// Chave derivada por HKDF-SHA256 de <c>Encryption:Key</c>, que precisa ter ≥ 32 caracteres —
/// o arranque falha com mensagem clara sem ela (FUN-09). Rotação: <c>Encryption:PreviousKey</c>
/// é tentada no Decrypt quando a atual não abre; recifrar com a nova é tarefa do comando <c>recrypt</c>.
/// Formato gravado: <c>v1.</c> + base64url(nonce ‖ tag ‖ cifra). INTEGRACOES §11 cita CBC; GCM
/// foi a escolha da tarefa por autenticar o conteúdo (detecta adulteração).
/// </summary>
public sealed class EncryptionService : IEncryptionService
{
    private const string Prefixo = "v1.";
    private const int NonceBytes = 12;
    private const int TagBytes = 16;

    private readonly byte[] _chave;
    private readonly byte[]? _chaveAnterior;

    public EncryptionService(IConfiguration cfg)
        : this(cfg["Encryption:Key"], cfg["Encryption:PreviousKey"]) { }

    public EncryptionService(string? chave, string? chaveAnterior = null)
    {
        if (string.IsNullOrWhiteSpace(chave) || chave.Length < 32)
            throw new InvalidOperationException(
                "Encryption:Key ausente ou com menos de 32 caracteres. Defina uma chave longa em appsettings ou na variável Encryption__Key.");
        _chave = Derivar(chave);
        _chaveAnterior = string.IsNullOrWhiteSpace(chaveAnterior) ? null : Derivar(chaveAnterior);
    }

    public string Encrypt(string plainText)
    {
        ArgumentNullException.ThrowIfNull(plainText);
        var nonce = RandomNumberGenerator.GetBytes(NonceBytes);
        var plano = Encoding.UTF8.GetBytes(plainText);
        var cifra = new byte[plano.Length];
        var tag = new byte[TagBytes];

        using var aes = new AesGcm(_chave, TagBytes);
        aes.Encrypt(nonce, plano, cifra, tag);

        var saida = new byte[NonceBytes + TagBytes + cifra.Length];
        nonce.CopyTo(saida, 0);
        tag.CopyTo(saida, NonceBytes);
        cifra.CopyTo(saida, NonceBytes + TagBytes);
        return Prefixo + Base64Url.Encode(saida);
    }

    public string Decrypt(string cipherText)
    {
        if (TryDecrypt(cipherText, out var plano)) return plano;
        throw new CryptographicException("Não foi possível decifrar o valor: formato inválido ou chave diferente da que cifrou.");
    }

    public bool TryDecrypt(string cipherText, out string plainText)
    {
        plainText = string.Empty;
        if (string.IsNullOrEmpty(cipherText) || !cipherText.StartsWith(Prefixo, StringComparison.Ordinal)) return false;

        byte[] dados;
        try { dados = Base64Url.Decode(cipherText.AsSpan(Prefixo.Length)); }
        catch (FormatException) { return false; }
        if (dados.Length < NonceBytes + TagBytes) return false;

        var nonce = dados.AsSpan(0, NonceBytes);
        var tag = dados.AsSpan(NonceBytes, TagBytes);
        var cifra = dados.AsSpan(NonceBytes + TagBytes);

        if (TentarAbrir(_chave, nonce, tag, cifra, out plainText)) return true;
        return _chaveAnterior is not null && TentarAbrir(_chaveAnterior, nonce, tag, cifra, out plainText);
    }

    private static bool TentarAbrir(byte[] chave, ReadOnlySpan<byte> nonce, ReadOnlySpan<byte> tag, ReadOnlySpan<byte> cifra, out string plano)
    {
        plano = string.Empty;
        var buffer = new byte[cifra.Length];
        try
        {
            using var aes = new AesGcm(chave, TagBytes);
            aes.Decrypt(nonce, cifra, tag, buffer);
            plano = Encoding.UTF8.GetString(buffer);
            return true;
        }
        catch (CryptographicException) { return false; }
    }

    private static byte[] Derivar(string chave) =>
        HKDF.DeriveKey(HashAlgorithmName.SHA256,
            ikm: Encoding.UTF8.GetBytes(chave),
            outputLength: 32,
            salt: "mare-auto-aes-v1"u8.ToArray(),
            info: "segredos-de-integracao"u8.ToArray());
}

/// <summary>Base64 sem padding e com <c>-_</c> (RFC 4648 §5), usado em tokens e cifras.</summary>
public static class Base64Url
{
    public static string Encode(ReadOnlySpan<byte> bytes) =>
        Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    public static byte[] Decode(ReadOnlySpan<char> texto)
    {
        var s = texto.ToString().Replace('-', '+').Replace('_', '/');
        switch (s.Length % 4)
        {
            case 2: s += "=="; break;
            case 3: s += "="; break;
            case 1: throw new FormatException("Base64Url inválido.");
        }
        return Convert.FromBase64String(s);
    }

    public static bool TryDecode(ReadOnlySpan<char> texto, out byte[] bytes)
    {
        try { bytes = Decode(texto); return true; }
        catch (FormatException) { bytes = []; return false; }
    }
}
