using MareAuto.Domain.Abstractions;
using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;
using MareAuto.Domain.Events;
using MareAuto.Infrastructure.Data;
using MareAuto.Infrastructure.Services.Niveis;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace MareAuto.Tests.Niveis;

/// <summary>
/// Banco de teste do lado CLIENTE do módulo <c>niveis</c>: SQLite em memória com o
/// <c>AppDbContext</c> real (mesmas <c>Configuration</c>s da produção) e filtro de tenant ligado.
///
/// <b>A fixture nasce igual ao provisionamento real</b> (<c>SeedData.ProvisionarTenantAsync</c>):
/// Tenant, TenantSettings, <b>filial padrão</b>, as duas sequências de número e o Owner. A filial
/// está aqui porque a seed real cria uma — uma fixture mais amigável que a produção foi exatamente o
/// que escondeu o defeito de horário do link público, que passou por 1.976 testes.
///
/// <b>Datas estampadas na mão.</b> <c>BaseEntity.CreatedAt</c> usa o relógio REAL, e todo este módulo
/// mede janela de 12 meses. Teste que confia no relógio vira bomba de tempo, então cada linha
/// semeada aqui recebe <c>CreatedAt</c> e <c>DeliveredAt</c> explícitos, calculados a partir de
/// <see cref="Agora"/>.
/// </summary>
public sealed class NiveisClienteBanco : IDisposable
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

    /// <summary>
    /// "Agora" dos testes, fixo. Tudo o que o teste semeia é relativo a esta data, e todo cálculo
    /// recebe esta data — nunca <c>DateTime.UtcNow</c>.
    /// </summary>
    public static readonly DateTime Agora = new(2026, 12, 7, 12, 0, 0, DateTimeKind.Utc);

    public Guid TenantId { get; } = Guid.CreateVersion7();
    public Guid OutroTenantId { get; } = Guid.CreateVersion7();
    public Guid FilialId { get; } = Guid.CreateVersion7();
    public Guid UsuarioId { get; } = Guid.CreateVersion7();

    public NiveisClienteBanco()
    {
        _conn = new SqliteConnection("DataSource=:memory:");
        _conn.Open();

        using var db = NovoSemTenant();
        db.Database.EnsureCreated();

        db.Tenants.Add(new Tenant { Id = TenantId, Name = "Oficina Maré", Slug = "mare", Timezone = "America/Sao_Paulo" });
        db.Tenants.Add(new Tenant { Id = OutroTenantId, Name = "Outra Oficina", Slug = "outra", Timezone = "America/Sao_Paulo" });

        // Flags como o provisionamento real as deixa: módulo de níveis DESLIGADO (NIVEIS §4),
        // Financeiro desligado, Pesquisa ligada. Quem quiser ligar chama LigarNiveis.
        db.TenantSettings.Add(new TenantSettings { TenantId = TenantId });
        db.TenantSettings.Add(new TenantSettings { TenantId = OutroTenantId });

        db.Branches.Add(new Branch { Id = FilialId, TenantId = TenantId, Name = "Matriz", IsDefault = true, IsActive = true });
        db.NumberSequences.Add(new NumberSequence { TenantId = TenantId, Key = NumberSequenceKeys.ServiceOrder, NextValue = 1 });
        db.NumberSequences.Add(new NumberSequence { TenantId = TenantId, Key = NumberSequenceKeys.PurchaseOrder, NextValue = 1 });

        db.AppUsers.Add(new AppUser
        {
            Id = UsuarioId,
            TenantId = TenantId,
            Name = "Dono Teste",
            Email = "dono@mare.local",
            Role = UserRole.Owner,
            BranchId = FilialId,
            IsActive = true,
            PasswordHash = "hash",
            CalendarColor = "#0e7490",
        });

        db.SaveChanges();
    }

    public AppDbContext NovoSemTenant()
    {
        _tenant.TenantId = null;
        _tenant.UserId = null;
        _tenant.UserName = null;
        return Criar();
    }

    /// <summary>Contexto recortado na oficina de teste (como numa requisição autenticada).</summary>
    public AppDbContext Novo(Guid? tenantId = null)
    {
        _tenant.TenantId = tenantId ?? TenantId;
        _tenant.UserId = UsuarioId;
        _tenant.UserName = "Dono Teste";
        return Criar();
    }

    private AppDbContext Criar()
    {
        var opcoes = new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_conn).Options;
        return new AppDbContext(opcoes, _tenant);
    }

    // ───────────────────────── Fábricas de serviço ─────────────────────────

    public LogDeNiveis UltimoLog { get; private set; } = new();

    public NiveisClienteService Servico(AppDbContext db, LogDeNiveis? log = null)
    {
        UltimoLog = log ?? new LogDeNiveis();
        return new NiveisClienteService(db, new CalculadoraDeMetricas(db), UltimoLog);
    }

    public CalculadoraDeMetricas Calculadora(AppDbContext db) => new(db);

    public TierReader Leitor(AppDbContext db) => new(db);

    /// <summary>Liga o módulo como o dono liga em Configurações › Módulos.</summary>
    public void LigarNiveis(AppDbContext db, bool financeiro = false, bool pesquisa = true, Guid? tenantId = null)
    {
        var alvo = tenantId ?? TenantId;
        var s = db.TenantSettings.IgnoreQueryFilters().First(x => x.TenantId == alvo);
        s.TiersEnabled = true;
        s.CustomerTiersEnabled = true;
        s.FinanceEnabled = financeiro;
        s.SurveyEnabled = pesquisa;
        db.SaveChanges();
    }

    /// <summary>Liga a marca Cliente+ e, se pedido, o automático com uma condição.</summary>
    public async Task<CustomerVipSettings> LigarVipAsync(
        AppDbContext db, bool automatico = false, RegrasDeNivel.No? regra = null, int carenciaDias = 60,
        bool avisarCliente = false)
    {
        var servico = Servico(db);
        var vip = await servico.VipAsync(TenantId, rastrear: true, CancellationToken.None);
        vip.Enabled = true;
        vip.AutomaticEnabled = automatico;
        vip.GraceDays = carenciaDias;
        vip.AnnounceToCustomer = avisarCliente;
        if (regra is not null) vip.RulesJson = RegrasDeNivel.Gravar(regra);
        await db.SaveChangesAsync();
        return vip;
    }

    // ───────────────────────── Fábricas de dados ─────────────────────────

    private int _numeroDeOs = 1000;
    private int _placas;
    private int _tipos;

    public Guid CriarCliente(
        AppDbContext db, string nome = "Sidney Mota", Guid? indicadoPor = null, bool ativo = true,
        Guid? tenantId = null)
    {
        var c = new Customer
        {
            TenantId = tenantId ?? TenantId,
            Name = nome,
            Phone = "5585999990000",
            PhoneIsWhatsApp = true,
            ReferredByCustomerId = indicadoPor,
            IsActive = ativo,
            CreatedAt = Agora.AddYears(-3),
        };
        c.AtualizarSearchText();
        db.Customers.Add(c);
        db.SaveChanges();
        return c.Id;
    }

    public Guid CriarVeiculo(
        AppDbContext db, Guid clienteId, VehicleStatus status = VehicleStatus.Active, Guid? tenantId = null)
    {
        var v = new Vehicle
        {
            TenantId = tenantId ?? TenantId,
            CustomerId = clienteId,
            Plate = $"ABC{++_placas:D1}D23",
            PlateFormat = PlateFormat.Mercosul,
            Brand = "Honda",
            Model = "Civic Sed. LXL 1.8",
            ModelFamily = "Civic",
            ModelYear = 2008,
            Status = status,
            CreatedAt = Agora.AddYears(-3),
        };
        v.AtualizarSearchText();
        db.Vehicles.Add(v);
        db.SaveChanges();
        return v.Id;
    }

    /// <summary>
    /// Uma OS ENTREGUE. <paramref name="mesesAtras"/> posiciona a entrega na janela (ou fora dela):
    /// 13 meses atrás é o caso que tem de ficar de fora da conta de 12 meses.
    /// </summary>
    public Guid CriarOsEntregue(
        AppDbContext db, Guid clienteId, Guid veiculoId, int mesesAtras = 1,
        decimal total = 500m, decimal? pago = null, Guid? tenantId = null)
    {
        var entregue = Agora.AddMonths(-mesesAtras);
        var os = new ServiceOrder
        {
            TenantId = tenantId ?? TenantId,
            Number = ++_numeroDeOs,
            CustomerId = clienteId,
            VehicleId = veiculoId,
            BranchId = FilialId,
            Status = ServiceOrderStatus.Delivered,
            Origin = ServiceOrderOrigin.WalkIn,
            CustomerComplaint = "Revisão",
            Total = total,
            PaidTotal = pago ?? total,
            DeliveredAt = entregue,
            CheckedInAt = entregue.AddDays(-1),
            LastStatusChangeAt = entregue,
            // O relógio real estragaria a janela: a OS "de 13 meses atrás" tem de ter nascido lá.
            CreatedAt = entregue.AddDays(-1),
        };
        db.ServiceOrders.Add(os);
        db.SaveChanges();
        return os.Id;
    }

    /// <summary>OS aberta (não entregue) — não entra em nenhuma métrica.</summary>
    public Guid CriarOsAberta(AppDbContext db, Guid clienteId, Guid veiculoId)
    {
        var os = new ServiceOrder
        {
            TenantId = TenantId,
            Number = ++_numeroDeOs,
            CustomerId = clienteId,
            VehicleId = veiculoId,
            BranchId = FilialId,
            Status = ServiceOrderStatus.InProgress,
            Origin = ServiceOrderOrigin.WalkIn,
            CustomerComplaint = "Barulho na frente",
            Total = 9_999m,
            LastStatusChangeAt = Agora,
            CreatedAt = Agora.AddDays(-2),
        };
        db.ServiceOrders.Add(os);
        db.SaveChanges();
        return os.Id;
    }

    public void CriarPesquisaRespondida(
        AppDbContext db, Guid osId, Guid clienteId, short nota, int mesesAtras = 1)
    {
        var quando = Agora.AddMonths(-mesesAtras);
        db.SatisfactionSurveys.Add(new SatisfactionSurvey
        {
            TenantId = TenantId,
            ServiceOrderId = osId,
            CustomerId = clienteId,
            Score = nota,
            SentAt = quando.AddDays(-1),
            AnsweredAt = quando,
            CreatedAt = quando.AddDays(-1),
        });
        db.SaveChanges();
    }

    /// <summary>Um item do plano preventivo do veículo, no status pedido (a aderência é a % em dia).</summary>
    public void CriarPlano(AppDbContext db, Guid veiculoId, PlanStatus status)
    {
        var tipo = new MaintenanceType
        {
            TenantId = TenantId,
            Code = $"Tipo{++_tipos}",
            Name = $"Item {_tipos}",
            DefaultIntervalKm = 10_000,
            DefaultIntervalMonths = 12,
            IsActive = true,
            CreatedAt = Agora.AddYears(-1),
        };
        db.MaintenanceTypes.Add(tipo);

        db.MaintenancePlans.Add(new MaintenancePlan
        {
            TenantId = TenantId,
            VehicleId = veiculoId,
            MaintenanceTypeId = tipo.Id,
            Status = status,
            StatusComputedAt = Agora,
            CreatedAt = Agora.AddMonths(-1),
        });
        db.SaveChanges();
    }

    public void CriarRecebivel(
        AppDbContext db, Guid clienteId, Guid osId, ReceivableStatus status, int diasDeAtraso = 10)
    {
        db.Receivables.Add(new Receivable
        {
            TenantId = TenantId,
            ServiceOrderId = osId,
            CustomerId = clienteId,
            DueDate = DateOnly.FromDateTime(Agora.AddDays(-diasDeAtraso)),
            Amount = 300m,
            Status = status,
            CreatedAt = Agora.AddDays(-diasDeAtraso - 1),
        });
        db.SaveChanges();
    }

    /// <summary>
    /// Um cliente que bate a regra padrão de Prata (3 serviços em 12 meses), com veículo ativo.
    /// Devolve o cliente e o veículo porque os testes de aderência e NPS precisam dos dois.
    /// </summary>
    public (Guid ClienteId, Guid VeiculoId) ClienteDePrata(AppDbContext db, string nome = "Cliente Prata")
    {
        var clienteId = CriarCliente(db, nome);
        var veiculoId = CriarVeiculo(db, clienteId);
        for (var i = 1; i <= 3; i++) CriarOsEntregue(db, clienteId, veiculoId, mesesAtras: i, total: 400m);
        return (clienteId, veiculoId);
    }

    public void Dispose() => _conn.Dispose();
}

