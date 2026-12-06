using MareAuto.Domain.Abstractions;
using MareAuto.Domain.Entities;
using MareAuto.Infrastructure.Data;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace MareAuto.Tests.Auditoria;

/// <summary>
/// Base dos testes do módulo <c>auditoria</c>: SQLite em memória, duas oficinas e uma trilha de
/// <c>ActivityLog</c> plantada à mão (o módulo é só leitura, então o cenário é o dado, não a escrita).
/// O <c>ICurrentTenant</c> falso liga e desliga o filtro global como a requisição faria.
/// </summary>
public abstract class AuditoriaTesteBase : IDisposable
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

    protected readonly SqliteConnection Conexao;
    protected readonly TenantFake Tenant = new();

    protected readonly Guid OficinaA = Guid.CreateVersion7();
    protected readonly Guid OficinaB = Guid.CreateVersion7();
    protected readonly Guid Ana = Guid.CreateVersion7();
    protected readonly Guid Bruno = Guid.CreateVersion7();
    protected readonly Guid OsId = Guid.CreateVersion7();

    /// <summary>Base de tempo fixa: os testes de período comparam contra datas conhecidas.</summary>
    protected static readonly DateTime Base = new(2026, 12, 1, 12, 0, 0, DateTimeKind.Utc);

    protected AuditoriaTesteBase()
    {
        Conexao = new SqliteConnection("DataSource=:memory:");
        Conexao.Open();

        using var db = Novo();
        db.Database.EnsureCreated();

        db.Tenants.Add(new Tenant { Id = OficinaA, Name = "Oficina A", Slug = "a", Timezone = "America/Sao_Paulo" });
        db.Tenants.Add(new Tenant { Id = OficinaB, Name = "Oficina B", Slug = "b", Timezone = "America/Sao_Paulo" });

        // Oficina A: 5 registros, atores e entidades variados.
        Adicionar(db, OficinaA, Base.AddDays(-30), "ServiceOrder", OsId, "service_order.created", Ana, "Ana Souza",
            """{"numero":1234,"status":"CheckedIn"}""");
        Adicionar(db, OficinaA, Base.AddDays(-10), "ServiceOrder", OsId, "service_order.updated", Ana, "Ana Souza",
            """{"total":{"de":1000.0,"para":1289.9},"status":{"de":"Approved","para":"InProgress"}}""", destaque: true);
        Adicionar(db, OficinaA, Base.AddDays(-5), "Quote", Guid.CreateVersion7(), "quote.sent", Bruno, "Bruno Lima",
            """{"antes":{"status":"Draft"},"depois":{"status":"Sent","validoAte":"2026-12-08"}}""");
        Adicionar(db, OficinaA, Base.AddDays(-1), "Customer", Guid.CreateVersion7(), "customer.deleted", Bruno, "Bruno Lima", null);
        Adicionar(db, OficinaA, Base, "AppUser", Ana, "usuario.login", Ana, "Ana Souza", """{"ip":"10.0.0.1"}""");

        // Oficina B: nada daqui pode aparecer nas consultas da A.
        Adicionar(db, OficinaB, Base.AddDays(-2), "ServiceOrder", Guid.CreateVersion7(), "service_order.created",
            Guid.CreateVersion7(), "Carla Dias", """{"numero":7}""", destaque: true);
        Adicionar(db, OficinaB, Base, "Customer", Guid.CreateVersion7(), "customer.updated", null, "Sistema", null);

        db.SaveChanges();
    }

    private static void Adicionar(AppDbContext db, Guid tenantId, DateTime at, string entidade, Guid entidadeId, string acao,
        Guid? atorId, string ator, string? changes, bool destaque = false) =>
        db.ActivityLogs.Add(new ActivityLog
        {
            TenantId = tenantId,
            At = at,
            EntityType = entidade,
            EntityId = entidadeId,
            Action = acao,
            ActorId = atorId,
            ActorName = ator,
            ChangesJson = changes,
            Highlight = destaque,
            Ip = "10.0.0.1",
        });

    protected AppDbContext Novo()
    {
        var opcoes = new DbContextOptionsBuilder<AppDbContext>().UseSqlite(Conexao).Options;
        return new AppDbContext(opcoes, Tenant);
    }

    /// <summary>Contexto já recortado na oficina A, como numa requisição autenticada.</summary>
    protected AppDbContext ComoOficinaA()
    {
        Tenant.TenantId = OficinaA;
        Tenant.UserId = Ana;
        return Novo();
    }

    public void Dispose()
    {
        Conexao.Dispose();
        GC.SuppressFinalize(this);
    }
}
