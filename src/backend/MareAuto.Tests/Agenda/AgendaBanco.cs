using MareAuto.Domain.Abstractions;
using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;
using MareAuto.Domain.Events;
using MareAuto.Infrastructure.Data;
using MareAuto.Infrastructure.Data.Seed;
using MareAuto.Infrastructure.Services.Schedule;
using MareAuto.Infrastructure.Services.Security;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

namespace MareAuto.Tests.Agenda;

/// <summary>
/// Banco de teste do módulo <c>agenda</c>: SQLite em memória com o <c>AppDbContext</c> real (mesmas
/// Configurations da produção), filtro de tenant ligado, uma oficina com baias e os 7 dias de
/// horário já semeados pelo hook do próprio módulo — assim o teste de conflito exercita o horário
/// de verdade, e não um horário inventado no teste.
/// </summary>
public sealed class AgendaBanco : IDisposable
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

    private readonly SqliteConnection _conn;
    private readonly TenantFake _tenant = new();

    public Guid TenantId { get; } = Guid.CreateVersion7();
    public Guid OutroTenantId { get; } = Guid.CreateVersion7();
    public Guid FilialId { get; } = Guid.CreateVersion7();
    public Guid UsuarioId { get; } = Guid.CreateVersion7();

    public AgendaBanco(string fuso = "America/Sao_Paulo")
    {
        _conn = new SqliteConnection("DataSource=:memory:");
        _conn.Open();

        using var db = NovoSemTenant();
        db.Database.EnsureCreated();
        db.Tenants.Add(new Tenant { Id = TenantId, Name = "Oficina Maré", Slug = "mare", Timezone = fuso });
        db.Tenants.Add(new Tenant { Id = OutroTenantId, Name = "Outra Oficina", Slug = "outra", Timezone = fuso });
        db.TenantSettings.Add(new TenantSettings { TenantId = TenantId });
        // FILIAL PADRÃO (DOMINIO §2.1: toda oficina tem uma). Existe aqui porque o provisionamento
        // real cria uma, e sem ela a seed grava as 7 linhas de horário com `BranchId` NULO — um banco
        // de teste mais amigável que a produção, que foi exatamente o que escondeu o defeito de
        // `HorariosAsync` (oficina "fechada" no link público, `slots: []` na disponibilidade).
        db.Branches.Add(new Branch { Id = FilialId, TenantId = TenantId, Name = "Matriz", IsDefault = true });
        db.SaveChanges();

        // Baias e horário padrão pelo hook do módulo (AGE-03): o mesmo que roda no provisionamento.
        SeedData.SeedAgendaAsync(db, TenantId, CancellationToken.None).GetAwaiter().GetResult();
    }

    public AppDbContext NovoSemTenant()
    {
        _tenant.TenantId = null;
        _tenant.UserId = null;
        return Criar();
    }

    /// <summary>Contexto recortado na oficina de teste (como numa requisição autenticada).</summary>
    public AppDbContext Novo(Guid? tenantId = null)
    {
        _tenant.TenantId = tenantId ?? TenantId;
        _tenant.UserId = UsuarioId;
        _tenant.UserName = "Recepção Teste";
        return Criar();
    }

    private AppDbContext Criar()
    {
        var opcoes = new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_conn).Options;
        return new AppDbContext(opcoes, _tenant);
    }

    // ───────────────────────── Fábricas ─────────────────────────

    public AvailabilityService Disponibilidade(AppDbContext db) => new(db);

    public AppointmentService Servico(AppDbContext db, IAgendaServiceOrderPort? porta = null, LogFake? log = null) =>
        new(db, Disponibilidade(db), porta ?? new PortaFake(), log ?? new LogFake());

    /// <summary>Segredo do <see cref="PublicLinkTokens"/> nos testes (precisa de 32+ caracteres).</summary>
    public const string SegredoDeLink = "segredo-de-teste-com-mais-de-32-caracteres";

    public PublicLinkTokens Tokens { get; } = new(SegredoDeLink);

    /// <summary><c>App:BaseUrl</c> fixo: o teste do link confere a URL inteira.</summary>
    public IConfiguration Configuracao { get; } = new ConfigurationBuilder()
        .AddInMemoryCollection(new Dictionary<string, string?> { ["App:BaseUrl"] = "https://app.mare.local" })
        .Build();

    public PublicBookingSettingsService LinkPublico(AppDbContext db, LogFake? log = null) =>
        new(db, Tokens, Configuracao, log ?? new LogFake());

    public PublicBookingService Booking(AppDbContext db, LogFake? log = null) =>
        new(db, Disponibilidade(db), log ?? new LogFake());

    /// <summary>
    /// Configuração do link já pronta para receber pedido: ligada, com um serviço, carro aceito e
    /// confirmação conforme o teste pedir. Devolve o serviço criado, que é o que o pedido manda.
    /// </summary>
    public async Task<(PublicBookingSettings Config, Guid ServicoId)> LigarLinkAsync(
        AppDbContext db, bool automatica = false, int porFaixa = 1, int minutosDoServico = 60,
        int antecedenciaHoras = 0, int capacidadeMinutos = 60)
    {
        var servicoId = CriarServico(db, "Troca de óleo", minutosDoServico);
        var servico = LinkPublico(db);
        var config = await servico.ObterAsync(TenantId, rastrear: true, CancellationToken.None);
        config.Enabled = true;
        config.AllowedServiceIds = [servicoId];
        config.AutoConfirm = automatica;
        config.SlotCapacity = porFaixa;
        config.MinLeadHours = antecedenciaHoras;
        config.SlotDurationMinutes = capacidadeMinutos;
        await db.SaveChangesAsync();
        return (config, servicoId);
    }

    public Guid PrimeiraBaia(AppDbContext db) =>
        db.Bays.OrderBy(b => b.SortOrder).Select(b => b.Id).First();

    public Guid SegundaBaia(AppDbContext db) =>
        db.Bays.OrderBy(b => b.SortOrder).Skip(1).Select(b => b.Id).First();

    public Guid CriarMecanico(AppDbContext db, string nome = "João Mecânico")
    {
        var u = new AppUser
        {
            TenantId = TenantId,
            Name = nome,
            Email = $"{Guid.NewGuid():N}@mare.local",
            Role = UserRole.Mechanic,
            IsActive = true,
            PasswordHash = "hash",
            CalendarColor = "#0e7490",
        };
        db.AppUsers.Add(u);
        db.SaveChanges();
        return u.Id;
    }

    /// <summary>Placa única por chamada: o índice de placa é único por tenant (RN-03).</summary>
    private int _placas;

    /// <summary>Cliente + veículo do mesmo dono, que é o par que dispara T02.</summary>
    public (Guid ClienteId, Guid VeiculoId) CriarClienteComVeiculo(AppDbContext db, string nome = "Sidney Mota")
    {
        var placa = $"ABC{++_placas}D23";
        var cliente = new Customer
        {
            TenantId = TenantId,
            Name = nome,
            Phone = "5585999990000",
            PhoneIsWhatsApp = true,
        };
        db.Customers.Add(cliente);

        var veiculo = new Vehicle
        {
            TenantId = TenantId,
            CustomerId = cliente.Id,
            Plate = placa,
            PlateFormat = PlateFormat.Mercosul,
            Brand = "Honda",
            Model = "Civic Sed. LXL 1.8",
            ModelFamily = "Civic",
            ModelYear = 2008,
            Status = VehicleStatus.Active,
        };
        db.Vehicles.Add(veiculo);
        db.SaveChanges();
        return (cliente.Id, veiculo.Id);
    }

    public Guid CriarServico(AppDbContext db, string nome = "Troca de óleo", int minutos = 45)
    {
        var s = new ServiceCatalogItem
        {
            TenantId = TenantId,
            Code = Guid.NewGuid().ToString("N")[..8],
            Name = nome,
            Category = "Manutenção",
            StandardMinutes = minutos,
            PriceType = PriceType.Fixed,
            Price = 180m,
            IsActive = true,
            SearchText = nome.ToLowerInvariant(),
        };
        db.ServiceCatalogItems.Add(s);
        db.SaveChanges();
        return s.Id;
    }

    /// <summary>Próxima terça-feira: dia útil garantido no horário padrão (08:00–18:00, almoço 12–13).</summary>
    public static DateOnly ProximaTerca()
    {
        var d = DateOnly.FromDateTime(DateTime.UtcNow).AddDays(1);
        while (d.DayOfWeek != DayOfWeek.Tuesday) d = d.AddDays(1);
        return d;
    }

    public void Dispose() => _conn.Dispose();
}

