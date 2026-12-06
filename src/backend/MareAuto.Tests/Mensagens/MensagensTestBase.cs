using MareAuto.Domain.Abstractions;
using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;
using MareAuto.Infrastructure.Data;
using MareAuto.Infrastructure.Services.Messaging;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace MareAuto.Tests.Mensagens;

/// <summary>
/// Base dos testes do módulo <c>mensagens</c> que precisam de banco: SQLite em memória com o
/// <c>AppDbContext</c> real (mesmas Configurations da produção) e um tenant com equipe.
/// </summary>
public abstract class MensagensTestBase : IDisposable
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
    protected readonly Guid TenantId = Guid.CreateVersion7();

    protected MensagensTestBase()
    {
        _conn = new SqliteConnection("DataSource=:memory:");
        _conn.Open();

        using var db = NovoDb();
        db.Database.EnsureCreated();

        db.Tenants.Add(new Tenant { Id = TenantId, Name = "Oficina Maré", Slug = "mare", Timezone = "America/Sao_Paulo" });
        db.TenantSettings.Add(new TenantSettings { TenantId = TenantId });
        db.SaveChanges();

        Tenant.TenantId = TenantId;
    }

    protected AppDbContext NovoDb()
    {
        var opcoes = new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_conn).Options;
        return new AppDbContext(opcoes, Tenant);
    }

    /// <summary>Cria um usuário ativo (com senha, para contar como "usuário ativo" do papel).</summary>
    protected Guid CriarUsuario(AppDbContext db, UserRole papel, string? telefone = null, bool notifica = true, bool ativo = true)
    {
        var u = new AppUser
        {
            TenantId = TenantId,
            Name = $"{papel} Teste",
            Email = $"{papel}-{Guid.NewGuid():N}@mare.local".ToLowerInvariant(),
            Role = papel,
            Phone = telefone,
            IsActive = ativo,
            NotifyByWhatsApp = notifica,
            PasswordHash = "hash",
        };
        db.AppUsers.Add(u);
        db.SaveChanges();
        return u.Id;
    }

    protected OutboxMessage NovaMensagem(string eventKey, string destino, OutboxStatus status = OutboxStatus.Pending,
        string? dedupeKey = null, Guid? clienteId = null, bool marketing = false, DateTime? criadaEm = null)
    {
        var m = new OutboxMessage
        {
            TenantId = TenantId,
            Channel = OutboxChannel.WhatsAppText,
            Destination = destino,
            Body = "texto",
            EventKey = eventKey,
            EntityType = "ServiceOrder",
            EntityId = Guid.CreateVersion7(),
            CustomerId = clienteId,
            IsMarketing = marketing,
            DedupeKey = dedupeKey ?? DedupePolicy.Chave(TenantId, eventKey, "ServiceOrder", Guid.CreateVersion7(), destino, "WhatsAppCustomer"),
            ScheduledFor = DateTime.UtcNow,
            Status = status,
        };
        if (criadaEm is DateTime quando) m.CreatedAt = quando;
        return m;
    }

    protected static MessagingSqlLookup LookupReal(AppDbContext db) =>
        new(db, NullLogger<MessagingSqlLookup>.Instance);

    public void Dispose()
    {
        _conn.Dispose();
        GC.SuppressFinalize(this);
    }
}
