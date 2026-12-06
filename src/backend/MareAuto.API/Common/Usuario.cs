using MareAuto.Domain.Enums;

namespace MareAuto.API.Common;

/// <summary>
/// Leitura dos claims do JWT no endpoint (CONTEXTO §4.3; API §0): <c>sub</c>, <c>tenant_id</c>,
/// <c>branch_id</c>, <c>role</c>, <c>name</c>, <c>email</c>. Nunca os <c>ClaimTypes.*</c> longos do .NET.
/// </summary>
public static class Usuario
{
    public static bool TryTenant(HttpContext ctx, out Guid tenantId) =>
        Guid.TryParse(ctx.User.FindFirst("tenant_id")?.Value, out tenantId);

    /// <summary>Tenant do token; lança se não houver (rota autenticada sem claim é bug de token).</summary>
    public static Guid Tenant(HttpContext ctx) =>
        TryTenant(ctx, out var id) ? id : throw new InvalidOperationException("Token sem tenant_id.");

    public static Guid? UserId(HttpContext ctx) =>
        Guid.TryParse(ctx.User.FindFirst("sub")?.Value, out var id) ? id : null;

    public static Guid? BranchId(HttpContext ctx) =>
        Guid.TryParse(ctx.User.FindFirst("branch_id")?.Value, out var id) ? id : null;

    public static string? Role(HttpContext ctx) => ctx.User.FindFirst("role")?.Value;

    public static UserRole? Papel(HttpContext ctx) => UserRoles.Parse(Role(ctx));

    public static string? Nome(HttpContext ctx) => ctx.User.FindFirst("name")?.Value;

    public static string? Email(HttpContext ctx) => ctx.User.FindFirst("email")?.Value;

    public static bool Autenticado(HttpContext ctx) => ctx.User.Identity?.IsAuthenticated == true;

    /// <summary>IP real: primeiro valor de <c>X-Forwarded-For</c> (atrás do nginx) ou o remoto.</summary>
    public static string Ip(HttpContext ctx)
    {
        var encaminhado = ctx.Request.Headers["X-Forwarded-For"].FirstOrDefault();
        if (!string.IsNullOrWhiteSpace(encaminhado))
            return encaminhado.Split(',')[0].Trim();
        return ctx.Connection.RemoteIpAddress?.ToString() ?? "unknown";
    }
}