/// <summary><see cref="IActivityLogger"/> de teste: guarda as ações em memória para o teste conferir.</summary>
public sealed class LogFake : IActivityLogger
{
    public List<(string EntityType, Guid EntityId, string Action)> Acoes { get; } = [];

    public void Log(string entityType, Guid entityId, string action, object? changes = null, bool highlight = false) =>
        Acoes.Add((entityType, entityId, action));

    public void Log(Guid tenantId, Guid? actorId, string actorName, string entityType, Guid entityId, string action,
        object? changes = null, bool highlight = false) =>
        Acoes.Add((entityType, entityId, action));
}

/// <summary>
/// Porta do módulo <c>os</c> de teste: conta quantas OS foram criadas e quantas vezes T04/T07 foram
/// aplicados, que é exatamente o que os testes de "<c>osId</c> não cria segunda OS" e de "Chegou"
/// precisam observar.
/// </summary>
public sealed class PortaFake : IAgendaServiceOrderPort
{
    public bool Disponivel { get; set; } = true;

    /// <summary>OS aberta a devolver em <see cref="OsAbertaDoVeiculoAsync"/>; <c>null</c> = veículo livre.</summary>
    public AgendaOsAberta? OsAberta { get; set; }

    public int OsCriadas { get; private set; }
    public int T04Aplicados { get; private set; }
    public int T07Aplicados { get; private set; }
    public int CancelamentosDeOs { get; private set; }
    public List<Guid> OsIds { get; } = [];
    public AgendaOsResultado? FalhaDaChegada { get; set; }

