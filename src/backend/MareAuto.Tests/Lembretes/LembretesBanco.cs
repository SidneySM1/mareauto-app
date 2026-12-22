using MareAuto.Domain.Abstractions;
using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;
using MareAuto.Domain.Events;
using MareAuto.Infrastructure.Data;
using MareAuto.Infrastructure.Services.Common;
using MareAuto.Infrastructure.Services.Messaging;
using MareAuto.Infrastructure.Services.Reminders;
using MareAuto.Infrastructure.Services.Security;
using MareAuto.Infrastructure.Services.Warranties;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;

namespace MareAuto.Tests.Lembretes;

/// <summary>
/// Banco e serviços do módulo <c>lembretes</c> para teste: SQLite em memória com o
/// <c>AppDbContext</c> REAL — mesmas <c>Configuration</c>s e, principalmente, o mesmo índice único
/// <c>(tenant_id, dedupe_key)</c>, que é a terceira camada de dedupe e precisa ser testada de
/// verdade, não simulada.
///
/// O despachante é um dublê que GRAVA <c>OutboxMessage</c> como o real grava (NOTIFICACOES §7): é a
/// única forma de provar que um lembrete cuja mensagem foi SUPRIMIDA continua na fila com o motivo
/// visível — comportamento que depende da linha do outbox existir. <see cref="Suprimir"/> escolhe o
/// cenário sem o módulo <c>mensagens</c> entrar no teste.
/// </summary>
public sealed class LembretesBanco : IDisposable
{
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

    /// <summary>
    /// Dublê do despachante: guarda os eventos e grava a <c>OutboxMessage</c> correspondente no MESMO
    /// contexto, como o <c>NotificationDispatcher</c> real faz dentro do <c>CommitAsync</c>.
    /// </summary>
    public sealed class DespachanteFake : INotificationDispatcher
    {
        private readonly Func<AppDbContext> _contexto;

        public DespachanteFake(Func<AppDbContext> contexto) => _contexto = contexto;

        public List<IDomainEvent> Eventos { get; } = [];

        /// <summary>Quando preenchido, a mensagem nasce <c>Suppressed</c> com este motivo.</summary>
        public SuppressedReason? Suprimir { get; set; }

        /// <summary>Falso simula evento sem regra no catálogo: nenhuma mensagem é gravada.</summary>
        public bool GravaMensagem { get; set; } = true;

        /// <summary>Horário que a janela de envio devolveria.</summary>
        public DateTime AgendadaPara { get; set; } = new(2026, 12, 7, 11, 0, 0, DateTimeKind.Utc);

        public Task DispatchAsync(IDomainEvent evento, CancellationToken ct)
        {
            Eventos.Add(evento);
            if (!GravaMensagem) return Task.CompletedTask;

            var db = _contexto();
            db.OutboxMessages.Add(new OutboxMessage
            {
                TenantId = evento.TenantId,
                Channel = OutboxChannel.WhatsAppText,
                Destination = "5585988887777",
                Body = $"[{evento.EventKey}] mensagem de teste",
                EventKey = evento.EventKey,
                EntityType = evento.EntityType,
                EntityId = evento.EntityId,
                CustomerId = evento.CustomerId,
                DedupeKey = DedupePolicy.Chave(evento.TenantId, evento.EventKey, evento.EntityType,
                    evento.EntityId, "5585988887777", nameof(NotificationChannel.WhatsAppCustomer)),
                ScheduledFor = AgendadaPara,
                Status = Suprimir is null ? OutboxStatus.Pending : OutboxStatus.Suppressed,
                SuppressedReason = Suprimir,
            });
            return Task.CompletedTask;
        }

        public int Quantos(string chave) => Eventos.Count(e => e.EventKey == chave);

        public IDomainEvent? Primeiro(string chave) => Eventos.FirstOrDefault(e => e.EventKey == chave);

        public void Limpar() => Eventos.Clear();
    }

    /// <summary>Porta do orçamento sempre vazia: a garantia do teste é criada à mão.</summary>
    private sealed class PortaVazia : IGarantiaQuotePort
    {
        public bool OrcamentoDisponivel => true;

