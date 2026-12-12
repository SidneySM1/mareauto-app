using System.Text.Json;
using MareAuto.Domain.Abstractions;
using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;
using MareAuto.Domain.Events;
using MareAuto.Domain.ServiceOrders;
using MareAuto.Infrastructure.Data;
using MareAuto.Infrastructure.Services.Common;
using MareAuto.Infrastructure.Services.Customers;
using MareAuto.Infrastructure.Services.Maintenance;
using MareAuto.Infrastructure.Services.Messaging;
using MareAuto.Infrastructure.Services.Niveis;
using MareAuto.Infrastructure.Services.Radar;
using MareAuto.Infrastructure.Services.Security;
using MareAuto.Infrastructure.Services.ServiceOrders;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;

namespace MareAuto.Tests.Radar;

/// <summary>
/// Banco e serviços do módulo <c>radar</c> para teste: SQLite em memória com o <c>AppDbContext</c>
/// REAL — mesmas <c>Configuration</c>s, mesmo mapeamento de <c>Guid[]</c> e do <c>SignalsJson</c>.
/// Isso importa aqui mais que em outros módulos: "pular é por usuário" grava um array e o chip de
/// evidência depende do JSON dos sinais sobreviver à ida e volta do banco.
///
/// Os dublês são de PORTA, não de regra: o despachante grava <c>OutboxMessage</c> como o real grava
/// (para o Match poder provar que a mensagem nasceu e que o id voltou para a sugestão), e o
/// <see cref="OsFake"/> cria a <c>ServiceOrder</c> em <c>Contact</c> como <c>ServiceOrderService</c>
/// criaria. O que está sob teste é a decisão do Radar, não a máquina de estados do módulo <c>os</c>,
/// que tem os testes dela.
/// </summary>
public sealed class RadarBanco : IDisposable
{
    private const string Segredo = "segredo-de-teste-com-mais-de-32-caracteres";

    /// <summary>Instante de referência: 07/12/2026, 11:00 UTC (fuso dos testes = UTC).</summary>
    public static readonly DateTime AgoraUtc = new(2026, 12, 7, 11, 0, 0, DateTimeKind.Utc);

    public static readonly DateOnly Hoje = DateOnly.FromDateTime(AgoraUtc);

    public const string Fuso = "UTC";

