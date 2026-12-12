using MareAuto.API.Endpoints;
using MareAuto.API.Endpoints.Auditoria;
using MareAuto.API.Endpoints.Auth;
using MareAuto.API.Endpoints.Busca;
using MareAuto.API.Endpoints.Catalogo;
using MareAuto.API.Endpoints.Portfolio;
using MareAuto.API.Endpoints.Clientes;
using MareAuto.API.Endpoints.Configuracoes;
using MareAuto.API.Endpoints.Equipe;
using MareAuto.API.Endpoints.Estoque;
using MareAuto.API.Endpoints.Execucao;
using MareAuto.API.Endpoints.Financeiro;
using MareAuto.API.Endpoints.Garantia;
using MareAuto.API.Endpoints.Ia;
using MareAuto.API.Endpoints.Integracoes;
using MareAuto.API.Endpoints.Lembretes;
using MareAuto.API.Endpoints.Agenda;
using MareAuto.API.Endpoints.Manutencao;
using MareAuto.API.Endpoints.Mensagens;
using MareAuto.API.Endpoints.Orcamento;
using MareAuto.API.Endpoints.Niveis;
using MareAuto.API.Endpoints.NiveisEquipe;
using MareAuto.API.Endpoints.Os;
using MareAuto.API.Endpoints.Tecnico;
using MareAuto.API.Endpoints.Pesquisa;
using MareAuto.API.Endpoints.Radar;
using MareAuto.API.Endpoints.Relatorios;
using MareAuto.API.Endpoints.Vehicles;
using MareAuto.API.Hospedagem;
using MareAuto.Domain.Abstractions;
using MareAuto.Infrastructure.Data;
using MareAuto.Infrastructure.Data.Seed;
using MareAuto.Infrastructure.Services.Integracao;
using MareAuto.Infrastructure.Services.Notifications;
using MareAuto.Infrastructure.Services.Schedule;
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

    // ── Módulos da Fase 1 ────────────────────────────────────────────────────
    //
    // A ORDEM AQUI É A ORDEM DOS HOOKS DE SEED, e só por isso ela importa: cada
    // Add<Modulo>() empilha o que semear no provisionamento de uma oficina e no
    // tenant de demonstração. Então `veiculos` vem depois de `clientes` (carro
    // precisa de dono) e `manutencao` depois dos dois (o plano preventivo é
    // recalculado a partir dos veículos e do histórico).
    //
    // Fora do seed, os módulos não dependem da ordem: as rotas entram pela
    // varredura de IEndpointModule e quem precisa de outro resolve por interface.
    builder.Services.AddIntegracoes(builder.Configuration);
    builder.Services.AddMensagens();   // substitui o NoopNotificationDispatcher acima
    builder.Services.AddEquipe();
    builder.Services.AddClientes();
    builder.Services.AddVeiculos();
    // Manutenção ANTES do catálogo: o catálogo liga cada serviço ao seu tipo de manutenção pelo
    // código, e para isso os 23 tipos têm de existir. O plano em si é calculado no fim de tudo,
    // fora da fila de hooks — ver SeedData.RecalcularPlanoPreventivoAsync.
    builder.Services.AddManutencao();
    builder.Services.AddCatalogo();
    builder.Services.AddPortfolio();
    builder.Services.AddOs();
    // O adaptador vem ANTES de AddAgenda: a agenda registra a implementação neutra com
    // TryAddScoped, que então não faz nada. Registrar depois também funcionaria (o último vence),
    // mas assim a intenção fica escrita na ordem.
    builder.Services.AddScoped<IAgendaServiceOrderPort, AgendaParaOs>();
    builder.Services.AddAgenda();
    builder.Services.AddPesquisa();    // depois de AddOs: as pesquisas demo saem de OS entregues
    // Onda 2b. Os três dependem de OS e catálogo já semeados: o orçamento demo precisa de OS com
    // itens do catálogo, a execução pendura apontamento e pedido de peça nessas OS, e a garantia
    // nasce das OS entregues. Trocar a ordem aqui não quebra rota nenhuma, só esvazia o demo.
    builder.Services.AddOrcamento();
    // Estoque ANTES da execução, e só por causa do seed: o demo da execução cria um pedido de peça
    // e procura a peça no catálogo para ligar nele. O catálogo não semeia peça nenhuma (quem semeia
    // é o estoque), então, com a ordem invertida, o pedido caía em texto livre e a fila do
    // estoquista nascia vazia no demo — justamente a tela que o módulo existe para mostrar.
    builder.Services.AddEstoque();
    builder.Services.AddExecucao();
    builder.Services.AddGarantia();
    builder.Services.AddFinanceiro();  // pagamentos demo saem das OS já entregues
    // Último dos de produto: os lembretes demo saem de planos preventivos, garantias e OS
    // entregues, então tudo isso tem de existir antes.
    builder.Services.AddLembretes();
    // Onda 2d. `configuracoes` e `estoque` consomem serviços da `execucao`; `radar` consome a OS,
    // os veículos e o KyLLM; `relatorios` lê de todo mundo, então vem por último.
    builder.Services.AddConfiguracoes();
    builder.Services.AddIa();          // IA-01/02/03 sobre a OS; depende só de AddIntegracoes()
    builder.Services.AddRadar();
    builder.Services.AddRelatorios();
    builder.Services.AddBusca();       // depois de AddClientes: reusa o ICustomerSearchService de lá
    builder.Services.AddAuditoria();

    // Níveis (NIVEIS.md), os dois lados. A ORDEM importa: cada lado registra a porta real
    // (`ITierReader`, `ITeamLevelReader`) e os consumidores registram a NEUTRA com `TryAdd`. Se a
    // neutra entrar primeiro, ela ganha e nenhum selo aparece — sem erro nenhum, que é o pior tipo
    // de falha. Por isso os dois `Add` vêm aqui, antes de qualquer `…Neutro()`.
    builder.Services.AddNiveisCliente();
    builder.Services.AddNiveisEquipe();

    // O hook de seed dos níveis é do INTEGRADOR (os dois lados compartilham a ordem: a régua no
    // provisionamento, o recálculo depois de TUDO), então quem registra é aqui e não o `Add` de um
    // dos lados — ver SeedData.Niveis.cs.
    SeedData.RegistrarHooksNiveis();

    builder.Services.AddTecnico();     // biblioteca técnica (só link); sem flag, sem worker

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
    // "Body was inferred but the method does not allow inferred body parameters" é o erro mais
    // enganoso que este projeto produz, e ele volta a cada onda de módulos novos: as rotas entram
    // pela VARREDURA de IEndpointModule, mas os serviços só existem se alguém chamou
    // Add<Modulo>() aqui em cima. Faltando o registro, o ASP.NET não reconhece o parâmetro como
    // serviço, assume que é corpo da requisição e recusa a rota GET — e a mensagem fala do
    // PARÂMETRO, nunca do módulo, então a pessoa vai caçar no lugar errado. O build não pega: isto
    // só aparece ao montar o pipeline.
    if (ex.Message.Contains("Body was inferred", StringComparison.Ordinal))
    {
        Log.Fatal(ex, "O Maré Auto não subiu. Quase sempre é um Add<Modulo>() faltando em Program.cs: "
            + "o parâmetro citado acima é um SERVIÇO que ninguém registrou, e o ASP.NET o tomou por corpo da "
            + "requisição. Confira se todo IEndpointModule em MareAuto.API/Endpoints tem o seu Add<Modulo>() chamado.");
        throw;
    }

    Log.Fatal(ex, "O Maré Auto terminou inesperadamente.");
    throw;
}
finally
{
    Log.CloseAndFlush();
}
