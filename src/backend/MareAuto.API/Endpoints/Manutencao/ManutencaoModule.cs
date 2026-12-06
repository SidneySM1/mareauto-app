using MareAuto.Infrastructure.Data.Seed;
using MareAuto.Infrastructure.Services.Maintenance;
using MareAuto.Infrastructure.Workers;

namespace MareAuto.API.Endpoints.Manutencao;

/// <summary>
/// Registro de DI do módulo manutenção (PLANO §3: cada módulo expõe <c>Add&lt;Modulo&gt;()</c>; o
/// integrador chama em <c>Program.cs</c>). Registra a porta de leitura do veículo, a calculadora do
/// plano (RN-30), o serviço de registros, os hooks de seed (23 tipos de DOMINIO §6) e o
/// <see cref="MaintenanceWorker"/> das 02:00.
///
/// As rotas não precisam de nada aqui: o <c>MapeamentoDeModulos</c> da fundação varre o assembly e
/// mapeia todo <c>IEndpointModule</c>.
/// </summary>
public static class ManutencaoModule
{
    public static IServiceCollection AddManutencao(this IServiceCollection services)
    {
        services.AddScoped<IVehicleMaintenanceData, VehicleMaintenanceData>();
        services.AddScoped<IMaintenancePlanCalculator, MaintenancePlanCalculator>();
        services.AddScoped<IMaintenanceRecordService, MaintenanceRecordService>();

        // 23 MaintenanceType por tenant (PLANO §4.1) + recálculo dos planos no tenant demo.
        SeedData.RegistrarHooksManutencao();

        services.AddHostedService<MaintenanceWorker>();
        return services;
    }
}
