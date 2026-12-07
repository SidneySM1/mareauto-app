using MareAuto.Domain.Abstractions;
using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;
using MareAuto.Domain.Events;
using MareAuto.Infrastructure.Data;
using MareAuto.Infrastructure.Services.Catalog;
using MareAuto.Infrastructure.Services.Common;
using MareAuto.Infrastructure.Services.Execution;
using MareAuto.Infrastructure.Services.ServiceOrders;
using MareAuto.Infrastructure.Services.Stock;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;

namespace MareAuto.Tests.Estoque;

/// <summary>
/// Banco e serviços do módulo <c>estoque</c> para teste: SQLite em memória com o <c>AppDbContext</c>
/// REAL (mesmas <c>Configuration</c>s, mesmos índices) e os serviços montados à mão — sem container
/// de DI, para o teste enxergar exatamente o que entra.
///
/// Três notas que importam para quem for mexer aqui:
/// <list type="bullet">
///   <item><b>O despachante é um FAKE que só coleciona</b>: o teste afirma sobre as CHAVES publicadas
///   (<c>stock.below_minimum</c>, <c>service_order.parts_received</c>) sem depender do módulo
///   <c>mensagens</c>.</item>
///   <item><b>Os serviços do PÁTIO são os de verdade</b> (<c>PartRequestService</c>,
///   <c>ServiceOrderService</c>). O estoque fala com o pedido de peça por aquela porta, e é
///   exatamente a integração entre os dois que precisa de teste: um dublê de
///   <c>IPartRequestService</c> passaria verde enquanto a OS ficaria parada em "aguardando peças"
///   na vida real.</item>
///   <item><b>O <c>IServiceProvider</c> é um mapa explícito</b> (<see cref="ProvedorDeTeste"/>),
///   porque o <c>StockService</c> resolve a porta do pátio por <c>GetService</c> — opcional de
///   propósito. <see cref="MontarSemPatio"/> devolve o mesmo serviço com o mapa vazio, que é como o
///   estoque roda numa instalação sem o módulo <c>execucao</c>.</item>
/// </list>
/// </summary>
public sealed class EstoqueBanco : IDisposable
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

    /// <summary>
    /// <c>IServiceProvider</c> mínimo: só o que o teste registrou. É assim que se exercita a
    /// dependência opcional do <c>StockService</c> sem levantar container nenhum.
    /// </summary>
    public sealed class ProvedorDeTeste : IServiceProvider
    {
        private readonly Dictionary<Type, object> _mapa = [];

        public ProvedorDeTeste Registrar<T>(T instancia) where T : class
        {
            _mapa[typeof(T)] = instancia;
            return this;
        }

        public object? GetService(Type serviceType) => _mapa.GetValueOrDefault(serviceType);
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
    public Guid EstoquistaId { get; private set; }
    public Guid GerenteId { get; private set; }
    public Guid FornecedorId { get; private set; }

    public EstoqueBanco(Action<TenantSettings>? ajustarSettings = null)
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

        // Módulo LIGADO por padrão: o teste de flag desligada passa o ajuste explicitamente.
        var settings = new TenantSettings { TenantId = TenantId, DefaultHourlyRate = 120m, StockEnabled = true };
        ajustarSettings?.Invoke(settings);
        db.TenantSettings.Add(settings);

        db.NumberSequences.Add(new NumberSequence { TenantId = TenantId, Key = NumberSequenceKeys.ServiceOrder, NextValue = 1 });
        db.NumberSequences.Add(new NumberSequence { TenantId = TenantId, Key = NumberSequenceKeys.PurchaseOrder, NextValue = 1 });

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
        EstoquistaId = CriarUsuario(db, UserRole.Stock, "Estoquista Teste");
        GerenteId = CriarUsuario(db, UserRole.Manager, "Gerente Teste");

        var fornecedor = new Supplier { TenantId = TenantId, Name = "Auto Peças Maré", LeadTimeDays = 1, IsActive = true };
        CatalogText.Atualizar(fornecedor);
        db.Suppliers.Add(fornecedor);
        FornecedorId = fornecedor.Id;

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

    /// <summary>Contexto sem recorte (seed/worker). Usado no arranque, antes de qualquer teste rodar.</summary>
    public AppDbContext NovoSemTenant()
    {
        _tenant.TenantId = null;
        _tenant.UserId = null;
        return Criar();
    }

    /// <summary>
    /// Contexto SÓ DE LEITURA (filtro de tenant desligado) com provedor de tenant PRÓPRIO.
    ///
    /// Por que não reaproveitar <see cref="NovoSemTenant"/>: o <see cref="TenantFake"/> é
    /// compartilhado entre os contextos, então zerar o tenant nele desligaria o filtro do contexto
    /// que o TESTE ainda está usando — o teste passaria por um motivo que não é o dele, ou falharia
    /// sem relação aparente. Aqui o provedor é nulo (filtro desligado por ausência) e nada do estado
    /// compartilhado é tocado.
    /// </summary>
    public AppDbContext NovoLeitor()
    {
        var opcoes = new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_conn).Options;
        return new AppDbContext(opcoes, currentTenant: null);
    }

    /// <summary>Contexto recortado no tenant de teste, como numa requisição autenticada.</summary>
    public AppDbContext Novo(Guid? usuarioId = null, UserRole? papel = null)
    {
        _tenant.TenantId = TenantId;
        _tenant.UserId = usuarioId ?? EstoquistaId;
        _tenant.Role = (papel ?? UserRole.Stock).ToString();
        _tenant.UserName = "Usuário Teste";
        return Criar();
    }

    private AppDbContext Criar()
    {
        var opcoes = new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_conn).Options;
        return new AppDbContext(opcoes, _tenant);
    }

    /// <summary>Serviços do estoque COM o módulo <c>execucao</c> na árvore (o caso normal).</summary>
    public Servicos Montar(AppDbContext db)
    {
        var despachante = new DespachanteFake();
        var uow = new UnitOfWork(db, despachante);
        var log = new ActivityLogger(db, new TenantAtualDe(TenantId));

        // Pátio de verdade: é a integração entre os dois módulos que precisa de teste.
        var tokens = new Infrastructure.Services.Security.PublicLinkTokens(_cfg);
        var links = new OsLinks(tokens, _cfg, db);
        var pontoOs = new OsBridge(db, NullLogger<OsBridge>.Instance);
        var servicoDeOs = new ServiceOrderService(db, uow, log, new NumberSequenceService(db), pontoOs, links,
            NullLogger<ServiceOrderService>.Instance);
        var ponteDoPatio = new ExecucaoBridge(db, NullLogger<ExecucaoBridge>.Instance);
        var apontamentos = new WorkLogService(db, uow, log, servicoDeOs, ponteDoPatio);
        IPartRequestService pedidos = new PartRequestService(db, uow, log, servicoDeOs, apontamentos, ponteDoPatio);

        var provedor = new ProvedorDeTeste().Registrar(pedidos);
        var estoque = new StockService(db, uow, log, provedor, NullLogger<StockService>.Instance);
        var compras = new PurchaseService(db, uow, log, estoque, new NumberSequenceService(db), provedor);

        return new Servicos(db, uow, despachante, estoque, compras, pedidos, servicoDeOs);
    }

    /// <summary>
    /// Serviços do estoque SEM o módulo <c>execucao</c>: o <c>IServiceProvider</c> não tem a porta.
    /// É assim que o estoque roda numa instalação em que o pátio não foi registrado, e o teste
    /// garante que isso devolve erro de negócio em vez de <c>InvalidOperationException</c>.
    /// </summary>
    public Servicos MontarSemPatio(AppDbContext db)
    {
        var despachante = new DespachanteFake();
        var uow = new UnitOfWork(db, despachante);
        var log = new ActivityLogger(db, new TenantAtualDe(TenantId));
        var provedor = new ProvedorDeTeste();
        var estoque = new StockService(db, uow, log, provedor, NullLogger<StockService>.Instance);
        var compras = new PurchaseService(db, uow, log, estoque, new NumberSequenceService(db), provedor);
        return new Servicos(db, uow, despachante, estoque, compras, null, null);
    }

    /// <summary>Tudo o que um teste precisa ter em mão.</summary>
    public sealed record Servicos(
        AppDbContext Db,
        IUnitOfWork Uow,
        DespachanteFake Despachante,
        IStockService Estoque,
        IPurchaseService Compras,
        IPartRequestService? Pedidos,
        IServiceOrderService? Os);

    // ───────────────────────── fábricas ─────────────────────────

    /// <summary>
    /// Cria uma peça do catálogo com saldo inicial. <paramref name="saldo"/> e
    /// <paramref name="custoMedio"/> são escritos direto, como o seed faz ao NASCER a peça — não é
    /// o caminho de produção (lá é só o <c>StockService</c>), e é o que deixa o teste começar de um
    /// estado conhecido em uma linha.
    /// </summary>
    public async Task<Part> CriarPecaAsync(AppDbContext db, string sku, decimal saldo = 0m,
        decimal? custoMedio = null, decimal? minimo = null, decimal reservado = 0m, string unidade = "UN",
        decimal precoVenda = 100m, bool ativa = true)
    {
        var peca = new Part
        {
            TenantId = TenantId,
            Sku = sku,
            Name = $"Peça {sku}",
            Unit = unidade,
            CostPrice = custoMedio,
            SalePrice = precoVenda,
            StockQuantity = saldo,
            ReservedQuantity = reservado,
            AverageCost = custoMedio,
            MinStockQuantity = minimo,
            Location = "A1",
            PreferredSupplierId = FornecedorId,
            IsActive = ativa,
        };
        CatalogText.Atualizar(peca);
        db.Parts.Add(peca);
        await db.SaveChangesAsync();
        return peca;
    }

    /// <summary>Cria uma OS no status pedido, com check-in concluído (o gate do pátio exige).</summary>
    public async Task<ServiceOrder> CriarOsAsync(AppDbContext db, ServiceOrderStatus status, Guid? mecanicoId = null)
    {
        var numero = await db.ServiceOrders.IgnoreQueryFilters().CountAsync() + 1;
        var os = new ServiceOrder
        {
            TenantId = TenantId,
            Number = numero,
            CustomerId = ClienteId,
            VehicleId = VeiculoId,
            Status = status,
            Origin = ServiceOrderOrigin.WalkIn,
            LeadMechanicId = mecanicoId ?? MecanicoId,
            CustomerComplaint = "Barulho ao frear",
            MileageIn = 146_900,
            CheckedInAt = DateTime.UtcNow.AddHours(-3),
            PromisedAt = DateTime.UtcNow.AddHours(5),
        };
        db.ServiceOrders.Add(os);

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
    /// Cria um pedido de peça PELA PORTA DO PÁTIO (<c>IPartRequestService.CriarAsync</c>), que é como
    /// ele nasce em produção: urgência <c>Blocking</c> leva a OS a <c>WaitingParts</c> (T20/T22) e é
    /// esse estado que o teste de T25 precisa reproduzir.
    /// </summary>
    public async Task<PartRequest> CriarPedidoAsync(Servicos s, ServiceOrder os, Part? peca,
        decimal quantidade = 1m, PartRequestUrgency urgencia = PartRequestUrgency.Normal, string? descricao = null)
    {
        var r = await s.Pedidos!.CriarAsync(new NovoPedidoDePeca(
            TenantId, os.Id, MecanicoId, UserRole.Mechanic, "Mecânico Teste",
            peca?.Id, descricao ?? peca?.Name ?? "Peça sem código", quantidade, urgencia), CancellationToken.None);

        Assert.True(r.Ok, r.Erro?.Mensagem);
        return r.Pedido!;
    }

    /// <summary>Recarrega a peça do banco (o teste afirma sobre o que foi GRAVADO, não sobre o rastreado).</summary>
    public async Task<Part> RecarregarAsync(Guid pecaId)
    {
        await using var db = NovoLeitor();
        return await db.Parts.IgnoreQueryFilters().AsNoTracking().FirstAsync(p => p.Id == pecaId);
    }

    public async Task<List<StockMovement>> MovimentosAsync(Guid pecaId)
    {
        await using var db = NovoLeitor();
        return await db.StockMovements.IgnoreQueryFilters().AsNoTracking()
            .Where(m => m.PartId == pecaId)
            .OrderBy(m => m.CreatedAt).ThenBy(m => m.Id)
            .ToListAsync();
    }

    public void Dispose() => _conn.Dispose();
}
