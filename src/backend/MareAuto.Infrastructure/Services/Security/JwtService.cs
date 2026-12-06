using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using MareAuto.Domain.Entities;
using Microsoft.Extensions.Configuration;
using Microsoft.IdentityModel.Tokens;

namespace MareAuto.Infrastructure.Services.Security;

/// <summary>
/// Emissão do access token (HS256, 8 h) com os claims de CONTEXTO §4.3: <c>sub</c>, <c>tenant_id</c>,
/// <c>branch_id</c>, <c>role</c>, <c>name</c>, <c>email</c>, <c>jti</c> — nunca <c>ClaimTypes.*</c>.
/// O refresh token é opaco (30 d, rotativo, SHA-256 em <c>refresh_tokens</c>) e vive em <c>IPasswordService.NovoToken</c>.
/// <see cref="ParametrosDeValidacao"/> é compartilhado com o JwtBearer da API (ClockSkew zero).
/// </summary>
public sealed class JwtService
{
    public const string ClaimTenant = "tenant_id";
    public const string ClaimBranch = "branch_id";
    public const string ClaimRole = "role";
    public const string ClaimName = "name";
    public const string ClaimEmail = "email";

    private readonly string _issuer;
    private readonly string _audience;
    private readonly SymmetricSecurityKey _chave;
    private readonly TimeSpan _duracaoAccess;
    private readonly TimeSpan _duracaoRefresh;

    public JwtService(IConfiguration cfg)
    {
        var secret = cfg["Jwt:Secret"];
        if (string.IsNullOrWhiteSpace(secret) || secret.Length < 32)
            throw new InvalidOperationException("Jwt:Secret ausente ou com menos de 32 caracteres. Defina em appsettings ou na variável Jwt__Secret.");

        _issuer = cfg["Jwt:Issuer"] ?? "mare-auto";
        _audience = cfg["Jwt:Audience"] ?? _issuer;
        _chave = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(secret));
        _duracaoAccess = TimeSpan.FromHours(cfg.GetValue("Jwt:AccessHours", 8d));
        _duracaoRefresh = TimeSpan.FromDays(cfg.GetValue("Jwt:RefreshDays", 30d));
    }

    public TimeSpan DuracaoAccess => _duracaoAccess;
    public TimeSpan DuracaoRefresh => _duracaoRefresh;

    /// <summary>Access token + segundos até expirar (<c>expiresIn</c> da API §1).</summary>
    public (string Token, int ExpiresIn) GerarAccessToken(AppUser usuario, Tenant tenant, DateTime? agoraUtc = null)
    {
        var agora = agoraUtc ?? DateTime.UtcNow;
        var expira = agora.Add(_duracaoAccess);

        var claims = new List<Claim>
        {
            new(JwtRegisteredClaimNames.Sub, usuario.Id.ToString()),
            new(ClaimTenant, tenant.Id.ToString()),
            new(ClaimRole, usuario.Role.ToString()),
            new(ClaimName, usuario.Name),
            new(ClaimEmail, usuario.Email),
            new(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString("N")),
        };
        if (usuario.BranchId is { } filial)
            claims.Add(new Claim(ClaimBranch, filial.ToString()));

        var jwt = new JwtSecurityToken(
            issuer: _issuer,
            audience: _audience,
            claims: claims,
            notBefore: agora,
            expires: expira,
            signingCredentials: new SigningCredentials(_chave, SecurityAlgorithms.HmacSha256));

        return (new JwtSecurityTokenHandler().WriteToken(jwt), (int)_duracaoAccess.TotalSeconds);
    }

    /// <summary>Parâmetros do JwtBearer e dos testes: emissor/audiência exatos, assinatura obrigatória, sem tolerância de relógio.</summary>
    public static TokenValidationParameters ParametrosDeValidacao(IConfiguration cfg)
    {
        var secret = cfg["Jwt:Secret"] ?? throw new InvalidOperationException("Jwt:Secret ausente.");
        var issuer = cfg["Jwt:Issuer"] ?? "mare-auto";
        return new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidIssuer = issuer,
            ValidateAudience = true,
            ValidAudience = cfg["Jwt:Audience"] ?? issuer,
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(secret)),
            ValidateLifetime = true,
            ClockSkew = TimeSpan.Zero,
            // Os claims são lidos pelos nomes curtos do JWT; nada de mapear para ClaimTypes.*.
            NameClaimType = ClaimName,
            RoleClaimType = ClaimRole,
        };
    }
}