    public Task<AgendaOsAberta?> OsAbertaDoVeiculoAsync(Guid tenantId, Guid veiculoId, CancellationToken ct) =>
        Task.FromResult(OsAberta);

    public Task<AgendaOsResultado> GarantirOsAgendadaAsync(AgendaOsContexto contexto, Guid? osId, CancellationToken ct)
    {
        if (osId is { } existente)
        {
            T04Aplicados++;
            OsIds.Add(existente);
            return Task.FromResult(AgendaOsResultado.Sucesso(existente, 1240));
        }

        OsCriadas++;
        var nova = Guid.CreateVersion7();
        OsIds.Add(nova);
        return Task.FromResult(AgendaOsResultado.Sucesso(nova, 1000 + OsCriadas));
    }

    public Task<AgendaOsResultado> AplicarChegadaAsync(
        Guid tenantId, Guid osId, Guid agendamentoId, Guid? actorId, CancellationToken ct)
    {
        if (FalhaDaChegada is { } falha) return Task.FromResult(falha);
        T07Aplicados++;
        return Task.FromResult(AgendaOsResultado.Sucesso(osId, 1240));
    }

    public Task<AgendaOsResultado> CancelarOsDoAgendamentoAsync(
        Guid tenantId, Guid osId, string motivo, string? observacao, Guid? actorId, CancellationToken ct)
    {
        CancelamentosDeOs++;
        return Task.FromResult(AgendaOsResultado.Sucesso(osId));
    }

    public Task<IReadOnlyDictionary<Guid, AgendaOsResumo>> ResumosAsync(
        Guid tenantId, IReadOnlyCollection<Guid> osIds, CancellationToken ct) =>
        Task.FromResult<IReadOnlyDictionary<Guid, AgendaOsResumo>>(
            osIds.ToDictionary(id => id, id => new AgendaOsResumo(id, 1240, ServiceOrderStatus.Scheduled, true)));

    public Task<IReadOnlyDictionary<ServiceOrderStatus, int>> PatioPorStatusAsync(Guid tenantId, CancellationToken ct) =>
        Task.FromResult<IReadOnlyDictionary<ServiceOrderStatus, int>>(
            new Dictionary<ServiceOrderStatus, int> { [ServiceOrderStatus.InProgress] = 2 });
}

/// <summary>
/// <see cref="IUnitOfWork"/> de teste: salva e coleta os eventos publicados, no lugar do dispatcher
/// real (que é do módulo <c>mensagens</c>).
/// </summary>
public sealed class UnitOfWorkFake : IUnitOfWork
{
    private readonly AppDbContext _db;

    public UnitOfWorkFake(AppDbContext db) => _db = db;

    public List<IDomainEvent> Eventos { get; } = [];

    public async Task CommitAsync(CancellationToken ct)
    {
        Eventos.AddRange(_db.PendingEvents);
        _db.PendingEvents.Clear();
        await _db.SaveChangesAsync(ct);
    }
}
