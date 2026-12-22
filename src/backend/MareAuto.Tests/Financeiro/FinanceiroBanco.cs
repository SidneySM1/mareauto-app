using MareAuto.Domain.Abstractions;
using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;
using MareAuto.Domain.Events;
using MareAuto.Infrastructure.Data;
using MareAuto.Infrastructure.Services.Catalog;
using MareAuto.Infrastructure.Services.Common;
using MareAuto.Infrastructure.Services.Finance;
using MareAuto.Infrastructure.Services.NiveisEquipe;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace MareAuto.Tests.Financeiro;

/// <summary>
/// Banco e serviços do módulo <c>financeiro</c> para teste: SQLite em memória com o
/// <c>AppDbContext</c> REAL (mesmas <c>Configuration</c>s, mesmos índices — inclusive o único de
/// <c>(TenantId, QuoteItemId)</c> das comissões, que é o que torna a geração idempotente), uma
/// oficina com cliente, veículo, mecânico e gerente, e os serviços montados à mão.
///
/// Três FAKES, um por fronteira de módulo:
/// <list type="bullet">
///   <item>a porta do orçamento (<c>QuoteItem</c> é do módulo <c>orcamento</c> e a implementação real
///   lê SQL em <c>quote_items</c>): com o fake o teste diz exatamente quais itens foram executados,
///   que é o dado de entrada de FIN-04;</item>
///   <item>o despachante de eventos, que só coleciona: assim o teste afirma sobre as CHAVES
///   publicadas (<c>payment.received</c>, <c>payment.pending</c>, <c>receivable.overdue</c>) sem
///   depender do módulo <c>mensagens</c>;</item>
///   <item>o PIX: <see cref="FinancePix"/> sem <c>IIntegrationSettingsReader</c> devolve <c>null</c>,
///   que é o comportamento de INTEGRACOES §7 quando a oficina não configurou PIX.</item>
/// </list>
///
/// <c>IServiceOrderService</c> NÃO é injetado: sem a porta do módulo <c>os</c>, o
/// <c>PaymentService</c> escreve <c>PaidTotal</c>/<c>PaymentStatus</c> na OS que ele mesmo carregou —
/// e é justamente esse caminho que o teste precisa exercitar, porque é o que roda num processo onde
/// só o financeiro está registrado.
/// </summary>
public sealed class FinanceiroBanco : IDisposable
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

        public IDomainEvent? Ultimo(string chave) => Eventos.LastOrDefault(e => e.EventKey == chave);
    }

    /// <summary>Porta do orçamento controlada pelo teste. <see cref="Itens"/> é indexado por OS.</summary>
    public sealed class PortaFake : IFinanceQuotePort
    {
        public Dictionary<Guid, List<ItemComissionavel>> Itens { get; } = [];
        public bool Disponivel { get; set; } = true;
        public bool OrcamentoDisponivel => Disponivel;

        public Task<IReadOnlyList<ItemComissionavel>> ItensComissionaveisAsync(Guid tenantId, Guid osId, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<ItemComissionavel>>(
                Disponivel && Itens.TryGetValue(osId, out var itens) ? itens : []);
    }

    private readonly SqliteConnection _conn;
    private readonly TenantFake _tenant = new();

    /// <summary>Contador do <c>Code</c> dos serviços de catálogo criados pelo teste (único por tenant).</summary>
    private int _proximoCodigoDeCatalogo;

    public Guid TenantId { get; } = Guid.CreateVersion7();
    public Guid OutroTenantId { get; } = Guid.CreateVersion7();
    public Guid ClienteId { get; private set; }
    public Guid VeiculoId { get; private set; }
    public Guid MecanicoId { get; private set; }
    public Guid GerenteId { get; private set; }

    public FinanceiroBanco(Action<TenantSettings>? ajustarSettings = null)
    {
        _conn = new SqliteConnection("DataSource=:memory:");
        _conn.Open();

        using var db = NovoSemTenant();
        db.Database.EnsureCreated();

        db.Tenants.Add(new Tenant { Id = TenantId, Name = "Oficina Maré", Slug = "mare", Timezone = "America/Sao_Paulo" });
        db.Tenants.Add(new Tenant { Id = OutroTenantId, Name = "Outra Oficina", Slug = "outra" });

        // Financeiro LIGADO por padrão: é o cenário do módulo instalado. Quem quer testar desligado
        // passa `cfg => cfg.FinanceEnabled = false`.
        var settings = new TenantSettings { TenantId = TenantId, FinanceEnabled = true, CommissionEnabled = true };
        ajustarSettings?.Invoke(settings);
        db.TenantSettings.Add(settings);
        db.TenantSettings.Add(new TenantSettings { TenantId = OutroTenantId });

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

        var mecanico = new AppUser
        {
            TenantId = TenantId,
            Name = "Mecânico Teste",
            Email = "mecanico@mare.local",
            Role = UserRole.Mechanic,
            IsActive = true,
            PasswordHash = "hash",
            DefaultCommissionPercent = 10m,
        };
        db.AppUsers.Add(mecanico);
        MecanicoId = mecanico.Id;

        var gerente = new AppUser
        {
            TenantId = TenantId,
            Name = "Gerente Teste",
            Email = "gerente@mare.local",
            Role = UserRole.Manager,
            IsActive = true,
            PasswordHash = "hash",
        };
        db.AppUsers.Add(gerente);
        GerenteId = gerente.Id;

        db.SaveChanges();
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
        _tenant.UserId = usuarioId;
        _tenant.Role = (papel ?? UserRole.Manager).ToString();
        _tenant.UserName = "Usuário Teste";
        return Criar();
    }

    private AppDbContext Criar()
    {
        var opcoes = new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_conn).Options;
        return new AppDbContext(opcoes, _tenant);
    }

    /// <summary>Monta os três serviços do módulo sobre um <c>AppDbContext</c>, com porta e despachante fakes.</summary>
    public Servicos Montar(AppDbContext db, PortaFake? porta = null)
    {
        var despachante = new DespachanteFake();
        var uow = new UnitOfWork(db, despachante);
        var log = new ActivityLogger(db, new TenantAtualDe(TenantId));
        var pix = new FinancePix();
        var pagamentos = new PaymentService(db, uow, log, pix, NullLogger<PaymentService>.Instance);
        var parcelas = new ReceivableService(db, uow, log, pagamentos, pix);
        var fake = porta ?? new PortaFake();
        // Porta REAL do lado equipe: o acréscimo de comissão por nível é lido do banco.
        var comissoes = new CommissionService(db, uow, log, fake, new TeamLevelReader(db));

        // Contas a pagar (FIN-05): mesmo `uow` e mesmo `log`, para o teste enxergar os eventos e as
        // linhas de auditoria dos dois lados do caixa na mesma lista.
        var numeros = new NumberSequenceService(db);
        var contas = new PayableService(db, uow, log, numeros);
        var contasFixas = new PayableScheduleService(db, uow, log, numeros);

        return new Servicos(db, uow, despachante, pagamentos, parcelas, comissoes, fake, contas, contasFixas);
    }

    public sealed record Servicos(
        AppDbContext Db,
        IUnitOfWork Uow,
        DespachanteFake Despachante,
        IPaymentService Pagamentos,
        IReceivableService Parcelas,
        ICommissionService Comissoes,
        PortaFake Porta,
        IPayableService Contas,
        IPayableScheduleService ContasFixas);

    // ───────────────────────── Contas a pagar ─────────────────────────

    /// <summary>
    /// Semeia as categorias padrão e devolve a de <paramref name="code"/>. Usa o MESMO caminho do
    /// provisionamento, então o teste prova de quebra que o seed funciona.
    /// </summary>
    public async Task<Guid> CategoriaAsync(AppDbContext db, string code, CancellationToken ct = default)
    {
        await MareAuto.Infrastructure.Data.Seed.SeedData.SeedCategoriasDeDespesaAsync(db, TenantId, ct);
        return await db.ExpenseCategories.IgnoreQueryFilters()
            .Where(c => c.TenantId == TenantId && c.Code == code)
            .Select(c => c.Id)
            .FirstAsync(ct);
    }

    // ───────────────────────── Fábricas de cenário ─────────────────────────

    /// <summary>Uma OS PRONTA (o estado em que a entrega cobra o pagamento), com total aprovado.</summary>
    public ServiceOrder OsPronta(AppDbContext db, int numero, decimal total, Guid? mecanicoId = null)
    {
        var os = new ServiceOrder
        {
            TenantId = TenantId,
            Number = numero,
            CustomerId = ClienteId,
            VehicleId = VeiculoId,
            Status = ServiceOrderStatus.Ready,
            CustomerComplaint = "Barulho ao frear",
            MileageIn = 146_900,
            LaborTotal = total,
            Total = total,
            PaymentStatus = PaymentStatus.Pending,
            ReadyAt = DateTime.UtcNow.AddHours(-2),
            LeadMechanicId = mecanicoId ?? MecanicoId,
        };
        db.ServiceOrders.Add(os);
        return os;
    }

    /// <summary>Uma OS ENTREGUE, que é o gatilho da comissão (FIN-04).</summary>
    public ServiceOrder OsEntregue(AppDbContext db, int numero, decimal total, DateTime entregueEm,
        Guid? mecanicoId = null)
    {
        var os = OsPronta(db, numero, total, mecanicoId);
        os.Status = ServiceOrderStatus.Delivered;
        os.DeliveredAt = entregueEm;
        os.MileageOut = 147_000;
        return os;
    }

    /// <summary>Item de mão de obra executado, com executor e serviço de catálogo opcionais.</summary>
    public static ItemComissionavel Item(string descricao, decimal total, Guid? executorId = null, Guid? catalogoId = null) =>
        new(Guid.CreateVersion7(), descricao, "Labor", total, executorId, catalogoId);

    /// <summary>
    /// Serviço de catálogo com % de comissão própria (sobrepõe o padrão do mecânico).
    ///
    /// <c>ServiceCatalogItem</c> é entidade do módulo <c>catalogo</c>: <c>Code</c>, <c>Category</c> e
    /// <c>SearchText</c> são obrigatórios e <c>(TenantId, Code)</c> é ÚNICO. Dois serviços criados
    /// aqui sem código colidiam no <c>SaveChanges</c> — por isso o código é gerado por contador e o
    /// <c>SearchText</c> sai do helper do próprio catálogo (<c>CatalogText.Atualizar</c>), para a
    /// linha nascer exatamente como aquele módulo a cria.
    /// </summary>
    public Guid ServicoDeCatalogo(AppDbContext db, string nome, decimal? comissaoPercent)
    {
        var item = new ServiceCatalogItem
        {
            TenantId = TenantId,
            Code = $"TST{++_proximoCodigoDeCatalogo:D3}",
            Name = nome,
            Category = "Testes",
            PriceType = PriceType.Fixed,
            Price = 100m,
            CommissionPercent = comissaoPercent,
            IsActive = true,
        };
        CatalogText.Atualizar(item);
        db.ServiceCatalogItems.Add(item);
        return item.Id;
    }

    /// <summary>
    /// A PRÉ-CONDIÇÃO DE PAGAMENTO DA ENTREGA, exatamente como <c>DeliveryService.ConcluirAsync</c>
    /// a calcula (RN-26). Fica aqui, e não no serviço, porque o gate é do módulo <c>os</c>: o
    /// financeiro só alimenta <c>PaidTotal</c> e <c>PaymentStatus</c>. Se o <c>os</c> mudar a conta,
    /// este helper é o lugar que denuncia.
    /// </summary>
    public static bool EntregaLiberada(ServiceOrder os, bool financeiroLigado, bool pagarDepoisNoCorpo = false) =>
        !financeiroLigado
        || os.PaidTotal >= os.Total
        || pagarDepoisNoCorpo
        || os.PaymentStatus is PaymentStatus.Paid or PaymentStatus.Later;

    /// <summary><see cref="ICurrentTenant"/> fixo, para o <c>ActivityLogger</c> ter tenant fora de requisição.</summary>
    internal sealed class TenantAtualDe(Guid tenantId) : ICurrentTenant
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