/// <summary><see cref="IActivityLogger"/> de teste: guarda as ações para o teste conferir que a
/// mutação foi auditada (CONTEXTO §4.4 — toda mutação grava ActivityLog).</summary>
public sealed class LogDeNiveis : IActivityLogger
{
    public List<(string EntityType, Guid EntityId, string Action)> Acoes { get; } = [];

    public void Log(string entityType, Guid entityId, string action, object? changes = null, bool highlight = false) =>
        Acoes.Add((entityType, entityId, action));

    public void Log(Guid tenantId, Guid? actorId, string actorName, string entityType, Guid entityId, string action,
        object? changes = null, bool highlight = false) =>
        Acoes.Add((entityType, entityId, action));

    public bool Gravou(string acao) => Acoes.Any(a => a.Action == acao);
}

/// <summary>
/// <see cref="IUnitOfWork"/> de teste: salva e COLETA os eventos publicados, no lugar do despachante
/// real (que é do módulo <c>mensagens</c>). É aqui que os testes conferem que
/// <c>customer.tier_up</c> sai com cliente e <c>customer.tier_down</c> sai sem — a diferença que
/// NIVEIS §1.6 exige.
/// </summary>
public sealed class UowDeNiveis : IUnitOfWork
{
    private readonly AppDbContext _db;

    public UowDeNiveis(AppDbContext db) => _db = db;

    public List<IDomainEvent> Eventos { get; } = [];

    public async Task CommitAsync(CancellationToken ct)
    {
        Eventos.AddRange(_db.PendingEvents);
        _db.PendingEvents.Clear();
        await _db.SaveChangesAsync(ct);
    }

    public IEnumerable<IDomainEvent> De(string chave) => Eventos.Where(e => e.EventKey == chave);
}
