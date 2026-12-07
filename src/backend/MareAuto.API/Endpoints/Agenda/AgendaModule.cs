using MareAuto.Domain.Abstractions;
using MareAuto.Infrastructure.Data.Seed;
using MareAuto.Infrastructure.Services.Schedule;
using MareAuto.Infrastructure.Services.Schedule.Jobs;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace MareAuto.API.Endpoints.Agenda;

/// <summary>
/// Registro de DI do módulo agenda (PLANO §3: cada módulo expõe <c>Add&lt;Modulo&gt;()</c>; o
/// integrador chama em <c>Program.cs</c>).
///
/// Registra a disponibilidade (conflitos e slots), o serviço de agendamento, o
/// <see cref="DailyAgendaJob"/> como <see cref="IScheduledJob"/> — quem executa é o
/// <c>SchedulerWorker</c> da fundação, então NÃO há worker próprio aqui — e os hooks de seed
/// (baias e horário padrão por tenant; 2 agendamentos no demo).
///
/// A porta para o módulo <c>os</c> entra com <c>TryAddScoped</c>: enquanto o adaptador do integrador
/// não existir, vale a <see cref="AgendaServiceOrderPortIndisponivel"/>; quando existir, basta
/// registrá-lo ANTES (ou com <c>Replace</c>) e esta linha não faz nada.
///
/// Tudo com escopo — nada de singleton resolvendo <c>AppDbContext</c>, que compila e explode na
/// primeira chamada (armadilha paga na Onda 1).
///
/// As rotas não precisam de nada aqui: o <c>MapeamentoDeModulos</c> da fundação varre o assembly e
/// mapeia todo <c>IEndpointModule</c>.
/// </summary>
public static class AgendaModule
{
    public static IServiceCollection AddAgenda(this IServiceCollection services)
    {
        services.AddScoped<IAvailabilityService, AvailabilityService>();
        services.AddScoped<IAppointmentService, AppointmentService>();

        // Link público de agendamento (AGE-06): a configuração (tela de Configurações) e a página
        // anônima /p/agendar/{token}. Escopo, como todo o resto — os dois leem AppDbContext.
        services.AddScoped<IPublicBookingSettingsService, PublicBookingSettingsService>();
        services.AddScoped<IPublicBookingService, PublicBookingService>();

        // Padrão até o módulo `os` ser ligado (ver IAgendaServiceOrderPort).
        services.TryAddScoped<IAgendaServiceOrderPort, AgendaServiceOrderPortIndisponivel>();

        // team.daily_agenda às 07:30 do fuso da oficina (NOTIFICACOES §6; AGE-05).
        services.AddScoped<IScheduledJob, DailyAgendaJob>();

        // Baias + 7 dias de WorkingHours por tenant; 2 agendamentos futuros no tenant demo.
        SeedData.RegistrarHooksAgenda();

        return services;
    }
}
