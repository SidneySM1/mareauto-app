using System.Text.Json;
using System.Text.Json.Serialization;
using MareAuto.Domain.Abstractions;
using MareAuto.Domain.Entities;
using MareAuto.Infrastructure.Data;
using Microsoft.AspNetCore.Http;

namespace MareAuto.Infrastructure.Services.Common;

/// <summary>
/// <see cref="IActivityLogger"/>: monta a linha de <see cref="ActivityLog"/> com ator do
/// <see cref="ICurrentTenant"/> e IP da requisição e a adiciona ao <see cref="AppDbContext"/>.
/// Não chama SaveChanges — a linha entra na mesma transação da mutação.
/// </summary>
public sealed class ActivityLogger : IActivityLogger
{
    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.Never,
        WriteIndented = false,
    };

    public const string AtorSistema = "Sistema";
    public const string AtorCliente = "Cliente";

    private readonly AppDbContext _db;
    private readonly ICurrentTenant _tenant;
    private readonly IHttpContextAccessor? _http;

    public ActivityLogger(AppDbContext db, ICurrentTenant tenant, IHttpContextAccessor? http = null)
    {
        _db = db;
        _tenant = tenant;
        _http = http;
    }

    public void Log(string entityType, Guid entityId, string action, object? changes = null, bool highlight = false)
    {
        var tenantId = _tenant.TenantId
            ?? throw new InvalidOperationException("ActivityLogger.Log sem tenant atual: use a sobrecarga com tenantId explícito.");
        Log(tenantId, _tenant.UserId, _tenant.UserName ?? (_tenant.IsAuthenticated ? "Usuário" : AtorSistema),
            entityType, entityId, action, changes, highlight);
    }

    public void Log(Guid tenantId, Guid? actorId, string actorName, string entityType, Guid entityId, string action,
        object? changes = null, bool highlight = false)
    {
        _db.ActivityLogs.Add(new ActivityLog
        {
            TenantId = tenantId,
            EntityType = Corta(entityType, 40),
            EntityId = entityId,
            Action = Corta(action, 40),
            ActorId = actorId,
            ActorName = Corta(string.IsNullOrWhiteSpace(actorName) ? AtorSistema : actorName, 120),
            ChangesJson = changes is null ? null : changes as string ?? JsonSerializer.Serialize(changes, JsonOpts),
            Highlight = highlight,
            Ip = IpDaRequisicao(),
            At = DateTime.UtcNow,
        });
    }

    private string? IpDaRequisicao()
    {
        var ctx = _http?.HttpContext;
        if (ctx is null) return null;
        var encaminhado = ctx.Request.Headers["X-Forwarded-For"].FirstOrDefault();
        if (!string.IsNullOrWhiteSpace(encaminhado))
            return Corta(encaminhado.Split(',')[0].Trim(), 45);
        return Corta(ctx.Connection.RemoteIpAddress?.ToString(), 45);
    }

    private static string Corta(string? v, int max) =>
        v is null ? string.Empty : v.Length <= max ? v : v[..max];
}
