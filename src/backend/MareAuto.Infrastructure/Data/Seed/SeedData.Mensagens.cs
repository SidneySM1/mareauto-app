using MareAuto.Domain.Entities;
using MareAuto.Infrastructure.Services.Messaging;
using Microsoft.EntityFrameworkCore;

namespace MareAuto.Infrastructure.Data.Seed;

/// <summary>
/// Seed do módulo <c>mensagens</c> (PLANO §4.1): as 58 <c>NotificationRule</c> do catálogo de
/// NOTIFICACOES §3 e os templates pt-BR de §4, por tenant.
///
/// IDEMPOTENTE e respeitoso com a oficina: regra/template que a oficina editou
/// (<c>IsSystemDefault = false</c>) NÃO é tocado; o que ainda é padrão é atualizado, então uma
/// correção de texto nossa chega sem apagar ajuste de ninguém.
/// Registrado em <c>SeedData.PorTenant</c> pelo <c>AddMensagens()</c>.
/// </summary>
public static partial class SeedData
{
    public static async Task SeedMensagensAsync(AppDbContext db, Guid tenantId, CancellationToken ct)
    {
        var regras = await db.NotificationRules.IgnoreQueryFilters()
            .Where(r => r.TenantId == tenantId)
            .ToDictionaryAsync(r => r.EventKey, ct);

        var templates = await db.MessageTemplates.IgnoreQueryFilters()
            .Where(t => t.TenantId == tenantId)
            .ToListAsync(ct);

        foreach (var padrao in MessagingSeedDefaults.Eventos)
        {
            if (!regras.TryGetValue(padrao.Key, out var regra))
            {
                db.NotificationRules.Add(MessagingSeedDefaults.NovaRegra(tenantId, padrao));
            }
            else if (regra.IsSystemDefault)
            {
                // Ainda padrão: atualiza o roteamento, menos o que é escolha local (ligado e grupo).
                var pronta = MessagingSeedDefaults.NovaRegra(tenantId, padrao);
                regra.Channels = pronta.Channels;
                regra.Roles = pronta.Roles;
                regra.FallbackRoles = pronta.FallbackRoles;
                regra.WindowKind = pronta.WindowKind;
                regra.DedupeWindowMinutes = pronta.DedupeWindowMinutes;
                regra.CoalesceMinutes = pronta.CoalesceMinutes;
                regra.IsMarketing = pronta.IsMarketing;
                regra.Severity = pronta.Severity;
            }

            foreach (var t in padrao.Templates)
            {
                var existente = templates.FirstOrDefault(x =>
                    x.EventKey == padrao.Key && x.Channel == t.Canal && x.Audience == t.Audiencia);

                if (existente is null)
                    db.MessageTemplates.Add(MessagingSeedDefaults.NovoTemplate(tenantId, padrao.Key, t));
                else if (existente.IsSystemDefault)
                {
                    existente.Subject = t.Assunto;
                    existente.Body = t.Corpo;
                }
            }
        }

        await db.SaveChangesAsync(ct);
    }
}
