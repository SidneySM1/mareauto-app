using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;
using MareAuto.Infrastructure.Data;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace MareAuto.Infrastructure.Services.Ai;

/// <summary>
/// Grava <see cref="AiCallLog"/> — caso de uso, modelo, tokens, duração, status (IA.md §0; NF-03).
/// **Nunca** prompt nem resposta: o prompt carrega dados do cliente e a resposta é texto livre.
///
/// Escopo próprio e <c>SaveChanges</c> próprio: a chamada de IA costuma acontecer no meio de uma
/// mutação (sugerir itens de orçamento) ou num worker, e a estatística de uso não pode ser
/// desfeita junto com um rollback de negócio nem atrasar o commit.
/// </summary>
public interface IAiCallLogger
{
    Task RegistrarAsync(Guid tenantId, AiUseCase useCase, string modelo, AiCallStatus status,
        int promptTokens, int completionTokens, int durationMs,
        string? errorCode = null, string? entityType = null, Guid? entityId = null, Guid? userId = null,
        CancellationToken ct = default);
}

public sealed class AiCallLogger : IAiCallLogger
{
    private readonly IServiceScopeFactory _escopos;
    private readonly ILogger<AiCallLogger> _log;

    public AiCallLogger(IServiceScopeFactory escopos, ILogger<AiCallLogger> log)
    {
        _escopos = escopos;
        _log = log;
    }

    public async Task RegistrarAsync(Guid tenantId, AiUseCase useCase, string modelo, AiCallStatus status,
        int promptTokens, int completionTokens, int durationMs,
        string? errorCode = null, string? entityType = null, Guid? entityId = null, Guid? userId = null,
        CancellationToken ct = default)
    {
        try
        {
            using var escopo = _escopos.CreateScope();
            var db = escopo.ServiceProvider.GetRequiredService<AppDbContext>();
            db.AiCallLogs.Add(new AiCallLog
            {
                TenantId = tenantId,
                UseCase = useCase,
                Model = Cortar(modelo, 40) ?? string.Empty,
                Status = status,
                PromptTokens = promptTokens,
                CompletionTokens = completionTokens,
                TotalTokens = promptTokens + completionTokens,
                DurationMs = durationMs,
                ErrorCode = Cortar(errorCode, 40),
                EntityType = Cortar(entityType, 50),
                EntityId = entityId,
                UserId = userId,
            });
            await db.SaveChangesAsync(ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // Falha de telemetria nunca derruba o uso da IA.
            _log.LogWarning(ex, "Não foi possível gravar AiCallLog ({Uso}).", useCase);
        }
    }

    /// <summary>Corta no tamanho da coluna: um código de erro novo do provedor não deve virar exceção de banco.</summary>
    private static string? Cortar(string? valor, int max) =>
        valor is null || valor.Length <= max ? valor : valor[..max];
}
