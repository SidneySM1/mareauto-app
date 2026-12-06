using MareAuto.Domain.Abstractions;
using Microsoft.AspNetCore.Http;

namespace MareAuto.Infrastructure.Services.Common;

/// <summary>
/// <see cref="ICurrentTenant"/> da fundação. Dentro de uma requisição lê os claims do JWT
/// (<c>tenant_id</c>, <c>branch_id</c>, <c>sub</c>, <c>role</c>, <c>name</c>, <c>email</c>; nunca
/// <c>ClaimTypes.*</c>). Fora dela (workers, seed) começa vazio — filtro desligado — e o chamador
/// chama <see cref="Definir"/> para recortar um tenant antes de abrir o <c>AppDbContext</c>.
///
/// Usuário autenticado SEM <c>tenant_id</c> recebe <c>Guid.Empty</c>: o filtro casa com nada, em vez
/// de desligar. Rota anônima fica sem tenant (filtro desligado) e recorta na mão pelo token público.
/// </summary>
public sealed class CurrentTenant : ICurrentTenant
{
    private readonly IHttpContextAccessor? _http;
    private Guid? _tenantId;
    private Guid? _branchId;
    private Guid? _userId;
    private string? _role;
    private string? _userName;
    private string? _email;
    private bool _definidoNaMao;

    public CurrentTenant(IHttpContextAccessor? http = null)
    {
        _http = http;
    }

    private HttpContext? Ctx => _definidoNaMao ? null : _http?.HttpContext;

    public Guid? TenantId
    {
        get
        {
            if (_definidoNaMao) return _tenantId;
            var ctx = Ctx;
            if (ctx is null) return null;
            if (Guid.TryParse(ctx.User.FindFirst("tenant_id")?.Value, out var id)) return id;
            return ctx.User.Identity?.IsAuthenticated == true ? Guid.Empty : null;
        }
    }

    public Guid? BranchId => _definidoNaMao ? _branchId : Claim("branch_id");
    public Guid? UserId => _definidoNaMao ? _userId : Claim("sub");
    public string? Role => _definidoNaMao ? _role : Ctx?.User.FindFirst("role")?.Value;
    public string? UserName => _definidoNaMao ? _userName : Ctx?.User.FindFirst("name")?.Value;
    public string? Email => _definidoNaMao ? _email : Ctx?.User.FindFirst("email")?.Value;
    public bool IsAuthenticated => _definidoNaMao ? _userId is not null : Ctx?.User.Identity?.IsAuthenticated == true;

    /// <summary>Recorte manual (worker por tenant, seed). Passa a ignorar o HttpContext neste escopo.</summary>
    public void Definir(Guid tenantId, Guid? branchId = null, Guid? userId = null, string? role = null, string? nome = null, string? email = null)
    {
        _definidoNaMao = true;
        _tenantId = tenantId;
        _branchId = branchId;
        _userId = userId;
        _role = role;
        _userName = nome;
        _email = email;
    }

    /// <summary>Volta a não recortar (filtro desligado) — para seeds que precisam ver todos os tenants.</summary>
    public void Limpar()
    {
        _definidoNaMao = true;
        _tenantId = null;
        _branchId = null;
        _userId = null;
        _role = null;
        _userName = null;
        _email = null;
    }

    private Guid? Claim(string tipo) =>
        Guid.TryParse(Ctx?.User.FindFirst(tipo)?.Value, out var id) ? id : null;
}