    public static readonly IConfiguration Config = new ConfigurationBuilder()
        .AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["App:BaseUrl"] = "https://app.mareauto.local",
            ["PublicLinks:Secret"] = Segredo,
        })
        .Build();

    private readonly SqliteConnection _conn;
    private readonly TenantFake _tenant = new();

    public Guid TenantId { get; } = Guid.CreateVersion7();
    public Guid OutroTenantId { get; } = Guid.CreateVersion7();
    public Guid ClienteId { get; private set; }
    public Guid VeiculoId { get; private set; }
    public Guid RecepcaoId { get; private set; }
    public Guid ComercialId { get; private set; }

    /// <summary>Tipos de manutenção semeados, por código (<see cref="MaintenanceTypeCodes"/>).</summary>
    public Dictionary<string, Guid> Tipos { get; } = new(StringComparer.Ordinal);

    /// <summary>Serviços do catálogo semeados, por código de tipo.</summary>
    public Dictionary<string, Guid> ServicosDoCatalogo { get; } = new(StringComparer.Ordinal);

    public RadarBanco(Action<TenantSettings>? ajustarSettings = null, Action<Customer>? ajustarCliente = null,
        Action<Vehicle>? ajustarVeiculo = null)
    {
        _conn = new SqliteConnection("DataSource=:memory:");
        _conn.Open();

        using var db = NovoSemTenant();
        db.Database.EnsureCreated();

        db.Tenants.Add(new Tenant { Id = TenantId, Name = "Oficina Maré", Slug = "mare", Timezone = Fuso, IsActive = true });
        db.Tenants.Add(new Tenant { Id = OutroTenantId, Name = "Outra Oficina", Slug = "outra", Timezone = Fuso, IsActive = true });

        var settings = new TenantSettings { TenantId = TenantId, RadarEnabled = true };
        ajustarSettings?.Invoke(settings);
        db.TenantSettings.Add(settings);
        db.TenantSettings.Add(new TenantSettings { TenantId = OutroTenantId });

        var cliente = new Customer
        {
            TenantId = TenantId,
            Name = "Sidney Mota",
            Phone = "5585988887777",
            PhoneIsWhatsApp = true,
            IsActive = true,
            WhatsAppTransactionalAllowed = true,
            WhatsAppMarketingAllowed = true,
        };
        ajustarCliente?.Invoke(cliente);
        cliente.AtualizarSearchText();
        db.Customers.Add(cliente);
        ClienteId = cliente.Id;

        var veiculo = new Vehicle
        {
            TenantId = TenantId,
            CustomerId = cliente.Id,
            Plate = "ABC1D23",
            PlateFormat = PlateFormat.Mercosul,
            Brand = "Honda",
            Model = "Civic Sed. LXL 1.8 Flex",
            ModelFamily = "Civic",
            ModelYear = 2008,
            FuelType = FuelType.Flex,
            Transmission = Transmission.Automatic,
            CurrentMileage = 146_900,
            MileageUpdatedAt = AgoraUtc.AddDays(-10),
            Status = VehicleStatus.Active,
        };
        ajustarVeiculo?.Invoke(veiculo);
        veiculo.AtualizarSearchText();
        db.Vehicles.Add(veiculo);
        VeiculoId = veiculo.Id;

        var recepcao = new AppUser
        {
            TenantId = TenantId, Name = "Ana Recepção", Email = "ana@mare.local",
            Role = UserRole.Receptionist, IsActive = true, PasswordHash = "hash",
        };
        var comercial = new AppUser
        {
            TenantId = TenantId, Name = "Caio Comercial", Email = "caio@mare.local",
            Role = UserRole.Sales, IsActive = true, PasswordHash = "hash",
        };
        db.AppUsers.AddRange(recepcao, comercial);
        RecepcaoId = recepcao.Id;
        ComercialId = comercial.Id;

        // Tipos de manutenção e um serviço de catálogo por tipo: é assim que a sugestão ganha
        // "serviços sugeridos" com preço, que é o que alimenta a parcela de ticket da pontuação.
        var ordem = 0;
        foreach (var codigo in MaintenanceTypeCodes.Todos)
        {
            var tipo = new MaintenanceType
            {
                TenantId = TenantId,
                Code = codigo,
                Name = NomeDoTipo(codigo),
                DefaultIntervalKm = IntervaloKm(codigo),
                DefaultIntervalMonths = IntervaloMeses(codigo),
                Criticality = Criticidade(codigo),
                RequiresTimingBelt = codigo == MaintenanceTypeCodes.TimingBelt,
                IsActive = true,
                SortOrder = ordem++,
            };
            db.MaintenanceTypes.Add(tipo);
            Tipos[codigo] = tipo.Id;

            var servico = new ServiceCatalogItem
            {
                TenantId = TenantId,
                Code = $"SRV-{codigo}",
                Name = NomeDoTipo(codigo),
                Category = "Manutenção",
                Price = 250m,
                MaintenanceTypeId = tipo.Id,
                IsActive = true,
            };
            db.ServiceCatalogItems.Add(servico);
            ServicosDoCatalogo[codigo] = servico.Id;
        }

        db.SaveChanges();
    }

    private static string NomeDoTipo(string codigo) => codigo switch
    {
        MaintenanceTypeCodes.OilChange => "Troca de óleo e filtro",
        MaintenanceTypeCodes.BrakePads => "Pastilhas de freio",
        MaintenanceTypeCodes.TimingBelt => "Correia dentada",
        MaintenanceTypeCodes.BrakeFluid => "Fluido de freio",
        MaintenanceTypeCodes.Tires => "Pneus",
        MaintenanceTypeCodes.AirFilter => "Filtro de ar",
        MaintenanceTypeCodes.SparkPlugs => "Velas de ignição",
        MaintenanceTypeCodes.Battery => "Bateria",
        MaintenanceTypeCodes.GeneralInspection => "Revisão geral",
        MaintenanceTypeCodes.Alignment => "Alinhamento",
        MaintenanceTypeCodes.Coolant => "Fluido de arrefecimento",
        MaintenanceTypeCodes.TransmissionFluid => "Óleo do câmbio",
        MaintenanceTypeCodes.AccessoryBelt => "Correia de acessórios",
        MaintenanceTypeCodes.AcService => "Revisão do ar-condicionado",
        MaintenanceTypeCodes.Wipers => "Palhetas do limpador",
        MaintenanceTypeCodes.CngInspection => "Inspeção do cilindro de GNV",
        _ => codigo,
    };

    private static int? IntervaloKm(string codigo) => codigo switch
    {
        MaintenanceTypeCodes.BrakeFluid => null,
        MaintenanceTypeCodes.Wipers => null,
        MaintenanceTypeCodes.AcService => null,
        MaintenanceTypeCodes.CngInspection => null,
        MaintenanceTypeCodes.AccessoryBelt => 60_000,
        MaintenanceTypeCodes.TimingBelt => 60_000,
        _ => 10_000,
    };

    private static int? IntervaloMeses(string codigo) => codigo switch
    {
        MaintenanceTypeCodes.BrakePads => null,
        MaintenanceTypeCodes.Tires => null,
        _ => 12,
    };

    private static MaintenanceCriticality Criticidade(string codigo) => codigo switch
    {
        MaintenanceTypeCodes.BrakePads or MaintenanceTypeCodes.BrakeDiscs or MaintenanceTypeCodes.BrakeFluid
            or MaintenanceTypeCodes.Tires or MaintenanceTypeCodes.Shocks or MaintenanceTypeCodes.TimingBelt
            => MaintenanceCriticality.Safety,
        MaintenanceTypeCodes.AcService or MaintenanceTypeCodes.CabinFilter or MaintenanceTypeCodes.Wipers
            => MaintenanceCriticality.Comfort,
        _ => MaintenanceCriticality.Engine,
    };

    // ───────────────────────── Contextos ─────────────────────────

    public AppDbContext NovoSemTenant()
    {
        _tenant.TenantId = null;
        _tenant.UserId = null;
        return Criar();
    }

    public AppDbContext Novo(Guid? usuarioId = null, UserRole? papel = null)
    {
        _tenant.TenantId = TenantId;
        _tenant.UserId = usuarioId;
        _tenant.Role = (papel ?? UserRole.Receptionist).ToString();
        _tenant.UserName = "Usuário Teste";
        return Criar();
    }

    private AppDbContext Criar()
    {
        var opcoes = new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_conn).Options;
        return new AppDbContext(opcoes, _tenant);
    }

    /// <summary>Serviços do módulo ligados a um contexto, como no escopo de uma requisição ou de um tick.</summary>
    public Servicos Montar(AppDbContext db, DateTime? agora = null, KyLlmFake? ia = null)
    {
        var relogio = new RelogioFixo(agora ?? AgoraUtc);
        var despachante = new DespachanteFake(() => db);
        var uow = new UnitOfWork(db, despachante);
        var log = new ActivityLogger(db, new TenantAtualDe(TenantId, RecepcaoId));
        var plano = new PlanoFake(db);
        var registros = new RegistrosFake(db);
        var consentimento = new ConsentimentoFake();
        var dados = new RadarDataLoader(db, plano, relogio);
        var clienteIa = ia ?? new KyLlmFake();
        var textos = new RadarTextService(clienteIa, new RadarFactsBuilder(), new IntegracoesFake(),
            NullLogger<RadarTextService>.Instance);

        // Porta REAL do lado cliente: peso no Radar e modelo de mensagem saem do banco, como em
        // produção. O `RadarMatchService` resolve a porta pelo IServiceProvider, então ela entra aqui.
        var niveis = new TierReader(db);

        var provedor = new ProvedorFake(new Dictionary<Type, object?>
        {
            [typeof(IMaintenanceRecordService)] = registros,
            [typeof(IMaintenancePlanCalculator)] = plano,
            [typeof(IConsentService)] = consentimento,
            [typeof(ITierReader)] = niveis,
        });

        var fila = new RadarQueueService(db, uow, log, provedor, NullLogger<RadarQueueService>.Instance, relogio);
        var gerador = new RadarGenerator(db, dados, new RadarSignalEvaluator(), new RadarScorer(), new RadarSelector(),
            textos, plano, uow, log, NullLogger<RadarGenerator>.Instance, relogio, niveis);

        var os = new OsFake(db, () => relogio.Agora);
        var match = new RadarMatchService(db, os, fila, dados, textos, uow, log,
            new PublicLinkTokens(Segredo), Config, provedor, NullLogger<RadarMatchService>.Instance, relogio);

        return new Servicos(db, uow, despachante, fila, gerador, match, dados, textos, os, registros,
            consentimento, clienteIa, relogio);
    }

    public sealed record Servicos(
        AppDbContext Db,
        IUnitOfWork Uow,
        DespachanteFake Despachante,
        RadarQueueService Fila,
        RadarGenerator Gerador,
        RadarMatchService Match,
        RadarDataLoader Dados,
        RadarTextService Textos,
        OsFake Os,
        RegistrosFake Registros,
        ConsentimentoFake Consentimento,
        KyLlmFake Ia,
        RelogioFixo Relogio);

    // ───────────────────────── Fábricas de cenário ─────────────────────────

    /// <summary>Plano preventivo de um tipo, no status pedido.</summary>
    public MaintenancePlan Plano(AppDbContext db, string codigo, PlanStatus status,
        DateOnly? ultimaEm = null, int? ultimoKm = null, Guid? veiculoId = null)
    {
        var plano = new MaintenancePlan
        {
            TenantId = TenantId,
            VehicleId = veiculoId ?? VeiculoId,
            MaintenanceTypeId = Tipos[codigo],
            LastDoneAt = status == PlanStatus.NoRecord ? null : ultimaEm ?? Hoje.AddMonths(-13),
            LastDoneKm = status == PlanStatus.NoRecord ? null : ultimoKm ?? 136_500,
            LastSource = status == PlanStatus.NoRecord ? LastSource.Unknown : LastSource.ServiceOrder,
            NextDueKm = status == PlanStatus.NoRecord ? null : (ultimoKm ?? 136_500) + 10_000,
            NextDueAt = status == PlanStatus.NoRecord ? null : (ultimaEm ?? Hoje.AddMonths(-13)).AddMonths(12),
            Status = status,
            StatusComputedAt = AgoraUtc,
        };
        db.MaintenancePlans.Add(plano);
        return plano;
    }

    /// <summary>OS entregue (histórico que dá confiança à pontuação).</summary>
    public ServiceOrder OsEntregue(AppDbContext db, int numero, int diasAtras, int? km = null, Guid? veiculoId = null)
    {
        var entregue = AgoraUtc.AddDays(-diasAtras);
        var os = new ServiceOrder
        {
            TenantId = TenantId,
            Number = numero,
            CustomerId = ClienteId,
            VehicleId = veiculoId ?? VeiculoId,
            Status = ServiceOrderStatus.Delivered,
            Origin = ServiceOrderOrigin.WalkIn,
            CustomerComplaint = "Revisão",
            MileageIn = km ?? 140_000,
            MileageOut = km ?? 140_100,
            DeliveredAt = entregue,
            CreatedAt = entregue.AddDays(-1),
            Total = 480m,
        };
        db.ServiceOrders.Add(os);
        return os;
    }

    /// <summary>OS aberta (exclusão 1 de §5.1).</summary>
    public ServiceOrder OsAberta(AppDbContext db, int numero, ServiceOrderStatus status = ServiceOrderStatus.CheckedIn,
        Guid? veiculoId = null)
    {
        var os = new ServiceOrder
        {
            TenantId = TenantId,
            Number = numero,
            CustomerId = ClienteId,
            VehicleId = veiculoId ?? VeiculoId,
            Status = status,
            Origin = ServiceOrderOrigin.WalkIn,
            CustomerComplaint = "Barulho na frente",
            CreatedAt = AgoraUtc.AddDays(-1),
        };
        db.ServiceOrders.Add(os);
        return os;
    }

    /// <summary>Sugestão na fila, com os sinais informados.</summary>
    public RadarSuggestion Sugestao(AppDbContext db, RadarPriority faixa = RadarPriority.High, int score = 350,
        RadarSuggestionStatus status = RadarSuggestionStatus.Queued, Guid? veiculoId = null,
        IReadOnlyList<RadarSignal>? sinais = null, bool enviavel = true, Guid[]? servicos = null,
        DateTime? expiraEm = null, Guid? batchId = null)
    {
        var lista = sinais ?? [new RadarSignal(RadarSignalCodes.OilOverdue, faixa, "Último óleo há 13 meses",
            "136.500 km em 07/11/2025", nameof(MaintenancePlan), Guid.CreateVersion7(), Hoje.AddMonths(-13),
            Tipos[MaintenanceTypeCodes.OilChange], "Troca de óleo e filtro")];

        var sugestao = new RadarSuggestion
        {
            TenantId = TenantId,
            VehicleId = veiculoId ?? VeiculoId,
            CustomerId = ClienteId,
            BatchId = batchId ?? Guid.CreateVersion7(),
            GeneratedAt = AgoraUtc.AddHours(-8),
            Score = score,
            Headline = "Civic 2008 de Sidney: hora do óleo",
            Body = "Troca de óleo vencida. Conferir nível e vazamento.",
            MessagePreview = "Oi Sidney, aqui é da Maré Auto. O óleo do seu Civic 2008 está no prazo de troca. Quer agendar?",
            SuggestedServiceIds = servicos ?? [ServicosDoCatalogo[MaintenanceTypeCodes.OilChange]],
            EstimatedKm = 148_200,
            KmEstimated = true,
            Sendable = enviavel,
            AiFallback = true,
            Status = status,
            ExpiresAt = expiraEm ?? AgoraUtc.AddDays(6),
        };
        sugestao.DefinirSinais(lista);
        sugestao.Score = score;   // DefinirSinais não mexe no score, mas a faixa vem dos sinais
        db.RadarSuggestions.Add(sugestao);
        return sugestao;
    }

    /// <summary>Segundo veículo (e, se pedido, segundo cliente) para testar "um por cliente".</summary>
    public Vehicle OutroVeiculo(AppDbContext db, string placa = "DEF4G56", Guid? clienteId = null,
        string familia = "Gol", int ano = 2015)
    {
        var veiculo = new Vehicle
        {
            TenantId = TenantId,
            CustomerId = clienteId ?? ClienteId,
            Plate = placa,
            PlateFormat = PlateFormat.Mercosul,
            Brand = "Volkswagen",
            Model = $"{familia} 1.0",
            ModelFamily = familia,
            ModelYear = ano,
            FuelType = FuelType.Flex,
            CurrentMileage = 98_000,
            MileageUpdatedAt = AgoraUtc.AddDays(-20),
            Status = VehicleStatus.Active,
        };
        veiculo.AtualizarSearchText();
        db.Vehicles.Add(veiculo);
        return veiculo;
    }

    public Customer OutroCliente(AppDbContext db, string nome = "Marina Lopes", string telefone = "5585977776666")
    {
        var cliente = new Customer
        {
            TenantId = TenantId,
            Name = nome,
            Phone = telefone,
            PhoneIsWhatsApp = true,
            IsActive = true,
            WhatsAppTransactionalAllowed = true,
            WhatsAppMarketingAllowed = true,
        };
        cliente.AtualizarSearchText();
        db.Customers.Add(cliente);
        return cliente;
    }

    /// <summary>Mensagem de marketing já enviada (cooldown do cliente e teto semanal).</summary>
    public OutboxMessage MensagemDeMarketing(AppDbContext db, int diasAtras, Guid? clienteId = null)
    {
        var quando = AgoraUtc.AddDays(-diasAtras);
        var mensagem = new OutboxMessage
        {
            TenantId = TenantId,
            Channel = OutboxChannel.WhatsAppText,
            Destination = "5585988887777",
            Body = "Mensagem anterior",
            EventKey = RadarEventKeys.Matched,
            CustomerId = clienteId ?? ClienteId,
            IsMarketing = true,
            DedupeKey = $"mkt-{Guid.NewGuid():N}",
            Status = OutboxStatus.Sent,
            SentAt = quando,
            ScheduledFor = quando,
            CreatedAt = quando,
        };
        db.OutboxMessages.Add(mensagem);
        return mensagem;
    }

    /// <summary>Regra do catálogo, para o despachante fake saber se o evento sai.</summary>
    public NotificationRule Regra(AppDbContext db, string eventKey, bool ligada = true, bool marketing = false)
    {
        var regra = new NotificationRule
        {
            TenantId = TenantId,
            EventKey = eventKey,
            Enabled = ligada,
            Channels = [nameof(NotificationChannel.InApp)],
            WindowKind = WindowKind.None,
            IsMarketing = marketing,
        };
        db.NotificationRules.Add(regra);
        return regra;
    }

    public void Dispose()
    {
        _conn.Dispose();
        GC.SuppressFinalize(this);
    }

    // ───────────────────────── Dublês ─────────────────────────

    private sealed class TenantFake : ICurrentTenant
    {
        public Guid? TenantId { get; set; }
        public Guid? BranchId { get; set; }
        public Guid? UserId { get; set; }
        public string? Role { get; set; }
        public string? UserName { get; set; }
        public string? Email { get; set; }
        public bool IsAuthenticated => UserId is not null;
    }

    private sealed class TenantAtualDe(Guid tenantId, Guid? userId) : ICurrentTenant
    {
        public Guid? TenantId => tenantId;
        public Guid? BranchId => null;
        public Guid? UserId => userId;
        public string? Role => nameof(UserRole.Receptionist);
        public string? UserName => "Usuário Teste";
        public string? Email => null;
        public bool IsAuthenticated => true;
    }

    public sealed class RelogioFixo(DateTime agora) : TimeProvider
    {
        public DateTime Agora { get; set; } = agora;
        public override DateTimeOffset GetUtcNow() => new(DateTime.SpecifyKind(Agora, DateTimeKind.Utc), TimeSpan.Zero);
    }

    /// <summary>
    /// Dublê do despachante: guarda os eventos e grava a <c>OutboxMessage</c> correspondente no MESMO
    /// contexto, como o <c>NotificationDispatcher</c> real faz dentro do <c>CommitAsync</c>. É o que
    /// permite provar que o Match ligou a sugestão à linha da fila de envio.
    /// </summary>
    public sealed class DespachanteFake(Func<AppDbContext> contexto) : INotificationDispatcher
    {
        public List<IDomainEvent> Eventos { get; } = [];

        /// <summary>Eventos que NÃO geram mensagem ao cliente (só sino) — o padrão.</summary>
        public HashSet<string> ComMensagem { get; } = [RadarEventKeys.Matched];

        public DateTime AgendadaPara { get; set; } = AgoraUtc.AddMinutes(5);

        public Task DispatchAsync(IDomainEvent evento, CancellationToken ct)
        {
            Eventos.Add(evento);
            if (!ComMensagem.Contains(evento.EventKey) || evento.CustomerId is null) return Task.CompletedTask;

            var db = contexto();
            var texto = evento.Variables.TryGetValue("radar.sugestao", out var v) ? v?.ToString() ?? string.Empty : string.Empty;

            db.OutboxMessages.Add(new OutboxMessage
            {
                TenantId = evento.TenantId,
                Channel = OutboxChannel.WhatsAppText,
                Destination = "5585988887777",
                // O rodapé de opt-out é anexado pelo TEMPLATE no real; aqui o fake imita o formato.
                Body = $"{texto} Para não receber sugestões: https://app.mareauto.local/p/optout/xyz",
                EventKey = evento.EventKey,
                EntityType = evento.EntityType,
                EntityId = evento.EntityId,
                CustomerId = evento.CustomerId,
                IsMarketing = true,
                DedupeKey = $"{evento.EventKey}|{evento.EntityId}",
                ScheduledFor = AgendadaPara,
                Status = OutboxStatus.Pending,
            });
            return Task.CompletedTask;
        }

        public int Quantos(string chave) => Eventos.Count(e => e.EventKey == chave);

        public IDomainEvent? Primeiro(string chave) => Eventos.FirstOrDefault(e => e.EventKey == chave);

        public void Limpar() => Eventos.Clear();
    }

    /// <summary>
    /// Calculadora de plano que NÃO recalcula nada: os testes montam o status do plano à mão, que é
    /// o contrato que o Radar consome (RN-30 tem os testes do módulo <c>manutencao</c>).
    /// </summary>
    public sealed class PlanoFake(AppDbContext db) : IMaintenancePlanCalculator
    {
        public int Recalculos { get; private set; }

        public Task<RecalculoDoVeiculo> RecalcularVeiculoAsync(Guid tenantId, Guid vehicleId, bool salvar = true,
            CancellationToken ct = default)
        {
            Recalculos++;
            return Task.FromResult(new RecalculoDoVeiculo(vehicleId, 0, 0, 0, new ProjecaoDeKm(0, 0, false, 0, null)));
        }

        public Task<int> RecalcularTenantAsync(Guid tenantId, CancellationToken ct = default)
        {
            Recalculos++;
            return Task.FromResult(0);
        }

        /// <summary>Projeção simples: km do odômetro + 40/dia desde a última leitura (RN-06 simplificado).</summary>
        public async Task<ProjecaoDeKm> ProjetarAsync(Guid tenantId, Guid vehicleId, CancellationToken ct = default)
        {
            var veiculo = await db.Vehicles.AsNoTracking().FirstOrDefaultAsync(v => v.Id == vehicleId, ct);
            if (veiculo is null) return new ProjecaoDeKm(0, 0, false, 0, null);

            var dias = veiculo.MileageUpdatedAt is { } quando ? (AgoraUtc - quando).Days : 0;
            var projetado = veiculo.CurrentMileage + (dias * 40);
            return new ProjecaoDeKm(projetado, 40, true, veiculo.CurrentMileage,
                veiculo.MileageUpdatedAt is { } d ? DateOnly.FromDateTime(d) : null);
        }
    }

    /// <summary>Registra o declarado do "já fiz fora" de verdade (o teste confere a linha no banco).</summary>
    public sealed class RegistrosFake(AppDbContext db) : IMaintenanceRecordService
    {
        public List<MaintenanceRecord> Criados { get; } = [];

        public Task<IReadOnlyList<MaintenanceRecord>> RegistrarEntregaDeOsAsync(Guid tenantId, Guid vehicleId,
            Guid serviceOrderId, DateOnly entregueEm, int? kmDeSaida,
            IReadOnlyCollection<ItemDeManutencaoExecutado> itens, Guid? registradoPorId = null,
            bool recalcular = true, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<MaintenanceRecord>>([]);

        public Task<MaintenanceRecord> RegistrarAsync(Guid tenantId, Guid vehicleId, Guid maintenanceTypeId,
            DateOnly realizadoEm, int? km = null, RecordSource origem = RecordSource.Declared,
            string? realizadoPor = null, string? observacao = null, string? descricao = null,
            Guid? registradoPorId = null, bool recalcular = true, CancellationToken ct = default)
        {
            var registro = new MaintenanceRecord
            {
                TenantId = tenantId,
                VehicleId = vehicleId,
                MaintenanceTypeId = maintenanceTypeId,
                PerformedAt = realizadoEm,
                Mileage = km,
                Source = origem,
                PerformedBy = realizadoPor,
                Notes = observacao,
                Description = descricao,
                RecordedById = registradoPorId,
            };
            db.MaintenanceRecords.Add(registro);
            Criados.Add(registro);
            return Task.FromResult(registro);
        }

        public async Task<IReadOnlyList<MaintenanceRecord>> RegistrarVariosAsync(Guid tenantId, Guid vehicleId,
            IReadOnlyCollection<Guid> maintenanceTypeIds, DateOnly realizadoEm, int? km = null,
            RecordSource origem = RecordSource.Declared, string? realizadoPor = null, string? observacao = null,
            Guid? registradoPorId = null, bool recalcular = true, CancellationToken ct = default)
        {
            var lista = new List<MaintenanceRecord>();
            foreach (var tipo in maintenanceTypeIds)
                lista.Add(await RegistrarAsync(tenantId, vehicleId, tipo, realizadoEm, km, origem, realizadoPor,
                    observacao, null, registradoPorId, false, ct));
            return lista;
        }
    }

    /// <summary>Consentimento: só registra a revogação/concessão para o teste conferir.</summary>
    public sealed class ConsentimentoFake : IConsentService
    {
        public List<(Guid ClienteId, bool Marketing, bool Concedido)> Decisoes { get; } = [];

        public void SemearNoCadastro(Customer cliente, bool? marketing, ConsentSource origem, Guid? usuarioId,
            string? evidencia, string? ip = null) { }

        public CustomerConsent Registrar(Customer cliente, ConsentChannel canal, ConsentPurpose finalidade,
            bool concedido, ConsentSource origem, string? evidencia, Guid? usuarioId, string? ip = null,
            Guid? aceiteId = null)
        {
            Decisoes.Add((cliente.Id, finalidade == ConsentPurpose.Marketing, concedido));
            if (finalidade == ConsentPurpose.Marketing) cliente.WhatsAppMarketingAllowed = concedido;
            return new CustomerConsent { TenantId = cliente.TenantId, CustomerId = cliente.Id, Channel = canal, Purpose = finalidade, Granted = concedido, Source = origem };
        }

        public void Revogar(Customer cliente, bool marketing, bool transacional, ConsentSource origem,
            string? evidencia, Guid? usuarioId, string? ip = null)
        {
            if (marketing)
            {
                cliente.WhatsAppMarketingAllowed = false;
                Decisoes.Add((cliente.Id, true, false));
            }
            if (transacional) cliente.WhatsAppTransactionalAllowed = false;
        }

        public Task<IReadOnlyList<CustomerConsent>> HistoricoAsync(Guid clienteId, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<CustomerConsent>>([]);

        public Task<ConsentimentoVigente> VigenteAsync(Guid clienteId, ConsentChannel canal, CancellationToken ct) =>
            Task.FromResult(new ConsentimentoVigente(true, false));

        public Task RecalcularFlagsAsync(Customer cliente, CancellationToken ct) => Task.CompletedTask;
    }

    /// <summary>
    /// Porta do módulo <c>os</c>: cria a OS em <c>Contact</c> como o <c>ServiceOrderService</c> real
    /// cria (T01), publicando nada — os eventos <c>service_order.*</c> são do módulo dono e têm os
    /// testes dele. Recusa com <c>os_aberta_para_veiculo</c> quando já existe OS aberta, que é a
    /// regra que o Radar precisa respeitar.
    /// </summary>
    public sealed class OsFake(AppDbContext db, Func<DateTime> agora) : IServiceOrderService
    {
        public int Criadas { get; private set; }
        public int Transicoes { get; private set; }
        public List<ServiceOrderStatus> UltimosDestinos { get; } = [];

        /// <summary>Quando preenchido, a criação falha com este código (teste de erro do módulo `os`).</summary>
        public string? FalharCom { get; set; }

        public async Task<ResultadoDeOs> CriarEmContatoAsync(NovaOsEmContato pedido, CancellationToken ct)
        {
            if (FalharCom is { } code)
                return ResultadoDeOs.Falha(new OsErro(code, "Falha simulada."));

            var aberta = await db.ServiceOrders
                .Where(o => o.VehicleId == pedido.VehicleId
                            && o.Status != ServiceOrderStatus.Delivered
                            && o.Status != ServiceOrderStatus.Cancelled)
                .FirstOrDefaultAsync(ct);

            if (aberta is not null && !pedido.CriarMesmoAssim)
                return ResultadoDeOs.Falha(new OsErro("os_aberta_para_veiculo",
                    $"Este veículo já tem a OS #{aberta.Number} aberta. Abra a OS existente.",
                    OsId: aberta.Id, OsNumero: aberta.Number));

            var numero = (await db.ServiceOrders.MaxAsync(o => (int?)o.Number, ct) ?? 1000) + 1;
            var os = new ServiceOrder
            {
                TenantId = pedido.TenantId,
                Number = numero,
                CustomerId = pedido.CustomerId,
                VehicleId = pedido.VehicleId,
                Status = ServiceOrderStatus.Contact,
                Origin = pedido.Origem,
                QueueRole = pedido.FilaPapel,
                AssignedAgentId = pedido.ResponsavelId,
                RadarSuggestionId = pedido.RadarSuggestionId,
                CustomerComplaint = pedido.Queixa,
                CreatedAt = agora(),
            };
            db.ServiceOrders.Add(os);
            await db.SaveChangesAsync(ct);
            Criadas++;
            return new ResultadoDeOs(os, true, "T01");
        }

        public async Task<ResultadoDeOs> GarantirOsAgendadaAsync(OsDeAgendamento pedido, CancellationToken ct)
        {
            if (pedido.OsId is not { } osId) return ResultadoDeOs.Falha(new OsErro("nao_encontrado", "Sem OS."));

            var os = await db.ServiceOrders.FirstOrDefaultAsync(o => o.Id == osId, ct);
            if (os is null) return ResultadoDeOs.Falha(new OsErro("nao_encontrado", "OS não encontrada."));

            os.Status = ServiceOrderStatus.Scheduled;
            os.AppointmentId = pedido.AppointmentId;
            Transicoes++;
            UltimosDestinos.Add(ServiceOrderStatus.Scheduled);
            return new ResultadoDeOs(os, false, "T04");
        }

        public Task<ResultadoDeEntrada> CriarPelaNovaEntradaAsync(NovaEntrada pedido, CancellationToken ct) =>
            Task.FromResult(ResultadoDeEntrada.Falha(new OsErro("nao_implementado", "Fora do escopo do teste.")));

        public async Task<ResultadoDeTransicao> AplicarTransicaoAsync(PedidoDeTransicao pedido, CancellationToken ct)
        {
            var os = await db.ServiceOrders.FirstOrDefaultAsync(o => o.Id == pedido.OsId, ct);
            if (os is null) return ResultadoDeTransicao.Falha(new OsErro("nao_encontrado", "OS não encontrada."));

            os.Status = pedido.Para;
            if (pedido.Para == ServiceOrderStatus.Cancelled)
            {
                os.CancelledAt = agora();
                os.CancelReason = pedido.Dados.Motivo;
            }
            Transicoes++;
            UltimosDestinos.Add(pedido.Para);
            await db.SaveChangesAsync(ct);
            return new ResultadoDeTransicao(true, os, null, null, []);
        }

        public Task<ResultadoDeTransicao> AplicarEmAsync(ServiceOrder os, ServiceOrderStatus para,
            DadosDaTransicao dados, CancellationToken ct)
        {
            os.Status = para;
            Transicoes++;
            UltimosDestinos.Add(para);
            return Task.FromResult(new ResultadoDeTransicao(true, os, null, null, []));
        }

        public Task<ServiceOrderStateMachine.Fatos> FatosAsync(ServiceOrder os, CancellationToken ct) =>
            Task.FromResult(new ServiceOrderStateMachine.Fatos());

        public Task<IReadOnlyList<ServiceOrderStatus>> TransicoesPermitidasAsync(ServiceOrder os, UserRole? papel,
            CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<ServiceOrderStatus>>([]);

        public Task<OsContexto?> ContextoAsync(Guid tenantId, Guid osId, CancellationToken ct) =>
            Task.FromResult<OsContexto?>(null);

        public Task<ResultadoDeTransicao> AtribuirAsync(Guid tenantId, Guid osId, Guid? mecanicoId, Guid? baiaId,
            Guid? atorId, string? atorNome, uint? rowVersion, CancellationToken ct) =>
            Task.FromResult(new ResultadoDeTransicao(true, null, null, null, []));

        public Task<ResultadoDeTransicao> AlterarPrazoAsync(Guid tenantId, Guid osId, DateTime prazo, string motivo,
            Guid? atorId, string? atorNome, uint? rowVersion, CancellationToken ct) =>
            Task.FromResult(new ResultadoDeTransicao(true, null, null, null, []));

        public Task<bool> AtualizarPagamentoAsync(Guid tenantId, Guid osId, decimal pagoTotal, PaymentStatus situacao,
            CancellationToken ct) => Task.FromResult(true);
    }

    /// <summary>
    /// KyLLM de teste. <see cref="Resposta"/> define o JSON que o "modelo" devolve; os testes de
    /// validação usam respostas propositalmente inválidas (com link, com preço, com três emojis).
    /// </summary>
    public sealed class KyLlmFake : IKyLlmClient
    {
        public bool Configurado { get; set; }
        public string? Resposta { get; set; }
        public string? ErroCodigo { get; set; }
        public int Chamadas { get; private set; }
        public List<string> Prompts { get; } = [];
        public List<AiUseCase> Usos { get; } = [];

        public bool IsConfigured(Guid tenantId) => Configurado;

        public Task<KyLlmResult> CompleteJsonAsync(Guid tenantId, AiUseCase useCase, string system, string user,
            KyLlmOptions opts, CancellationToken ct)
        {
            Chamadas++;
            Prompts.Add(user);
            Usos.Add(useCase);

            if (ErroCodigo is { } erro) return Task.FromResult(KyLlmResult.Indisponivel(erro));
            if (Resposta is null) return Task.FromResult(KyLlmResult.Indisponivel("sem_resposta"));

            var json = JsonDocument.Parse(Resposta);
            return Task.FromResult(new KyLlmResult(true, json, null, 120, 80, 350, false));
        }
    }

    /// <summary>Leitor de integração que devolve a configuração padrão do KyLLM.</summary>
    private sealed class IntegracoesFake : IIntegrationSettingsReader
    {
        public Task<IntegrationSnapshot<TConfig, TSecrets>?> GetAsync<TConfig, TSecrets>(Guid tenantId, string provider,
            CancellationToken ct)
            where TConfig : class, new()
            where TSecrets : class, new() =>
            Task.FromResult<IntegrationSnapshot<TConfig, TSecrets>?>(
                new IntegrationSnapshot<TConfig, TSecrets>(true, new TConfig(), new TSecrets(),
                    IntegrationStatus.Ok, null, null));

        public bool IsConfigured(Guid tenantId, string provider) => true;

        public void Invalidate(Guid tenantId, string provider) { }
    }

    /// <summary><see cref="IServiceProvider"/> mínimo: só o que os serviços do Radar pedem por GetService.</summary>
    private sealed class ProvedorFake(Dictionary<Type, object?> servicos) : IServiceProvider
    {
        public object? GetService(Type serviceType) => servicos.GetValueOrDefault(serviceType);
    }
}
