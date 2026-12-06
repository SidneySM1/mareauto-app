using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;
using MareAuto.Infrastructure.Services.Schedule;
using Microsoft.EntityFrameworkCore;

namespace MareAuto.Infrastructure.Data.Seed;

/// <summary>
/// Seed do módulo agenda (PLANO §3.9 e §4.1): baias e horário de funcionamento em TODO
/// provisionamento de oficina, e 2 agendamentos futuros no tenant demo. Os dois hooks são
/// idempotentes (rodam a cada arranque com <c>Seed:Demo=true</c>): só criam o que falta.
/// </summary>
public static partial class SeedData
{
    /// <summary>Marca os agendamentos de demonstração — é o que torna o hook idempotente.</summary>
    public const string MarcadorAgendaDemo = "Agendamento de demonstração.";

    private static bool _hooksAgendaRegistrados;

    /// <summary>Registrado em <c>AddAgenda()</c>; guarda contra registro duplicado.</summary>
    public static void RegistrarHooksAgenda()
    {
        if (_hooksAgendaRegistrados) return;
        _hooksAgendaRegistrados = true;
        PorTenant.Add(SeedAgendaAsync);
        Demo.Add(SeedAgendaDemoAsync);
    }

    /// <summary>
    /// Baias e os 7 dias de <c>WorkingHours</c> (AGE-03). Mesma rotina do "restaurar padrão" das
    /// Configurações: não sobrescreve nome de baia nem horário que a oficina mudou.
    /// </summary>
    public static async Task SeedAgendaAsync(AppDbContext db, Guid tenantId, CancellationToken ct)
    {
        var filial = await db.Branches.IgnoreQueryFilters()
            .Where(b => b.TenantId == tenantId && b.IsDefault)
            .Select(b => (Guid?)b.Id)
            .FirstOrDefaultAsync(ct);

        var nomes = await db.Bays.IgnoreQueryFilters()
            .Where(b => b.TenantId == tenantId)
            .Select(b => b.Name)
            .ToListAsync(ct);
        var baias = AgendaSeedDefaults.BaiasFaltantes(tenantId, nomes, filial);
        if (baias.Count > 0) db.Bays.AddRange(baias);

        var dias = await db.WorkingHours.IgnoreQueryFilters()
            .Where(h => h.TenantId == tenantId)
            .Select(h => h.DayOfWeek)
            .ToListAsync(ct);
        var horarios = AgendaSeedDefaults.HorariosFaltantes(tenantId, dias, filial);
        if (horarios.Count > 0) db.WorkingHours.AddRange(horarios);

        if (baias.Count > 0 || horarios.Count > 0) await db.SaveChangesAsync(ct);
    }

