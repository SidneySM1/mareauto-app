using System.Reflection;
using Serilog;

namespace MareAuto.API.Endpoints;

/// <summary>
/// Varre os assemblies dados e mapeia todo <see cref="IEndpointModule"/> concreto, em ordem estável
/// (nome completo), para conflitos de rota aparecerem sempre do mesmo jeito. Imprime quantos módulos
/// mapeou: uma varredura incompleta sobe "saudável" com metade das rotas inexistentes, e esse número
/// é o único sintoma. Módulo que falha ao mapear derruba o arranque de propósito.
/// </summary>
public static class MapeamentoDeModulos
{
    public static IEndpointRouteBuilder MapearModulos(this IEndpointRouteBuilder app, string quem, Assembly[] assemblies)
    {
        var contrato = typeof(IEndpointModule);
        var distintos = assemblies.Distinct().ToArray();

        var tipos = distintos
            .SelectMany(a => a.GetTypes())
            .Where(t => contrato.IsAssignableFrom(t) && t is { IsAbstract: false, IsInterface: false, IsClass: true })
            .OrderBy(t => t.FullName, StringComparer.Ordinal)
            .ToArray();

        var log = Log.ForContext("SourceContext", "MareAuto.API.Endpoints");
        log.Information("Endpoints de {Produto}: {Qtd} módulo(s) em {Assemblies} assembly(ies).", quem, tipos.Length, distintos.Length);

        foreach (var tipo in tipos)
        {
            try
            {
                var modulo = (IEndpointModule)Activator.CreateInstance(tipo)!;
                modulo.MapEndpoints(app);
                log.Debug("Módulo mapeado: {Modulo}", tipo.FullName);
            }
            catch (Exception ex)
            {
                log.Error(ex, "Falha ao mapear o módulo {Modulo}", tipo.FullName);
                throw;
            }
        }

        return app;
    }
}
