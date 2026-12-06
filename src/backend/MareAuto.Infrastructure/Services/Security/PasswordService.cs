using System.Security.Cryptography;
using System.Text;
using MareAuto.Domain.Entities;
using Microsoft.AspNetCore.Identity;

namespace MareAuto.Infrastructure.Services.Security;

/// <summary>Hash e verificação de senha, mais tokens opacos (convite, recuperação, refresh).</summary>
public interface IPasswordService
{
    string Hash(AppUser usuario, string senha);
    bool Verify(AppUser usuario, string senha);

    /// <summary>Mensagem de erro em pt-BR quando a senha não cumpre a política; <c>null</c> se válida.</summary>
    string? ValidarPolitica(string? senha);

    /// <summary>Token opaco aleatório (base64url de 32 bytes) e seu SHA-256 em hex minúsculo.</summary>
    (string Token, string Hash) NovoToken();

    /// <summary>SHA-256 hex minúsculo (64 chars), para localizar tokens gravados.</summary>
    string HashToken(string token);
}

/// <summary>
/// <see cref="IPasswordService"/> sobre <see cref="PasswordHasher{TUser}"/> do ASP.NET Identity
/// (PBKDF2; só o hasher, sem Identity completo — CONTEXTO §4.1). Política mínima: 8 caracteres.
/// </summary>
public sealed class PasswordService : IPasswordService
{
    private readonly PasswordHasher<AppUser> _hasher = new();

    public string Hash(AppUser usuario, string senha) => _hasher.HashPassword(usuario, senha);

    public bool Verify(AppUser usuario, string senha)
    {
        if (string.IsNullOrEmpty(usuario.PasswordHash) || string.IsNullOrEmpty(senha)) return false;
        return _hasher.VerifyHashedPassword(usuario, usuario.PasswordHash, senha)
            is PasswordVerificationResult.Success or PasswordVerificationResult.SuccessRehashNeeded;
    }

    public string? ValidarPolitica(string? senha)
    {
        if (string.IsNullOrWhiteSpace(senha)) return "Informe a senha.";
        if (senha.Length < 8) return "A senha precisa ter pelo menos 8 caracteres.";
        if (senha.Length > 128) return "A senha pode ter no máximo 128 caracteres.";
        if (!senha.Any(char.IsLetter) || !senha.Any(char.IsDigit)) return "Use letras e números na senha.";
        return null;
    }

    public (string Token, string Hash) NovoToken()
    {
        var token = Base64Url.Encode(RandomNumberGenerator.GetBytes(32));
        return (token, HashToken(token));
    }

    public string HashToken(string token) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
}
