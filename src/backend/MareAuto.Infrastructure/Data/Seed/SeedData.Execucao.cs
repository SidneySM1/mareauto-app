using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;
using MareAuto.Infrastructure.Services.Execution;
using Microsoft.EntityFrameworkCore;

namespace MareAuto.Infrastructure.Data.Seed;

/// <summary>
/// Seed do módulo <c>execucao</c> (PLANO §3.8 e §4.1):
/// <list type="bullet">
///   <item><b>por tenant</b> — os quatro modelos de checklist padrão (Entrada, Revisão geral, Freios,
///   Suspensão), pela MESMA rotina do botão "Restaurar padrão" das Configurações
///   (<see cref="ChecklistService.GarantirPadroesAsync"/>);</item>
///   <item><b>demo</b> — um apontamento fechado, um pedido de peça entregue e algumas respostas de
///   checklist na OS em execução, para a aba Execução e o Pátio nascerem com conteúdo.</item>
/// </list>
///
/// Os dois hooks são idempotentes: rodam a CADA arranque com <c>Seed:Demo=true</c> e em todo
/// provisionamento (PLANO §4.1). O marcador <see cref="MarcadorExecucaoDemo"/> é o que evita a
/// duplicação no hook demo; o hook por tenant compara pelos nomes dos modelos.
/// </summary>
public static partial class SeedData
{
    /// <summary>Marca o que o hook demo criou — é o que o torna idempotente.</summary>
    public const string MarcadorExecucaoDemo = "Dados de demonstração do pátio.";

    private static bool _hooksExecucaoRegistrados;

    /// <summary>Registrado em <c>AddExecucao()</c>; guarda contra registro duplicado.</summary>
    public static void RegistrarHooksExecucao()
    {
        if (_hooksExecucaoRegistrados) return;
        _hooksExecucaoRegistrados = true;
        PorTenant.Add(SeedExecucaoAsync);
        Demo.Add(SeedExecucaoDemoAsync);
    }

    /// <summary>
    /// Modelos de checklist padrão (EXE-05). Roda DEPOIS de <c>manutencao</c> na ordem dos
    /// <c>Add&lt;Modulo&gt;()</c>, porque os itens se ligam ao tipo de manutenção pelo código; se
    /// rodar antes, os modelos nascem sem vínculo e o "Restaurar padrão" completa depois (o hook
    /// repete a cada arranque e preenche o que faltava).
    /// </summary>
    public static async Task SeedExecucaoAsync(AppDbContext db, Guid tenantId, CancellationToken ct) =>
        await ChecklistService.GarantirPadroesAsync(db, tenantId, ct);

