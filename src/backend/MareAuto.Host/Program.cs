using MareAuto.API.Endpoints;
using MareAuto.API.Endpoints.Auth;
using MareAuto.API.Hospedagem;
using MareAuto.Domain.Abstractions;
using MareAuto.Infrastructure.Data;
using MareAuto.Infrastructure.Data.Seed;
using MareAuto.Infrastructure.Services.Notifications;
using MareAuto.Infrastructure.Workers;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Scalar.AspNetCore;
using Serilog;

// Ponto de entrada do Maré Auto (CONTEXTO §4.7): escolhe O QUE entra; a ordem do pipeline mora em
// MareAuto.API.Hospedagem.Pipeline. Módulos da Fase 1 entram aqui com builder.Services.Add<Modulo>().

Observabilidade.IniciarLogDeArranque();

try
{
    var builder = WebApplication.CreateBuilder(args);
    var isDev = builder.Environment.IsDevelopment();

    builder.ConfigurarLog();

    // ── Banco: PostgreSQL, schema `auto`, histórico de migrations em auto.__EFMigrationsHistory ──
    var connectionString = builder.Configuration.GetConnectionString("Default")
        ?? throw new InvalidOperationException("ConnectionStrings:Default não configurada.");
    builder.Services.AddDbContext<AppDbContext>(opt => opt
        .UseNpgsql(connectionString, n => n.MigrationsHistoryTable("__EFMigrationsHistory", "auto"))
        .ConfigureWarnings(w => w.Ignore(RelationalEventId.PendingModelChangesWarning)));

    // ── Fundação ──
    builder.Services.AddMemoryCache();
    builder.Services.AddHttpClient();
    builder.Services.AddFundacao(builder.Configuration);
    builder.Services.TryAddScoped<INotificationDispatcher, NoopNotificationDispatcher>(); // o módulo `mensagens` substitui
    builder.Services.AddHostedService<SchedulerWorker>();

    // ── Módulos da Fase 1 (integrador): builder.Services.AddEquipe(); AddClientes(); … ──

    // ── Hospedagem ──
    builder.ConfigurarAutenticacao();
    builder.ConfigurarResolucaoDeTenant();
    builder.ConfigurarLimiteDeRequisicoes();
    builder.ConfigurarCors();
    builder.Services.AddOpenApi();

    var app = builder.Build();

    await SeedData.InitializeAsync(app.Services);

    app.UsarPipelinePadrao(isDev);

    if (isDev)
    {
        app.MapOpenApi();                 // /openapi/v1.json
        app.MapScalarApiReference();      // /scalar/v1
    }

    app.MapearSaude();
    app.MapearModulos("mare-auto", [typeof(IEndpointModule).Assembly]);

    app.Run();
}
catch (Exception ex) when (ex is not HostAbortedException)
{
    Log.Fatal(ex, "O Maré Auto terminou inesperadamente.");
    throw;
}
finally
{
    Log.CloseAndFlush();
}