        public Task<IReadOnlyList<ItemEntregue>> ItensParaGarantiaAsync(Guid tenantId, Guid osId, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<ItemEntregue>>([]);

        public Task<IReadOnlyList<ItemEntregue>> ItensCobertosAsync(Guid tenantId, Guid osId, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<ItemEntregue>>([]);
    }

    /// <summary><see cref="IServiceProvider"/> mínimo: só o que o <c>WarrantyExpiringJob</c> pede.</summary>
    public sealed class ProvedorFake : IServiceProvider
    {
        private readonly IWarrantyService? _garantias;

        public ProvedorFake(IWarrantyService? garantias) => _garantias = garantias;

        public object? GetService(Type serviceType) =>
            serviceType == typeof(IWarrantyService) ? _garantias : null;
    }

    public sealed class RelogioFixo : TimeProvider
    {
        public DateTime Agora { get; set; }
        public RelogioFixo(DateTime agora) => Agora = agora;
        public override DateTimeOffset GetUtcNow() => new(DateTime.SpecifyKind(Agora, DateTimeKind.Utc), TimeSpan.Zero);
    }

    private const string Segredo = "segredo-de-teste-com-mais-de-32-caracteres";

    /// <summary>
    /// Instante de referência de todos os testes: 06/12/2026, 09:30 UTC. Está DENTRO da janela do
    /// lote diário (09:00–10:00 — <c>HorariosDeLembrete.HorarioDoLote</c>), porque é o que os jobs de
    /// lote exigem para fazer qualquer coisa. O aniversário dispara às 10:00, então os testes dele
    /// usam <see cref="HoraDoAniversario"/>.
    /// </summary>
    public static readonly DateTime AgoraUtc = new(2026, 12, 6, 9, 30, 0, DateTimeKind.Utc);

    /// <summary>Dentro da janela das 10:00 do <c>BirthdayJob</c>.</summary>
    public static readonly DateTime HoraDoAniversario = new(2026, 12, 6, 10, 15, 0, DateTimeKind.Utc);

    /// <summary>Fuso dos testes: UTC, para <c>localNow</c> ser igual a <c>AgoraUtc</c> e a aritmética ser óbvia.</summary>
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
    public Guid TipoDeManutencaoId { get; private set; }

    public LembretesBanco(Action<TenantSettings>? ajustarSettings = null, Action<Customer>? ajustarCliente = null)
    {
        _conn = new SqliteConnection("DataSource=:memory:");
        _conn.Open();

        using var db = NovoSemTenant();
        db.Database.EnsureCreated();

        db.Tenants.Add(new Tenant { Id = TenantId, Name = "Oficina Maré", Slug = "mare", Timezone = Fuso, IsActive = true });
        db.Tenants.Add(new Tenant { Id = OutroTenantId, Name = "Outra Oficina", Slug = "outra", Timezone = Fuso, IsActive = true });

        var settings = new TenantSettings { TenantId = TenantId };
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
            BirthDate = new DateOnly(1985, 12, 6),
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
            CurrentMileage = 146_900,
            MileageUpdatedAt = AgoraUtc.AddDays(-10),
            Status = VehicleStatus.Active,
        };
        veiculo.AtualizarSearchText();
        db.Vehicles.Add(veiculo);
        VeiculoId = veiculo.Id;

        var recepcao = new AppUser
        {
            TenantId = TenantId,
            Name = "Recepção Teste",
            Email = "recepcao@mare.local",
            Role = UserRole.Receptionist,
            IsActive = true,
            PasswordHash = "hash",
        };
        db.AppUsers.Add(recepcao);
        RecepcaoId = recepcao.Id;

        var tipo = new MaintenanceType
        {
            TenantId = TenantId,
            Code = MaintenanceTypeCodes.OilChange,
            Name = "Troca de óleo e filtro",
            DefaultIntervalKm = 10_000,
            DefaultIntervalMonths = 12,
            Criticality = MaintenanceCriticality.Engine,
            IsActive = true,
        };
        db.MaintenanceTypes.Add(tipo);
        TipoDeManutencaoId = tipo.Id;

        db.SaveChanges();
    }

    /// <summary>Contexto sem recorte (seed/worker antes de escolher o tenant).</summary>
    public AppDbContext NovoSemTenant()
    {
        _tenant.TenantId = null;
        _tenant.UserId = null;
        return Criar();
    }

    /// <summary>Contexto recortado no tenant de teste, como numa requisição autenticada.</summary>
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
    public Servicos Montar(AppDbContext db, DateTime? agora = null, SuppressedReason? suprimir = null)
    {
        var relogio = new RelogioFixo(agora ?? AgoraUtc);
        var despachante = new DespachanteFake(() => db) { Suprimir = suprimir };
        var uow = new UnitOfWork(db, despachante);
        var log = new ActivityLogger(db, new TenantAtualDe(TenantId));
        var construtor = new ConstrutorDeEventosDeLembrete(db, new PublicLinkTokens(Segredo), Config);
        var servico = new ReminderService(db, uow, construtor, log, NullLogger<ReminderService>.Instance, relogio);
        // O RELÓGIO VAI JUNTO. Sem ele o serviço olhava `DateTime.UtcNow` enquanto o job olhava
        // o relógio fixo, e os dois só concordavam enquanto a data real fosse anterior à do
        // cenário — o teste quebrou sozinho em 21/12/2026, sem ninguém tocar no código.
        var garantias = new WarrantyService(db, log, new PortaVazia(), NullLogger<WarrantyService>.Instance, relogio);

        return new Servicos(db, uow, despachante, servico, construtor, garantias, relogio);
    }

    public sealed record Servicos(
        AppDbContext Db,
        IUnitOfWork Uow,
        DespachanteFake Despachante,
        IReminderService Lembretes,
        ConstrutorDeEventosDeLembrete Eventos,
        IWarrantyService Garantias,
        RelogioFixo Relogio);

    // ───────────────────────── Fábricas de cenário ─────────────────────────

