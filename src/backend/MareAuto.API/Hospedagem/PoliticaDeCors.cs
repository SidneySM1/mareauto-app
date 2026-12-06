namespace MareAuto.API.Hospedagem;

/// <summary>
/// CORS para o front em desenvolvimento (Vite 5173/5174, preview 4173, 3000). Em produção o nginx
/// serve front e API na mesma origem e a política não é aplicada; <c>Cors:Origins</c> acrescenta
/// origens quando preciso.
/// </summary>
public static class PoliticaDeCors
{
    public const string Nome = "Front";

    private static readonly string[] OrigensPadrao =
    [
        "http://localhost:5173", "http://127.0.0.1:5173",
        "http://localhost:5174", "http://127.0.0.1:5174",
        "http://localhost:4173", "http://127.0.0.1:4173",
        "http://localhost:3000", "http://127.0.0.1:3000",
    ];

    public static void ConfigurarCors(this WebApplicationBuilder builder)
    {
        var extras = builder.Configuration.GetSection("Cors:Origins").Get<string[]>() ?? [];
        var origens = OrigensPadrao.Concat(extras.Where(o => !string.IsNullOrWhiteSpace(o)).Select(o => o.TrimEnd('/')))
            .Distinct(StringComparer.OrdinalIgnoreCase).ToArray();

        builder.Services.AddCors(opt => opt.AddPolicy(Nome, p => p
            .WithOrigins(origens)
            .AllowAnyHeader()
            .AllowAnyMethod()
            .AllowCredentials()
            .WithExposedHeaders("Content-Disposition", "Retry-After")));
    }
}
