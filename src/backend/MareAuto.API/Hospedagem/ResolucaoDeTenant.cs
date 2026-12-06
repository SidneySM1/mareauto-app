using MareAuto.Domain.Abstractions;
using MareAuto.Infrastructure.Services.Common;

namespace MareAuto.API.Hospedagem;

/// <summary>
/// Registra o <see cref="ICurrentTenant"/> (CONTEXTO §4.3): por escopo, lendo os claims do
/// <c>HttpContext</c> quando há requisição; fora dela (workers/seed) nasce vazio e o chamador
/// recorta com <see cref="CurrentTenant.Definir"/>. O <c>AppDbContext</c> recebe a interface e
/// o <c>SchedulerWorker</c> a classe concreta, por isso os dois registros.
/// </summary>
public static class ResolucaoDeTenant
{
    public static void ConfigurarResolucaoDeTenant(this WebApplicationBuilder builder)
    {
        builder.Services.AddHttpContextAccessor();
        builder.Services.AddScoped<CurrentTenant>(sp => new CurrentTenant(sp.GetRequiredService<IHttpContextAccessor>()));
        builder.Services.AddScoped<ICurrentTenant>(sp => sp.GetRequiredService<CurrentTenant>());
    }
}