    /// <summary>
    /// Demo: dá vida ao Pátio. Procura a OS em execução que o seed do módulo <c>os</c> criou; sem
    /// ela, não inventa OS (cada módulo semeia o que é seu) e sai em silêncio.
    /// </summary>
    public static async Task SeedExecucaoDemoAsync(AppDbContext db, Guid tenantId, CancellationToken ct)
    {
        if (await db.WorkLogs.IgnoreQueryFilters().AnyAsync(w => w.TenantId == tenantId && w.Notes == MarcadorExecucaoDemo, ct))
            return;

        var os = await db.ServiceOrders.IgnoreQueryFilters().AsNoTracking()
            .Where(o => o.TenantId == tenantId && o.Status == ServiceOrderStatus.InProgress)
            .OrderByDescending(o => o.CreatedAt)
            .FirstOrDefaultAsync(ct);
        if (os is null) return;

        var mecanicoId = os.LeadMechanicId ?? await db.AppUsers.IgnoreQueryFilters().AsNoTracking()
            .Where(u => u.TenantId == tenantId && u.IsActive && u.Role == UserRole.Mechanic)
            .OrderBy(u => u.Name)
            .Select(u => (Guid?)u.Id)
            .FirstOrDefaultAsync(ct);
        if (mecanicoId is null) return;

        var estoquistaId = await db.AppUsers.IgnoreQueryFilters().AsNoTracking()
            .Where(u => u.TenantId == tenantId && u.IsActive && u.Role == UserRole.Stock)
            .Select(u => (Guid?)u.Id)
            .FirstOrDefaultAsync(ct);

        var agora = DateTime.UtcNow;

        // Um diagnóstico de 35 min e um trecho de serviço de 50 min, ambos FECHADOS: cronômetro
        // aberto no seed deixaria o pátio de demonstração com um relógio correndo desde o arranque.
        db.WorkLogs.Add(new WorkLog
        {
            TenantId = tenantId,
            ServiceOrderId = os.Id,
            UserId = mecanicoId.Value,
            Type = WorkLogType.Diagnosis,
            Source = WorkLogSource.Timer,
            StartedAt = agora.AddHours(-6),
            EndedAt = agora.AddHours(-6).AddMinutes(35),
            Minutes = 35,
            Notes = MarcadorExecucaoDemo,
        });

        db.WorkLogs.Add(new WorkLog
        {
            TenantId = tenantId,
            ServiceOrderId = os.Id,
            UserId = mecanicoId.Value,
            Type = WorkLogType.Work,
            Source = WorkLogSource.Timer,
            StartedAt = agora.AddHours(-3),
            EndedAt = agora.AddHours(-3).AddMinutes(50),
            Minutes = 50,
            PauseReason = PauseReason.Break,
            Notes = MarcadorExecucaoDemo,
        });

        var peca = await db.Parts.IgnoreQueryFilters().AsNoTracking()
            .Where(p => p.TenantId == tenantId && p.IsActive)
            .OrderBy(p => p.Name)
            .Select(p => new { p.Id, p.Name })
            .FirstOrDefaultAsync(ct);

        db.PartRequests.Add(new PartRequest
        {
            TenantId = tenantId,
            ServiceOrderId = os.Id,
            PartId = peca?.Id,
            Description = peca?.Name ?? "Pastilha de freio dianteira",
            Quantity = 1m,
            Urgency = PartRequestUrgency.Normal,
            Status = PartRequestStatus.Delivered,
            RequestedById = mecanicoId.Value,
            HandledById = estoquistaId ?? mecanicoId.Value,
            HandledAt = agora.AddHours(-4),
            SupplierNote = MarcadorExecucaoDemo,
            CreatedAt = agora.AddHours(-5),
        });

        // Respostas do checklist de entrada: um achado de "Trocar" para a tela nascer com o botão
        // "Adicionar ao orçamento" visível (RN-25).
        var entrada = await db.ChecklistTemplates.IgnoreQueryFilters().AsNoTracking()
            .Include(t => t.Items)
            .FirstOrDefaultAsync(t => t.TenantId == tenantId && t.Kind == ChecklistKind.CheckIn && t.IsActive, ct);

        if (entrada is not null && entrada.Items.Count > 0)
        {
            var itens = entrada.Items.OrderBy(i => i.SortOrder).ToList();
            var jaRespondidos = await db.ChecklistResults.IgnoreQueryFilters()
                .Where(r => r.TenantId == tenantId && r.ServiceOrderId == os.Id)
                .Select(r => r.ChecklistItemId)
                .ToListAsync(ct);

            for (var i = 0; i < itens.Count && i < 6; i++)
            {
                var item = itens[i];
                if (jaRespondidos.Contains(item.Id)) continue;

                // O item com vínculo de manutenção vira o achado: é o que habilita o orçamento.
                var estado = item.PodeVirarOrcamento && i == 3 ? ChecklistState.Replace
                    : i == 1 ? ChecklistState.Attention
                    : ChecklistState.Ok;

                db.ChecklistResults.Add(new ChecklistResult
                {
                    TenantId = tenantId,
                    ServiceOrderId = os.Id,
                    ChecklistTemplateId = entrada.Id,
                    ChecklistItemId = item.Id,
                    State = estado,
                    Note = estado == ChecklistState.Ok ? null : "Verificado na entrada (demonstração).",
                    TwiOk = item.EhPneu ? estado == ChecklistState.Ok : null,
                    PressurePsi = item.EhPneu ? (short)32 : null,
                    CheckedById = mecanicoId,
                    CheckedAt = agora.AddHours(-6),
                });
            }
        }

        await db.SaveChangesAsync(ct);
    }
}
