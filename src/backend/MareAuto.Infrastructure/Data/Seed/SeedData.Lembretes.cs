using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;
using MareAuto.Infrastructure.Services.Reminders;
using Microsoft.EntityFrameworkCore;

namespace MareAuto.Infrastructure.Data.Seed;

/// <summary>
/// Seed do módulo lembretes (PLANO §4.1). Só no tenant demo: uma oficina nova nasce com a fila
/// VAZIA, e é isso que está certo — lembrete é consequência de histórico, e os seis jobs começam a
/// produzir no primeiro dia de uso.
///
/// Mas a tela de demonstração precisa abrir com conteúdo, senão quem sobe o sistema vê um
/// <c>EmptyState</c> e conclui que o módulo não funciona. Este hook monta a fila que os jobs
/// montariam, a partir do que as outras seeds já criaram:
/// <list type="bullet">
///   <item>preventiva, dos planos <c>DueSoon</c>/<c>Overdue</c> (seed de <c>manutencao</c>);</item>
///   <item>garantia vencendo, das garantias que a seed de <c>garantia</c> deixa expirando em 4, 9 e
///   14 dias;</item>
///   <item>pós-entrega, das OS entregues mais recentes (seed de <c>os</c>);</item>
///   <item>um manual com texto escrito, para a tela mostrar o tipo <c>Custom</c> e o botão Enviar;</item>
///   <item>uma tarefa de odômetro, que é o único tipo sem mensagem ao cliente.</item>
/// </list>
///
/// IDEMPOTENTE (o hook <c>Demo</c> roda a CADA arranque com <c>Seed:Demo=true</c>): se o tenant já
/// tem algum <c>Reminder</c>, sai sem tocar em nada. As chaves são as MESMAS de
/// <see cref="ChavesDeLembrete"/>, então quando os jobs rodarem de verdade eles reconhecem o que já
/// existe e não mandam a mensagem de novo — um lembrete semeado nunca vira WhatsApp duplicado.
/// </summary>
public static partial class SeedData
{
    /// <summary>Registrado em <c>AddLembretes()</c>; guarda contra registro duplicado.</summary>
    private static bool _hooksLembretesRegistrados;

    public static void RegistrarHooksLembretes()
    {
        if (_hooksLembretesRegistrados) return;
        _hooksLembretesRegistrados = true;

        // `DemoAposPlano`, e não `Demo`: a preventiva deste seed sai dos planos DueSoon/Overdue, e
        // quem define esse status é o recálculo do plano preventivo, que roda DEPOIS de toda a fila
        // `Demo` (ele precisa dos veículos e do histórico de OS). Na fila comum, num banco novo, a
        // consulta de planos vinha vazia e o demo nascia sem lembrete de preventiva — sem erro, e
        // sem segunda chance, porque a guarda de idempotência já considerava o seed feito.
        DemoAposPlano.Add((db, tenantId, ct) => SeedLembretesDemoAsync(db, tenantId, ct));
    }

    /// <summary>Quantos lembretes de cada tipo a demonstração cria.</summary>
    public const int PreventivasDemo = 4;
    public const int GarantiasVencendoDemo = 3;
    public const int PosEntregasDemo = 2;

