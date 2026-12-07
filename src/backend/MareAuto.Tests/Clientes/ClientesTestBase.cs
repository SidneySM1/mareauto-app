using MareAuto.Domain.Abstractions;
using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;
using MareAuto.Infrastructure.Data;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace MareAuto.Tests.Clientes;

/// <summary>
/// Base dos testes do módulo `clientes`: SQLite em memória com o modelo real (mesmas
/// <c>Configuration</c>s, mesmos índices) e um <see cref="ICurrentTenant"/> ajustável, para exercitar
/// também o recorte por tenant.
/// </summary>
public abstract class ClientesTestBase : IDisposable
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
    protected readonly Guid TenantA = Guid.CreateVersion7();
    protected readonly Guid TenantB = Guid.CreateVersion7();

    protected ClientesTestBase()
    {
        _conn = new SqliteConnection("DataSource=:memory:");
        _conn.Open();

        using var db = Novo();
        db.Database.EnsureCreated();
        db.Tenants.Add(new Tenant { Id = TenantA, Name = "Oficina A", Slug = "a" });
        db.Tenants.Add(new Tenant { Id = TenantB, Name = "Oficina B", Slug = "b" });
        // TenantSettings existe porque o PROVISIONAMENTO real cria a linha, e código que lê flag de
        // módulo (o resumo da ficha lê `FinanceEnabled`) se comportaria diferente aqui e na produção.
        // Fixture mais amigável que a produção já escondeu defeito nesta base.
        db.TenantSettings.Add(new TenantSettings { TenantId = TenantA });
        db.TenantSettings.Add(new TenantSettings { TenantId = TenantB });
        db.SaveChanges();
    }

    protected AppDbContext Novo()
    {
        var opt = new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_conn).Options;
        return new AppDbContext(opt, Tenant);
    }

    /// <summary>Contexto já recortado no tenant informado (como numa requisição autenticada).</summary>
    protected AppDbContext NovoNoTenant(Guid tenantId)
    {
        Tenant.TenantId = tenantId;
        return Novo();
    }

    protected static Customer NovoCliente(Guid tenantId, string nome = "Sidney Mota", string telefone = "5585999990000",
        string? documento = null, CustomerType tipo = CustomerType.Individual, bool temWhatsApp = true)
    {
        var c = new Customer
        {
            TenantId = tenantId,
            Type = tipo,
            Name = nome,
            Phone = telefone,
            Document = documento,
            PhoneIsWhatsApp = temWhatsApp,
        };
        c.AtualizarSearchText();
        return c;
    }

    public void Dispose()
    {
        _conn.Dispose();
        GC.SuppressFinalize(this);
    }
}