    /// <summary>Plano preventivo vencido (ou vencendo) do veículo padrão.</summary>
    public MaintenancePlan Plano(AppDbContext db, PlanStatus status = PlanStatus.Overdue,
        Guid? veiculoId = null, Guid? tipoId = null, int? proximoKm = null, DateOnly? proximoEm = null)
    {
        var plano = new MaintenancePlan
        {
            TenantId = TenantId,
            VehicleId = veiculoId ?? VeiculoId,
            MaintenanceTypeId = tipoId ?? TipoDeManutencaoId,
            IntervalKm = 10_000,
            IntervalMonths = 12,
            LastDoneKm = 136_000,
            LastDoneAt = new DateOnly(2025, 11, 1),
            LastSource = LastSource.ServiceOrder,
            NextDueKm = proximoKm ?? 146_000,
            NextDueAt = proximoEm ?? new DateOnly(2026, 11, 1),
            Status = status,
            StatusComputedAt = AgoraUtc,
        };
        db.MaintenancePlans.Add(plano);
        return plano;
    }

    /// <summary>OS entregue há <paramref name="diasAtras"/> dias.</summary>
    public ServiceOrder OsEntregue(AppDbContext db, int numero, int diasAtras, Guid? veiculoId = null)
    {
        var entregueEm = AgoraUtc.AddDays(-diasAtras);
        var os = new ServiceOrder
        {
            TenantId = TenantId,
            Number = numero,
            CustomerId = ClienteId,
            VehicleId = veiculoId ?? VeiculoId,
            Status = ServiceOrderStatus.Delivered,
            Origin = ServiceOrderOrigin.WalkIn,
            CustomerComplaint = "Revisão",
            MileageIn = 146_800,
            MileageOut = 146_900,
            DeliveredAt = entregueEm,
            CreatedAt = entregueEm.AddDays(-1),
        };
        db.ServiceOrders.Add(os);
        return os;
    }

    /// <summary>Garantia vigente que vence em <paramref name="diasParaVencer"/> dias.</summary>
    public ServiceWarranty Garantia(AppDbContext db, int diasParaVencer, Guid? osId = null)
    {
        var hoje = DateOnly.FromDateTime(AgoraUtc);
        var garantia = new ServiceWarranty
        {
            TenantId = TenantId,
            ServiceOrderId = osId ?? Guid.CreateVersion7(),
            QuoteItemId = Guid.CreateVersion7(),
            VehicleId = VeiculoId,
            CustomerId = ClienteId,
            Description = "Troca das pastilhas de freio",
            StartsAt = hoje.AddDays(-80),
            StartKm = 140_000,
            EndsAt = hoje.AddDays(diasParaVencer),
            EndKm = null,
            Status = WarrantyStatus.Active,
        };
        db.ServiceWarranties.Add(garantia);
        return garantia;
    }

    /// <summary>Agendamento marcado para N horas à frente (hora local = UTC nos testes).</summary>
    public Appointment Agendamento(AppDbContext db, double horas, AppointmentStatus status = AppointmentStatus.Scheduled,
        bool comCliente = true)
    {
        var inicio = AgoraUtc.AddHours(horas);
        var agendamento = new Appointment
        {
            TenantId = TenantId,
            CustomerId = comCliente ? ClienteId : null,
            VehicleId = comCliente ? VeiculoId : null,
            ContactName = comCliente ? null : "Rapaz do Gol prata",
            ContactPhone = comCliente ? null : "5585977776666",
            Date = DateOnly.FromDateTime(inicio),
            StartTime = TimeOnly.FromDateTime(inicio),
            EndTime = TimeOnly.FromDateTime(inicio.AddHours(1)),
            Status = status,
            Reason = "Revisão de 150 mil",
            EstimatedMinutes = 60,
            Source = AppointmentSource.Phone,
        };
        db.Appointments.Add(agendamento);
        return agendamento;
    }

    /// <summary>A regra do catálogo de um evento, para o <c>BirthdayJob</c> poder ser ligado/desligado.</summary>
    public NotificationRule Regra(AppDbContext db, string eventKey, bool ligada)
    {
        var regra = new NotificationRule
        {
            TenantId = TenantId,
            EventKey = eventKey,
            Enabled = ligada,
            Channels = [nameof(NotificationChannel.WhatsAppCustomer)],
            WindowKind = WindowKind.Customer,
            IsMarketing = true,
        };
        db.NotificationRules.Add(regra);
        return regra;
    }

    /// <summary><see cref="ICurrentTenant"/> fixo, para o <c>ActivityLogger</c> ter tenant fora de requisição.</summary>
    private sealed class TenantAtualDe(Guid tenantId) : ICurrentTenant
    {
        public Guid? TenantId => tenantId;
        public Guid? BranchId => null;
        public Guid? UserId => null;
        public string? Role => null;
        public string? UserName => "Teste";
        public string? Email => null;
        public bool IsAuthenticated => false;
    }

    public void Dispose()
    {
        _conn.Dispose();
        GC.SuppressFinalize(this);
    }
}
