using System.Text.Json;

namespace MareAuto.API.Endpoints.Auth;

// DTOs de /api/auth, /api/admin e /api/arquivos (API §1, §23). JSON em camelCase pelo System.Text.Json.

public sealed record LoginRequest(string? Email, string? Senha);

public sealed record RefreshRequest(string? RefreshToken);

public sealed record LogoutRequest(string? RefreshToken);

/// <summary><c>usuario</c> da resposta de login/refresh/aceite (API §1).</summary>
public sealed record UsuarioLoginDto(Guid Id, string Nome, string Email, string Papel, Guid TenantId, string Oficina);

public sealed record TokensResponse(string AccessToken, int ExpiresIn, string RefreshToken, UsuarioLoginDto Usuario);

/// <summary><c>UsuarioResumo</c> da API §0 (<c>id, nome, papel, avatarUrl, cor</c>) acrescido do que o /me precisa.</summary>
public sealed record UsuarioMeDto(
    Guid Id,
    string Nome,
    string Papel,
    string? AvatarUrl,
    string? Cor,
    string Email,
    string PapelRotulo,
    Guid? BranchId,
    string? Telefone);

public sealed record TenantResumoDto(Guid Id, string Nome, string Timezone, string? LogoUrl, string? Telefone, string Slug);

/// <summary>Flags de módulo (REQUISITOS §1) com as chaves que o front usa em <c>useSettings</c>.</summary>
public sealed record ModulosDto(bool Estoque, bool Financeiro, bool Comissao, bool Pesquisa, bool Radar, bool Filiais);

/// <summary>
/// <c>GET /api/auth/me</c> (API §1): <c>usuario</c>, <c>tenant</c>, <c>modulos</c>, <c>permissoes</c> (chaves efetivas);
/// <c>modos</c> diz a restrição de cada chave (<c>total|proprio|leitura</c>) e <c>preferencias</c> é o
/// <c>AppUser.PreferencesJson</c> (tema/densidade) já desserializado.
/// </summary>
public sealed record MeResponse(
    UsuarioMeDto Usuario,
    TenantResumoDto Tenant,
    ModulosDto Modulos,
    IReadOnlyList<string> Permissoes,
    IReadOnlyDictionary<string, string> Modos,
    JsonElement? Preferencias);

public sealed record RecuperarSenhaRequest(string? Email);

public sealed record RedefinirSenhaRequest(string? Token, string? NovaSenha);

public sealed record ConviteResponse(string Oficina, string Papel, string PapelRotulo, string Nome, string Email, DateTime ExpiraEm);

public sealed record AceitarConviteRequest(string? Nome, string? Senha);

public sealed record TrocarSenhaRequest(string? SenhaAtual, string? NovaSenha);

public sealed record NovoTenantRequest(
    string? Nome,
    string? NomeFantasia,
    string? Cnpj,
    string? Telefone,
    string? Timezone,
    OwnerRequest? Owner);

public sealed record OwnerRequest(string? Nome, string? Email, string? Telefone);

public sealed record NovoTenantResponse(Guid TenantId, string Slug, string ConviteUrl, DateTime ConviteExpiraEm);

/// <summary><c>POST /api/arquivos</c> (API §23): <c>id</c> é a chave de armazenamento usada em <c>GET /api/arquivos/{id}</c>.</summary>
public sealed record ArquivoResponse(string Id, string Url, string ContentType, long SizeBytes);