    /// <summary>
    /// Demo: dois agendamentos futuros (PLANO §4.1), um de cada tipo, para a tela nascer com os dois
    /// caminhos visíveis:
    /// <list type="number">
    /// <item>com cliente e veículo cadastrados — o card mostra placa e modelo;</item>
    /// <item>só com nome e telefone — o card mostra "Dar entrada" (sem OS até o cliente chegar),
    ///   que é a regra da decisão 16 do PLANO.</item>
    /// </list>
    ///
    /// O primeiro nasce SEM <c>ServiceOrderId</c>: o seed roda fora do escopo de DI, sem a porta
    /// <c>IAgendaServiceOrderPort</c> para criar a OS <c>Scheduled</c> (T02). Não é inconsistência de
    /// dado — é um agendamento esperando entrada; quem quiser a OS demo vinculada liga na integração.
    /// </summary>
    public static async Task SeedAgendaDemoAsync(AppDbContext db, Guid tenantId, CancellationToken ct)
    {
        if (await db.Appointments.IgnoreQueryFilters().AnyAsync(a => a.TenantId == tenantId && a.Notes == MarcadorAgendaDemo, ct))
            return;

        var filial = await db.Branches.IgnoreQueryFilters()
            .Where(b => b.TenantId == tenantId && b.IsDefault)
            .Select(b => (Guid?)b.Id)
            .FirstOrDefaultAsync(ct);

        var baia = await db.Bays.IgnoreQueryFilters()
            .Where(b => b.TenantId == tenantId && b.IsActive)
            .OrderBy(b => b.SortOrder)
            .Select(b => (Guid?)b.Id)
            .FirstOrDefaultAsync(ct);

        var mecanico = await db.AppUsers.IgnoreQueryFilters()
            .Where(u => u.TenantId == tenantId && u.IsActive && u.Role == UserRole.Mechanic)
            .OrderBy(u => u.Name)
            .Select(u => (Guid?)u.Id)
            .FirstOrDefaultAsync(ct);

        // Um veículo qualquer do tenant (os veículos demo são do módulo `veiculos`); sem veículo,
        // o primeiro agendamento também nasce avulso em vez de ficar sem nada.
        var veiculo = await db.Vehicles.IgnoreQueryFilters()
            .Where(v => v.TenantId == tenantId && v.Status == VehicleStatus.Active)
            .OrderBy(v => v.CreatedAt)
            .Select(v => new { v.Id, v.CustomerId })
            .FirstOrDefaultAsync(ct);

        var servico = await db.ServiceCatalogItems.IgnoreQueryFilters()
            .Where(s => s.TenantId == tenantId && s.IsActive)
            .OrderBy(s => s.SortOrder)
            .Select(s => new { s.Id, s.StandardMinutes })
            .FirstOrDefaultAsync(ct);

        var amanha = ProximoDiaUtil(DateOnly.FromDateTime(DateTime.UtcNow).AddDays(1));
        var depois = ProximoDiaUtil(amanha.AddDays(1));
        var minutos = servico is { StandardMinutes: > 0 } ? Arredondar(servico.StandardMinutes) : 60;

        db.Appointments.Add(new Appointment
        {
            TenantId = tenantId,
            CustomerId = veiculo?.CustomerId,
            VehicleId = veiculo?.Id,
            ContactName = veiculo is null ? "Marcos Nogueira" : null,
            ContactPhone = veiculo is null ? "5585988887777" : null,
            BranchId = filial,
            BayId = baia,
            MechanicId = mecanico,
            Date = amanha,
            StartTime = new TimeOnly(9, 0),
            EndTime = AvailabilityService.Somar(new TimeOnly(9, 0), minutos),
            EstimatedMinutes = minutos,
            Status = AppointmentStatus.Confirmed,
            ConfirmedAt = DateTime.UtcNow,
            Reason = "Revisão de 10 mil km",
            ServiceCatalogItemIds = servico is null ? [] : [servico.Id],
            Source = AppointmentSource.WhatsApp,
            Notes = MarcadorAgendaDemo,
        });

        db.Appointments.Add(new Appointment
        {
            TenantId = tenantId,
            ContactName = "Rita Albuquerque",
            ContactPhone = "5585977776666",
            BranchId = filial,
            Date = depois,
            StartTime = new TimeOnly(14, 0),
            EndTime = new TimeOnly(15, 0),
            EstimatedMinutes = 60,
            Status = AppointmentStatus.Scheduled,
            Reason = "Barulho na suspensão dianteira",
            Source = AppointmentSource.Phone,
            Notes = MarcadorAgendaDemo,
        });

        await db.SaveChangesAsync(ct);
    }

    /// <summary>Pula domingo: o horário padrão fecha no domingo e um card fora do expediente confunde a demo.</summary>
    private static DateOnly ProximoDiaUtil(DateOnly data) =>
        data.DayOfWeek == DayOfWeek.Sunday ? data.AddDays(1) : data;

    private static int Arredondar(int minutos)
    {
        var passo = AvailabilityService.PassoEmMinutos;
        return Math.Max(passo, (int)Math.Ceiling(minutos / (double)passo) * passo);
    }
}