    /// <param name="agoraUtc">
    /// Relógio. Nulo = agora. Existe porque o teste monta garantias e entregas em volta de um
    /// instante FIXO: com o seed lendo o relógio real, a janela de 15 dias era medida contra
    /// outra data e o lembrete de garantia sumia dias depois, sem nada mudar no código.
    /// </param>
    public static async Task SeedLembretesDemoAsync(AppDbContext db, Guid tenantId, CancellationToken ct,
        DateTime? agoraUtc = null)
    {
        var jaTem = await db.Reminders.IgnoreQueryFilters().AnyAsync(r => r.TenantId == tenantId, ct);
        if (jaTem) return;

        var agora = agoraUtc ?? DateTime.UtcNow;
        var hoje = DateOnly.FromDateTime(agora);
        var novos = new List<Reminder>();

        // ── Preventiva: um por veículo, como o MaintenanceDueJob faria ──
        var planos = await db.MaintenancePlans.IgnoreQueryFilters().AsNoTracking()
            .Where(p => p.TenantId == tenantId
                        && (p.Status == PlanStatus.Overdue || p.Status == PlanStatus.DueSoon))
            .ToListAsync(ct);

        var tipos = await db.MaintenanceTypes.IgnoreQueryFilters().AsNoTracking()
            .Where(t => t.TenantId == tenantId)
            .ToDictionaryAsync(t => t.Id, t => t.Name, ct);

        var veiculos = await db.Vehicles.IgnoreQueryFilters().AsNoTracking()
            .Where(v => v.TenantId == tenantId && v.Status == VehicleStatus.Active)
            .ToDictionaryAsync(v => v.Id, ct);

        foreach (var grupo in planos.GroupBy(p => p.VehicleId).Take(PreventivasDemo))
        {
            if (!veiculos.TryGetValue(grupo.Key, out var veiculo)) continue;

            var plano = grupo.OrderBy(p => p.Status == PlanStatus.Overdue ? 0 : 1).First();
            var nome = tipos.GetValueOrDefault(plano.MaintenanceTypeId) ?? "Manutenção preventiva";
            var previsao = TextosDeLembrete.PrevisaoDaPreventiva(plano, veiculo.CurrentMileage, hoje);

            novos.Add(new Reminder
            {
                TenantId = tenantId,
                CustomerId = veiculo.CustomerId,
                VehicleId = veiculo.Id,
                Type = ReminderType.MaintenanceDue,
                DueAt = agora,
                Channel = ReminderChannel.Both,
                Status = ReminderStatus.Pending,
                MaintenancePlanId = plano.Id,
                Message = TextosDeLembrete.MotivoDaPreventiva(nome, previsao),
                DedupeKey = ChavesDeLembrete.Preventiva(veiculo.Id, hoje),
            });
        }

        // ── Garantia vencendo: as que a seed de garantia deixou dentro da janela de 15 dias ──
        var garantias = await db.ServiceWarranties.IgnoreQueryFilters().AsNoTracking()
            .Where(g => g.TenantId == tenantId && g.Status == WarrantyStatus.Active && g.EndsAt != null)
            .OrderBy(g => g.EndsAt)
            .Take(GarantiasVencendoDemo)
            .ToListAsync(ct);

        foreach (var garantia in garantias)
        {
            var dias = garantia.DiasParaVencer(hoje) ?? 0;
            if (dias < 0) continue;

            novos.Add(new Reminder
            {
                TenantId = tenantId,
                CustomerId = garantia.CustomerId,
                VehicleId = garantia.VehicleId,
                Type = ReminderType.WarrantyExpiring,
                DueAt = agora,
                Channel = ReminderChannel.Both,
                Status = ReminderStatus.Pending,
                ServiceOrderId = garantia.ServiceOrderId,
                ServiceWarrantyId = garantia.Id,
                Message = TextosDeLembrete.MotivoDaGarantia(garantia.Description, dias),
                DedupeKey = ChavesDeLembrete.Garantia(garantia.Id),
            });
        }

        // ── Pós-entrega: um já ENVIADO e um na fila, para a tela mostrar os dois estados ──
        var entregues = await db.ServiceOrders.IgnoreQueryFilters().AsNoTracking()
            .Where(o => o.TenantId == tenantId && o.Status == ServiceOrderStatus.Delivered && o.DeliveredAt != null)
            .OrderByDescending(o => o.DeliveredAt)
            .Take(PosEntregasDemo)
            .Select(o => new { o.Id, o.Number, o.CustomerId, o.VehicleId, o.DeliveredAt })
            .ToListAsync(ct);

        for (var i = 0; i < entregues.Count; i++)
        {
            var os = entregues[i];
            var veiculo = veiculos.GetValueOrDefault(os.VehicleId);
            var enviado = i == 0;

            novos.Add(new Reminder
            {
                TenantId = tenantId,
                CustomerId = os.CustomerId,
                VehicleId = os.VehicleId,
                Type = ReminderType.PostDeliveryFollowUp,
                DueAt = (os.DeliveredAt ?? agora).AddDays(3),
                Channel = ReminderChannel.WhatsApp,
                Status = enviado ? ReminderStatus.Sent : ReminderStatus.Pending,
                SentAt = enviado ? (os.DeliveredAt ?? agora).AddDays(3) : null,
                ServiceOrderId = os.Id,
                Message = TextosDeLembrete.MotivoDoPosEntrega(os.Number, TextosDeLembrete.Veiculo(veiculo)),
                DedupeKey = ChavesDeLembrete.PosEntrega(os.Id),
            });
        }

        // ── Odômetro parado: a única tarefa interna, sem mensagem ao cliente ──
        var semKm = veiculos.Values
            .OrderBy(v => v.MileageUpdatedAt ?? DateTime.MinValue)
            .FirstOrDefault(v => novos.All(r => r.VehicleId != v.Id));

        if (semKm is not null)
        {
            novos.Add(new Reminder
            {
                TenantId = tenantId,
                CustomerId = semKm.CustomerId,
                VehicleId = semKm.Id,
                Type = ReminderType.MileageUpdate,
                DueAt = agora,
                Channel = ReminderChannel.InApp,
                Status = ReminderStatus.Pending,
                Message = TextosDeLembrete.MotivoDoOdometro(TextosDeLembrete.Veiculo(semKm), 7, semKm.CurrentMileage),
                DedupeKey = ChavesDeLembrete.Odometro(semKm.Id, hoje),
            });
        }

        // ── Um manual, com responsável, para a tela mostrar o tipo Custom e o botão Enviar agora ──
        var recepcao = await db.AppUsers.IgnoreQueryFilters().AsNoTracking()
            .Where(u => u.TenantId == tenantId && u.Role == UserRole.Receptionist && u.IsActive)
            .Select(u => (Guid?)u.Id)
            .FirstOrDefaultAsync(ct);

        var clienteDoManual = novos.Select(r => r.CustomerId).FirstOrDefault();
        if (clienteDoManual == Guid.Empty)
            clienteDoManual = await db.Customers.IgnoreQueryFilters().AsNoTracking()
                .Where(c => c.TenantId == tenantId && c.IsActive)
                .Select(c => c.Id)
                .FirstOrDefaultAsync(ct);

        if (clienteDoManual != Guid.Empty)
        {
            var manual = new Reminder
            {
                TenantId = tenantId,
                CustomerId = clienteDoManual,
                Type = ReminderType.Custom,
                DueAt = agora.AddDays(1),
                Channel = ReminderChannel.WhatsApp,
                Status = ReminderStatus.Pending,
                AssignedUserId = recepcao,
                Message = "Combinamos de avisar quando a peça chegasse. Já chegou — quer agendar para esta semana?",
            };
            manual.DedupeKey = ChavesDeLembrete.Manual(manual.Id);
            novos.Add(manual);
        }

        if (novos.Count == 0) return;

        db.Reminders.AddRange(novos);
        await db.SaveChangesAsync(ct);
    }
}
