using MareAuto.Domain.Abstractions;
using MareAuto.Domain.Entities;
using MareAuto.Infrastructure.Data;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace MareAuto.Tests.Catalogo;

/// <summary>
/// Banco de teste do módulo <c>catalogo</c>: SQLite em memória com o filtro de tenant ligado, uma
/// oficina com <c>TenantSettings</c> (o valor-hora padrão entra nas contas) e o catálogo padrão já
/// semeado quando o teste pedir. Uma conexão por instância; <c>Dispose</c> derruba o banco.
/// </summary>
public sealed class CatalogoBanco : IDisposable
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
    public decimal ValorHoraPadrao { get; }

    public CatalogoBanco(decimal valorHoraPadrao = 120.00m)
    {
        ValorHoraPadrao = valorHoraPadrao;
        _conn = new SqliteConnection("DataSource=:memory:");
        _conn.Open();

        using var db = NovoSemTenant();
        db.Database.EnsureCreated();
        db.Tenants.Add(new Tenant { Id = TenantId, Name = "Oficina Teste", Slug = "teste" });
        db.Tenants.Add(new Tenant { Id = OutroTenantId, Name = "Outra Oficina", Slug = "outra" });
        db.TenantSettings.Add(new TenantSettings { TenantId = TenantId, DefaultHourlyRate = valorHoraPadrao });
        db.TenantSettings.Add(new TenantSettings { TenantId = OutroTenantId, DefaultHourlyRate = 200m });
        db.SaveChanges();
    }

    /// <summary>Contexto sem recorte (como no seed/worker): precisa de <c>TenantId</c> explícito.</summary>
    public AppDbContext NovoSemTenant()
    {
        _tenant.TenantId = null;
        return Criar();
    }

    /// <summary>Contexto recortado na oficina de teste (como numa requisição autenticada).</summary>
    public AppDbContext Novo(Guid? tenantId = null)
    {
        _tenant.TenantId = tenantId ?? TenantId;
        _tenant.UserId = Guid.CreateVersion7();
        return Criar();
    }

    private AppDbContext Criar()
    {
        var opcoes = new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_conn).Options;
        return new AppDbContext(opcoes, _tenant);
    }

    public void Dispose() => _conn.Dispose();
}
