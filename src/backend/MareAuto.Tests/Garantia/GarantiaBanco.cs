using MareAuto.Domain.Abstractions;
using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;
using MareAuto.Domain.Events;
using MareAuto.Infrastructure.Data;
using MareAuto.Infrastructure.Services.Common;
using MareAuto.Infrastructure.Services.Warranties;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace MareAuto.Tests.Garantia;

/// <summary>
/// Banco e serviços do módulo <c>garantia</c> para teste: SQLite em memória com o <c>AppDbContext</c>
/// REAL (mesmas <c>Configuration</c>s, mesmos índices — inclusive o único de
/// <c>(TenantId, QuoteItemId)</c>, que é o que torna a geração idempotente), uma oficina com cliente,
/// veículo e mecânico, e os serviços montados à mão.
///
/// A porta do orçamento é um FAKE: <c>QuoteItem</c> é do módulo <c>orcamento</c> e a implementação
/// real lê SQL em <c>quote_items</c>. Com o fake o teste diz exatamente quais itens foram entregues,
/// que é o dado de entrada de RN-27, sem depender daquele módulo.
///
/// O despachante de eventos também é fake e só coleciona: assim o teste afirma sobre as CHAVES
/// publicadas (<c>warranty.claimed</c>) sem depender do módulo <c>mensagens</c>.
/// </summary>
public sealed class GarantiaBanco : IDisposable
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
    /// Porta do orçamento controlada pelo teste. <see cref="Itens"/> é indexado por OS; o que não
    /// estiver lá devolve vazio. <see cref="Disponivel"/> simula o módulo <c>orcamento</c> ausente.
    /// </summary>
    public sealed class PortaFake : IGarantiaQuotePort
    {
        public Dictionary<Guid, List<ItemEntregue>> Itens { get; } = [];
        public bool Disponivel { get; set; } = true;
        public bool OrcamentoDisponivel => Disponivel;

        public Task<IReadOnlyList<ItemEntregue>> ItensParaGarantiaAsync(Guid tenantId, Guid osId, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<ItemEntregue>>(
                Disponivel && Itens.TryGetValue(osId, out var itens) ? itens : []);

        public Task<IReadOnlyList<ItemEntregue>> ItensCobertosAsync(Guid tenantId, Guid osId, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<ItemEntregue>>(
                Disponivel && Itens.TryGetValue(osId, out var itens)
                    ? itens.Where(i => i.CobertoPorGarantia).ToList()
                    : []);
    }

    private readonly SqliteConnection _conn;
    private readonly TenantFake _tenant = new();

    public Guid TenantId { get; } = Guid.CreateVersion7();
    public Guid OutroTenantId { get; } = Guid.CreateVersion7();
    public Guid ClienteId { get; private set; }
    public Guid VeiculoId { get; private set; }
    public Guid MecanicoId { get; private set; }

    public GarantiaBanco(Action<TenantSettings>? ajustarSettings = null)
    {
        _conn = new SqliteConnection("DataSource=:memory:");
        _conn.Open();

        using var db = NovoSemTenant();
        db.Database.EnsureCreated();

        db.Tenants.Add(new Tenant { Id = TenantId, Name = "Oficina Maré", Slug = "mare", Timezone = "America/Sao_Paulo" });
        db.Tenants.Add(new Tenant { Id = OutroTenantId, Name = "Outra Oficina", Slug = "outra" });

        var settings = new TenantSettings { TenantId = TenantId };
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
        };
        db.AppUsers.Add(mecanico);
        MecanicoId = mecanico.Id;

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

    /// <summary>Monta o serviço de garantia sobre um <c>AppDbContext</c>, com porta e despachante fakes.</summary>
    public Servicos Montar(AppDbContext db, PortaFake? porta = null)
    {
        var despachante = new DespachanteFake();
        var uow = new UnitOfWork(db, despachante);
        var log = new ActivityLogger(db, new TenantAtualDe(TenantId));
        var fake = porta ?? new PortaFake();
        var servico = new WarrantyService(db, log, fake, NullLogger<WarrantyService>.Instance);
        return new Servicos(db, uow, despachante, servico, fake);
    }

    public sealed record Servicos(
        AppDbContext Db,
        IUnitOfWork Uow,
        DespachanteFake Despachante,
        IWarrantyService Garantias,
        PortaFake Porta);

    // ───────────────────────── Fábricas de cenário ─────────────────────────

    /// <summary>
    /// Uma OS entregue, com km de saída e data de entrega. Sem passar <paramref name="veiculoId"/>
    /// usa o veículo padrão.
    /// </summary>
    public ServiceOrder OsEntregue(AppDbContext db, int numero, DateTime entregueEm, int kmSaida = 150_000,
        Guid? veiculoId = null, Guid? mecanicoId = null, Guid? garantiaDeOsId = null)
    {
        var os = new ServiceOrder
        {
            TenantId = TenantId,
            Number = numero,
            CustomerId = ClienteId,
            VehicleId = veiculoId ?? VeiculoId,
            Status = ServiceOrderStatus.Delivered,
            Origin = garantiaDeOsId is null ? ServiceOrderOrigin.WalkIn : ServiceOrderOrigin.Warranty,
            WarrantyOfServiceOrderId = garantiaDeOsId,
            CustomerComplaint = "Barulho ao frear",
            MileageIn = kmSaida - 100,
            MileageOut = kmSaida,
            DeliveredAt = entregueEm,
            LeadMechanicId = mecanicoId ?? MecanicoId,
            CreatedAt = entregueEm.AddDays(-2),
        };
        db.ServiceOrders.Add(os);
        return os;
    }

    /// <summary>Uma OS de retorno em garantia, ainda ABERTA (não entregue).</summary>
    public ServiceOrder OsDeRetorno(AppDbContext db, int numero, Guid osOriginalId, Guid? veiculoId = null)
    {
        var os = new ServiceOrder
        {
            TenantId = TenantId,
            Number = numero,
            CustomerId = ClienteId,
            VehicleId = veiculoId ?? VeiculoId,
            Status = ServiceOrderStatus.CheckedIn,
            Origin = ServiceOrderOrigin.Warranty,
            WarrantyOfServiceOrderId = osOriginalId,
            CustomerComplaint = "O barulho voltou",
            CreatedAt = DateTime.UtcNow,
        };
        db.ServiceOrders.Add(os);
        return os;
    }

    /// <summary>Item entregue de mão de obra com garantia própria.</summary>
    public static ItemEntregue Item(string descricao, int? dias = null, int? km = null, string tipo = "Labor") =>
        new(Guid.CreateVersion7(), descricao, tipo, dias, km, CobertoPorGarantia: false);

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
