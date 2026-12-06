using MareAuto.Infrastructure.Data.Seed;

namespace MareAuto.API.Endpoints.Equipe;

/// <summary>
/// Registro de DI do módulo <c>equipe</c> (PLANO §3): o integrador chama <c>services.AddEquipe()</c>
/// em <c>Program.cs</c>. O módulo não tem serviço com estado — as regras são estáticas e puras
/// (<c>Infrastructure/Services/Team/TeamRules.cs</c>) e as rotas são mapeadas pela varredura de
/// <see cref="IEndpointModule"/>. O que precisa de registro é o hook de seed do tenant de demonstração.
/// </summary>
public static class EquipeModule
{
    private static bool _registrado;

    public static IServiceCollection AddEquipe(this IServiceCollection services)
    {
        // A lista de hooks é estática: chamar AddEquipe() duas vezes (teste + host) não pode semear duas vezes.
        if (!_registrado)
        {
            _registrado = true;
            SeedData.Demo.Add(SeedData.SeedEquipeDemoAsync);
        }
        return services;
    }
}
