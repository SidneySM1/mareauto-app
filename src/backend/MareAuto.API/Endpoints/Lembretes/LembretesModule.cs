using MareAuto.Domain.Abstractions;
using MareAuto.Infrastructure.Data.Seed;
using MareAuto.Infrastructure.Services.Reminders;
using MareAuto.Infrastructure.Services.Reminders.Jobs;

namespace MareAuto.API.Endpoints.Lembretes;

/// <summary>
/// Registro de DI do módulo <c>lembretes</c> (PLANO §3.12). O integrador chama
/// <c>services.AddLembretes();</c> em <c>Program.cs</c>, DEPOIS de <c>AddMensagens()</c>,
/// <c>AddManutencao()</c>, <c>AddGarantia()</c>, <c>AddAgenda()</c> e <c>AddOs()</c> — não por
/// dependência de DI (nada aqui exige tipo deles), mas porque a ordem das chamadas é a ordem dos
/// HOOKS DE SEED: os lembretes demo saem de OS entregues, garantias e agendamentos que precisam
/// existir primeiro. As rotas se mapeiam sozinhas pela varredura de <c>IEndpointModule</c>.
///
/// TUDO COM ESCOPO, NADA SINGLETON: cada serviço aqui resolve <c>AppDbContext</c>, que é com escopo.
/// Um singleton cuja fábrica pede serviço de escopo COMPILA e estoura na primeira chamada — e os
/// seis jobs são resolvidos pelo <c>SchedulerWorker</c> da fundação dentro de um escopo por tenant,
/// então também são <c>Scoped</c>.
///
/// Os seis <c>IScheduledJob</c> são o módulo inteiro em funcionamento: sem eles registrados, a tela
/// <c>/lembretes</c> abre vazia para sempre, porque nada gera lembrete automático.
/// </summary>
public static class LembretesModule
{
    public static IServiceCollection AddLembretes(this IServiceCollection services)
    {
        // Único lugar que traduz tipo de lembrete em evento de domínio (ver a classe).
        services.AddScoped<ConstrutorDeEventosDeLembrete>();
        services.AddScoped<IReminderService, ReminderService>();

        // Regras de tempo (NOTIFICACOES §6–7), executadas pelo SchedulerWorker da fundação:
        //   maintenance.due          → lote diário das 09:00, um aviso por veículo, 30 dias de recorrência
        //   post_delivery.follow_up  → FollowUpDelayDays após a entrega, 1×/OS
        //   warranty.expiring        → lê IWarrantyService.AVencerAsync (janela de 15 dias), 1×/garantia
        //   customer.birthday        → 10:00, só se a regra do tenant estiver ligada, 1×/ano
        //   appointment.reminder_24h → 24 h antes, marca Appointment.ReminderSentAt
        //   (odômetro parado)        → tarefa INTERNA, sem mensagem ao cliente (LEM-01)
        services.AddScoped<IScheduledJob, MaintenanceDueJob>();
        services.AddScoped<IScheduledJob, PostDeliveryFollowUpJob>();
        services.AddScoped<IScheduledJob, WarrantyExpiringJob>();
        services.AddScoped<IScheduledJob, BirthdayJob>();
        services.AddScoped<IScheduledJob, AppointmentReminderJob>();
        services.AddScoped<IScheduledJob, MileageStaleJob>();

        // Hook de seed idempotente: a fila de demonstração nasce com conteúdo (PLANO §4.1).
        SeedData.RegistrarHooksLembretes();

        return services;
    }
}
