using System.Security.Cryptography;
using System.Text;
using MareAuto.Domain.Abstractions;
using Microsoft.Extensions.Configuration;

namespace MareAuto.Infrastructure.Services.Security;

/// <summary>
/// <see cref="IPublicLinkTokens"/> (FUN-11; PLANO §6 item 8):
/// <c>token = base64url(id(16 bytes) ‖ HMAC-SHA256(chave, "escopo‖id‖versão")[0..16])</c>.
/// Nada é persistido além da <c>PublicTokenVersion</c> da entidade; rotacionar = incrementar a versão
/// e todos os links antigos morrem. A chave HMAC é derivada (HKDF) de <c>PublicLinks:Secret</c> ou,
/// na falta, de <c>Encryption:Key</c>.
/// </summary>
public sealed class PublicLinkTokens : IPublicLinkTokens
{
    private const int IdBytes = 16;
    private const int MacBytes = 16;

    private readonly byte[] _chave;

    // `is { Length: > 0 }` e não `??`: a chave costuma estar PRESENTE E VAZIA no appsettings (é o
    // campo que o deploy preenche), e `??` só cai na alternativa quando o valor é NULO. Com o `??`
    // o vazio passava adiante, a derivação recusava por tamanho e TODA rota que gera link público
    // respondia 500 — detalhe da OS, agenda, pesquisas e o tick do agendador juntos, com uma
    // mensagem sobre segredo curto que não apontava para a configuração vazia.
    public PublicLinkTokens(IConfiguration cfg)
        : this(cfg["PublicLinks:Secret"] is { Length: > 0 } proprio ? proprio : cfg["Encryption:Key"]) { }

    public PublicLinkTokens(string? segredo)
    {
        if (string.IsNullOrWhiteSpace(segredo) || segredo.Length < 32)
            throw new InvalidOperationException("PublicLinks:Secret (ou Encryption:Key) precisa ter pelo menos 32 caracteres para assinar links públicos.");
        _chave = HKDF.DeriveKey(HashAlgorithmName.SHA256, Encoding.UTF8.GetBytes(segredo), 32,
            salt: "mare-auto-public-links"u8.ToArray(), info: "hmac"u8.ToArray());
    }

    public string Create(string scope, Guid id, int version)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(scope);
        var saida = new byte[IdBytes + MacBytes];
        id.TryWriteBytes(saida.AsSpan(0, IdBytes));
        Assinar(scope, id, version).AsSpan(0, MacBytes).CopyTo(saida.AsSpan(IdBytes));
        return Base64Url.Encode(saida);
    }

    public bool TryReadId(string? token, out Guid id)
    {
        id = Guid.Empty;
        if (!Decodificar(token, out var bytes)) return false;
        id = new Guid(bytes.AsSpan(0, IdBytes));
        return true;
    }

    public bool Validate(string? token, string scope, int currentVersion)
    {
        if (string.IsNullOrWhiteSpace(scope)) return false;
        if (!Decodificar(token, out var bytes)) return false;

        var id = new Guid(bytes.AsSpan(0, IdBytes));
        var esperado = Assinar(scope, id, currentVersion).AsSpan(0, MacBytes);
        return CryptographicOperations.FixedTimeEquals(esperado, bytes.AsSpan(IdBytes, MacBytes));
    }

    private static bool Decodificar(string? token, out byte[] bytes)
    {
        bytes = [];
        if (string.IsNullOrWhiteSpace(token) || token.Length > 64) return false;
        if (!Base64Url.TryDecode(token.Trim(), out bytes)) return false;
        return bytes.Length == IdBytes + MacBytes;
    }

    private byte[] Assinar(string scope, Guid id, int version) =>
        HMACSHA256.HashData(_chave, Encoding.UTF8.GetBytes($"{scope}|{id:N}|{version}"));
}
