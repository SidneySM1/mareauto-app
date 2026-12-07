using MareAuto.Domain.Abstractions;
using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;
using MareAuto.Domain.Events;
using MareAuto.Infrastructure.Data;
using MareAuto.Infrastructure.Services.Common;
using MareAuto.Infrastructure.Services.Execution;
using MareAuto.Infrastructure.Services.NiveisEquipe;
using MareAuto.Infrastructure.Services.ServiceOrders;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;

namespace MareAuto.Tests.Execucao;

/// <summary>
/// Banco e serviços do módulo <c>execucao</c> para teste: SQLite em memória com o <c>AppDbContext</c>
/// REAL (mesmas <c>Configuration</c>s, mesmos índices) e os serviços montados à mão — sem container
/// de DI, para o teste enxergar exatamente o que entra.
///
/// Duas notas que importam para quem for mexer aqui:
/// <list type="bullet">
///   <item><b>O despachante é um FAKE que só coleciona</b>: o teste afirma sobre as CHAVES publicadas
///   (<c>service_order.in_progress</c>…) sem depender do módulo <c>mensagens</c>.</item>
///   <item><b>O orçamento é semeado pela ENTIDADE</b> (<c>db.Quotes</c>/<c>db.QuoteItems</c>), ao
///   contrário da produção, que lê e escreve por SQL na <c>ExecucaoBridge</c>. A produção precisa
///   funcionar com o módulo <c>orcamento</c> ausente (a ponte degrada em silêncio); o teste roda na
///   árvore completa e ganha em legibilidade. Se a entidade mudar de nome, o erro aparece aqui — e é
///   melhor aqui do que em produção.</item>
/// </list>
/// </summary>
public sealed class ExecucaoBanco : IDisposable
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

    /// <summary>Coleciona os eventos publicados na transação, na ordem.</summary>
    public sealed class DespachanteFake : INotificationDispatcher
    {
        public List<IDomainEvent> Eventos { get; } = [];

        public Task DispatchAsync(IDomainEvent evento, CancellationToken ct)
        {
            Eventos.Add(evento);
            return Task.CompletedTask;
        }

        public IReadOnlyList<string> Chaves => Eventos.Select(e => e.EventKey).ToList();
    }

    private sealed class TenantAtualDe(Guid tenantId) : ICurrentTenant
    {
        public Guid? TenantId => tenantId;
        public Guid? BranchId => null;
        public Guid? UserId => null;
        public string? Role => null;
        public string? UserName => null;
        public string? Email => null;
        public bool IsAuthenticated => false;
    }

    private readonly SqliteConnection _conn;
    private readonly TenantFake _tenant = new();
    private readonly IConfiguration _cfg;

    public Guid TenantId { get; } = Guid.CreateVersion7();
    public Guid ClienteId { get; private set; }
    public Guid VeiculoId { get; private set; }
    public Guid MecanicoId { get; private set; }
    public Guid OutroMecanicoId { get; private set; }
    public Guid EstoquistaId { get; private set; }
    public Guid GerenteId { get; private set; }

    public ExecucaoBanco(Action<TenantSettings>? ajustarSettings = null)
    {
        _cfg = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["App:BaseUrl"] = "https://app.mareauto.local",
            ["PublicLinks:Secret"] = "segredo-de-teste-para-links-publicos-0123456789",
        }).Build();

        _conn = new SqliteConnection("DataSource=:memory:");
        _conn.Open();

        using var db = NovoSemTenant();
        db.Database.EnsureCreated();

        db.Tenants.Add(new Tenant { Id = TenantId, Name = "Oficina Maré", Slug = "mare", Timezone = "America/Sao_Paulo" });

        var settings = new TenantSettings { TenantId = TenantId, DefaultHourlyRate = 120m };
        ajustarSettings?.Invoke(settings);
        db.TenantSettings.Add(settings);

        db.NumberSequences.Add(new NumberSequence { TenantId = TenantId, Key = "OS", NextValue = 1 });

        var cliente = new Customer { TenantId = TenantId, Name = "Sidney Mota", Phone = "5585999990000" };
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
        };
        veiculo.AtualizarSearchText();
        db.Vehicles.Add(veiculo);
        VeiculoId = veiculo.Id;

        MecanicoId = CriarUsuario(db, UserRole.Mechanic, "Mecânico Teste");
        OutroMecanicoId = CriarUsuario(db, UserRole.Mechanic, "Outro Mecânico");
        EstoquistaId = CriarUsuario(db, UserRole.Stock, "Estoquista Teste");
        GerenteId = CriarUsuario(db, UserRole.Manager, "Gerente Teste");

        db.SaveChanges();
    }

    private Guid CriarUsuario(AppDbContext db, UserRole papel, string nome)
    {
        var u = new AppUser
        {
            TenantId = TenantId,
            Name = nome,
            Email = $"{Guid.NewGuid():N}@mare.local",
            Role = papel,
            IsActive = true,
            PasswordHash = "hash",
        };
        db.AppUsers.Add(u);
        return u.Id;
    }

    /// <summary>Contexto sem recorte (seed/worker).</summary>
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
        _tenant.UserId = usuarioId ?? MecanicoId;
        _tenant.Role = (papel ?? UserRole.Mechanic).ToString();
        _tenant.UserName = "Usuário Teste";
        return Criar();
    }

    private AppDbContext Criar()
    {
        var opcoes = new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_conn).Options;
        return new AppDbContext(opcoes, _tenant);
    }

    /// <summary>Monta os serviços do pátio sobre um <c>AppDbContext</c>, com o despachante fake.</summary>
    public Servicos Montar(AppDbContext db)
    {
        var despachante = new DespachanteFake();
        var uow = new UnitOfWork(db, despachante);
        var log = new ActivityLogger(db, new TenantAtualDe(TenantId));
        var tokens = new Infrastructure.Services.Security.PublicLinkTokens(_cfg);
        var links = new OsLinks(tokens, _cfg, db);
        var pontoOs = new OsBridge(db, NullLogger<OsBridge>.Instance);
        var servicoDeOs = new ServiceOrderService(db, uow, log, new NumberSequenceService(db), pontoOs, links,
            NullLogger<ServiceOrderService>.Instance);

        var ponte = new ExecucaoBridge(db, NullLogger<ExecucaoBridge>.Instance);
        var apontamentos = new WorkLogService(db, uow, log, servicoDeOs, ponte);
        var pedidos = new PartRequestService(db, uow, log, servicoDeOs, apontamentos, ponte);
        var checklists = new ChecklistService(db, uow, log, ponte);
        // Porta REAL do lado equipe: a autonomia de "Pronto" é lida de team_levels/team_member_profiles.
        var pronto = new ReadyService(db, uow, servicoDeOs, apontamentos, checklists, pedidos, ponte,
            new TeamLevelReader(db));
        var patio = new PatioService(db, uow, log, servicoDeOs, pedidos, ponte);

        return new Servicos(db, uow, despachante, servicoDeOs, ponte, apontamentos, pedidos, checklists, pronto, patio);
    }

    /// <summary>Tudo o que um teste precisa ter em mão.</summary>
    public sealed record Servicos(
        AppDbContext Db,
        IUnitOfWork Uow,
        DespachanteFake Despachante,
        IServiceOrderService Os,
        ExecucaoBridge Ponte,
        IWorkLogService Apontamentos,
        IPartRequestService Pedidos,
        IChecklistService Checklists,
        IReadyService Pronto,
        PatioService Patio);

    // ───────────────────────── fábricas ─────────────────────────

    /// <summary>Cria uma OS no status pedido, com mecânico responsável.</summary>
    public async Task<ServiceOrder> CriarOsAsync(AppDbContext db, ServiceOrderStatus status,
        Guid? mecanicoId = null, Guid? veiculoId = null, string queixa = "Barulho ao frear")
    {
        var numero = await db.ServiceOrders.IgnoreQueryFilters().CountAsync() + 1;
        var os = new ServiceOrder
        {
            TenantId = TenantId,
            Number = numero,
            CustomerId = ClienteId,
            VehicleId = veiculoId ?? VeiculoId,
            Status = status,
            Origin = ServiceOrderOrigin.WalkIn,
            LeadMechanicId = mecanicoId ?? MecanicoId,
            CustomerComplaint = queixa,
            MileageIn = 146_900,
            CheckedInAt = DateTime.UtcNow.AddHours(-3),
            PromisedAt = DateTime.UtcNow.AddHours(5),
        };
        db.ServiceOrders.Add(os);

        // CheckInInspection concluído: sem ele o gate de T11/T13 e a pré-conferência acusariam
        // check-in incompleto em todo teste, por um motivo que não é o do teste.
        db.CheckInInspections.Add(new CheckInInspection
        {
            TenantId = TenantId,
            ServiceOrderId = os.Id,
            Mileage = 146_900,
            CompletedAt = DateTime.UtcNow.AddHours(-2),
        });

        await db.SaveChangesAsync();
        return os;
    }

    /// <summary>
    /// Cria a Quote vigente da OS com itens aprovados. Devolve os ids dos itens, na ordem.
    /// </summary>
    public async Task<List<Guid>> CriarOrcamentoAsync(AppDbContext db, ServiceOrder os,
        params (string Descricao, ApprovalStatus Aprovacao)[] itens)
    {
        var quote = new Quote
        {
            TenantId = TenantId,
            ServiceOrderId = os.Id,
            Version = 1,
            Status = QuoteStatus.Approved,
            CurrentRound = 1,
        };
        db.Quotes.Add(quote);

        var ids = new List<Guid>();
        var ordem = 10;
        foreach (var (descricao, aprovacao) in itens.Length == 0
                     ? [("Troca de pastilhas", ApprovalStatus.Approved)]
                     : itens)
        {
            var item = new QuoteItem
            {
                TenantId = TenantId,
                QuoteId = quote.Id,
                Round = 1,
                Type = QuoteItemType.Labor,
                Source = QuoteItemSource.Manual,
                Description = descricao,
                Quantity = 1m,
                UnitPrice = 180m,
                Total = 180m,
                Urgency = Urgency.Recommended,
                ApprovalStatus = aprovacao,
                ExecutionStatus = ExecutionStatus.NotStarted,
                SortOrder = ordem,
                EstimatedMinutes = 60,
            };
            db.QuoteItems.Add(item);
            ids.Add(item.Id);
            ordem += 10;
        }

        await db.SaveChangesAsync();
        return ids;
    }

    /// <summary>Semeia os quatro modelos de checklist padrão (o mesmo caminho do seed por tenant).</summary>
    public Task<int> SemearChecklistsAsync(AppDbContext db) =>
        ChecklistService.GarantirPadroesAsync(db, TenantId, CancellationToken.None);

    /// <summary>Cria um tipo de manutenção, para o item de checklist ter vínculo (RN-25).</summary>
    public async Task<Guid> CriarTipoDeManutencaoAsync(AppDbContext db, string codigo, MaintenanceCriticality criticidade)
    {
        var tipo = new MaintenanceType
        {
            TenantId = TenantId,
            Code = codigo,
            Name = codigo,
            Criticality = criticidade,
            DefaultIntervalKm = 10_000,
            IsActive = true,
        };
        db.MaintenanceTypes.Add(tipo);
        await db.SaveChangesAsync();
        return tipo.Id;
    }

    public void Dispose() => _conn.Dispose();
}
