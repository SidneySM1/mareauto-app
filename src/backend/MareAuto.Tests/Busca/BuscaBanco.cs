using MareAuto.Domain.Abstractions;
using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;
using MareAuto.Infrastructure.Data;
using MareAuto.Infrastructure.Services.Customers;
using MareAuto.Infrastructure.Services.Search;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using PlacaHelper = MareAuto.Domain.Common.Placa;

namespace MareAuto.Tests.Busca;

/// <summary>
/// Base dos testes do módulo <c>busca</c>: SQLite em memória com o modelo real (mesmas
/// <c>Configuration</c>s) e um <see cref="ICurrentTenant"/> ajustável — é o que permite provar que a
/// busca de uma oficina não enxerga dado da outra usando o MESMO caminho de código da API.
///
/// O SQLite não tem <c>pg_trgm</c>: o plano B por semelhança do <see cref="GlobalSearchService"/>
/// está atrás de <c>Database.IsNpgsql()</c> e portanto não roda aqui. Tudo que estes testes exercitam
/// é o caminho exato (<c>LIKE '%termo%'</c> sobre as colunas <c>SearchText</c>), que é o mesmo nos
/// dois provedores.
/// </summary>
public abstract class BuscaBanco : IDisposable
{
    protected sealed class TenantFake : ICurrentTenant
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
    protected readonly TenantFake Tenant = new();
    protected readonly Guid OficinaA = Guid.CreateVersion7();
    protected readonly Guid OficinaB = Guid.CreateVersion7();

    protected BuscaBanco()
    {
        _conn = new SqliteConnection("DataSource=:memory:");
        _conn.Open();

        using var db = Novo();
        db.Database.EnsureCreated();
        db.Tenants.Add(new Tenant { Id = OficinaA, Name = "Maré Auto", Slug = "mare" });
        db.Tenants.Add(new Tenant { Id = OficinaB, Name = "Oficina do Vizinho", Slug = "vizinho" });
        db.SaveChanges();
    }

    protected AppDbContext Novo()
    {
        var opt = new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_conn).Options;
        return new AppDbContext(opt, Tenant);
    }

    /// <summary>Contexto já recortado no tenant informado (como numa requisição autenticada).</summary>
    protected AppDbContext NoTenant(Guid tenantId)
    {
        Tenant.TenantId = tenantId;
        return Novo();
    }

    /// <summary>Serviço montado como o DI monta: contexto recortado + a busca de clientes do dono.</summary>
    protected static GlobalSearchService Servico(AppDbContext db) => new(db, new CustomerSearchService(db));

    /// <summary>Escopo de quem pode tudo (Dono). Os testes de papel passam o seu.</summary>
    protected static BuscaGlobalEscopo Dono(Guid? usuarioId = null) =>
        new(true, true, true, true, UserRole.Owner, usuarioId);

    // ───────────────────────── fábricas ─────────────────────────

    protected static Customer Cliente(Guid tenantId, string nome, string telefone = "5585999990000",
        string? documento = null, DateTime? ultimaVisita = null)
    {
        var c = new Customer
        {
            TenantId = tenantId,
            Type = CustomerType.Individual,
            Name = nome,
            Phone = telefone,
            Document = documento,
            PhoneIsWhatsApp = true,
            LastVisitAt = ultimaVisita,
        };
        c.AtualizarSearchText();
        return c;
    }

    protected static Vehicle Veiculo(Guid tenantId, Guid clienteId, string? placa, string marca = "Honda",
        string modelo = "Civic Sed. LXL 1.8 Flex", string familia = "Civic", int ano = 2008)
    {
        var v = new Vehicle
        {
            TenantId = tenantId,
            CustomerId = clienteId,
            Plate = placa,
            PlateFormat = PlacaHelper.Formato(placa),
            Brand = marca,
            Model = modelo,
            ModelFamily = familia,
            ModelYear = ano,
            CurrentMileage = 146_900,
        };
        v.AtualizarSearchText();
        return v;
    }

    protected static ServiceOrder Os(Guid tenantId, Customer cliente, Vehicle veiculo, int numero,
        ServiceOrderStatus status = ServiceOrderStatus.InProgress, DateTime? entregueEm = null)
    {
        var os = new ServiceOrder
        {
            TenantId = tenantId,
            Number = numero,
            CustomerId = cliente.Id,
            VehicleId = veiculo.Id,
            Status = status,
            Origin = ServiceOrderOrigin.WalkIn,
            DeliveredAt = entregueEm,
        };
        os.AtualizarSearchText(veiculo.Plate, cliente.Name, veiculo.ModelFamily);
        return os;
    }

    /// <summary>
    /// Mesma oficina, dados comparáveis: a OS #1234 do Civic ABC-1D23 do Sidney. A outra oficina
    /// recebe dados com os MESMOS termos de busca — é o que torna o vazamento visível se houver.
    /// </summary>
    protected void Semear()
    {
        Tenant.TenantId = null;   // seed sem recorte, como um worker
        using var db = Novo();

        var sidney = Cliente(OficinaA, "Sidney Mota", "5585999990000", "12345678909", new DateTime(2026, 6, 1, 12, 0, 0, DateTimeKind.Utc));
        var jose = Cliente(OficinaA, "José Antônio Pereira", "5585988887777");
        var vizinho = Cliente(OficinaB, "Sidney Mota", "5585999990000", "98765432100");
        db.Customers.AddRange(sidney, jose, vizinho);
        db.SaveChanges();

        var civic = Veiculo(OficinaA, sidney.Id, "ABC1D23");
        var gol = Veiculo(OficinaA, jose.Id, "DEF1234", "VW - VolksWagen", "Gol 1.0 Flex", "Gol", 2015);
        var civicDoVizinho = Veiculo(OficinaB, vizinho.Id, "ABC1D23");
        db.Vehicles.AddRange(civic, gol, civicDoVizinho);
        db.SaveChanges();

        db.ServiceOrders.AddRange(
            Os(OficinaA, sidney, civic, 1234),
            Os(OficinaA, sidney, civic, 1200, ServiceOrderStatus.Delivered, new DateTime(2026, 6, 1, 12, 0, 0, DateTimeKind.Utc)),
            Os(OficinaA, jose, gol, 1235),
            Os(OficinaB, vizinho, civicDoVizinho, 1234));
        db.SaveChanges();
    }

    public void Dispose()
    {
        _conn.Dispose();
        GC.SuppressFinalize(this);
    }
}
