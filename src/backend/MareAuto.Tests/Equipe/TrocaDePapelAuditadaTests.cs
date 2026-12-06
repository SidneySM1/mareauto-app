using MareAuto.Domain.Abstractions;
using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;
using MareAuto.Infrastructure.Data;
using MareAuto.Infrastructure.Services.Common;
using MareAuto.Infrastructure.Services.Team;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace MareAuto.Tests.Equipe;

/// <summary>
/// Troca de papel (<c>PUT /api/equipe/{id}</c>): grava <c>ActivityLog</c> na MESMA transação, com papel
/// antigo, novo, aviso de vigência e <c>Highlight</c>. Reproduz o corpo do endpoint sobre o
/// <see cref="AppDbContext"/> real (SQLite em memória) — o que vale testar é o par
/// "mudou o papel" + "ficou auditado", que é o critério de EQP-01.
/// </summary>
public sealed class TrocaDePapelAuditadaTests : IDisposable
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
    private readonly Guid _tenantId = Guid.CreateVersion7();
    private readonly Guid _ownerId = Guid.CreateVersion7();
    private readonly Guid _alvoId = Guid.CreateVersion7();

    public TrocaDePapelAuditadaTests()
    {
        _conn = new SqliteConnection("DataSource=:memory:");
        _conn.Open();

        using var db = Novo();
        db.Database.EnsureCreated();
        db.Tenants.Add(new Tenant { Id = _tenantId, Name = "Oficina", Slug = "oficina" });
        db.AppUsers.Add(new AppUser
        {
            Id = _ownerId, TenantId = _tenantId, Name = "Dona Ana", Email = "ana@oficina.local",
            Role = UserRole.Owner, PasswordHash = "hash", IsActive = true,
        });
        db.AppUsers.Add(new AppUser
        {
            Id = _alvoId, TenantId = _tenantId, Name = "Carlos", Email = "carlos@oficina.local",
            Role = UserRole.MechanicAssistant, PasswordHash = "hash", IsActive = true,
        });
        db.SaveChanges();

        _tenant.TenantId = _tenantId;
        _tenant.UserId = _ownerId;
        _tenant.Role = UserRoles.Owner;
        _tenant.UserName = "Dona Ana";
    }

    private AppDbContext Novo()
    {
        var opcoes = new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_conn).Options;
        return new AppDbContext(opcoes, _tenant);
    }

    [Fact]
    public async Task Troca_de_papel_grava_activity_log_com_de_para_e_vigencia()
    {
        using var db = Novo();
        var log = new ActivityLogger(db, _tenant);

        var alvo = await db.AppUsers.FirstAsync(u => u.Id == _alvoId);
        var ownersAtivos = await db.AppUsers.CountAsync(u => u.Role == UserRole.Owner && u.IsActive);

        var falha = TeamRules.PodeTrocarPapel(_ownerId, UserRole.Owner, alvo, UserRole.Mechanic, ownersAtivos);
        Assert.Equal(TeamRuleFailure.Nenhuma, falha);

        var papelAnterior = alvo.Role;
        alvo.Role = UserRole.Mechanic;
        log.Log("AppUser", alvo.Id, TeamRules.AcaoPapelAlterado,
            TeamRules.AuditoriaDeTrocaDePapel(papelAnterior, alvo.Role), highlight: true);
        await db.SaveChangesAsync();

        using var leitura = Novo();
        Assert.Equal(UserRole.Mechanic, (await leitura.AppUsers.FirstAsync(u => u.Id == _alvoId)).Role);

        var linha = await leitura.ActivityLogs.SingleAsync(l => l.EntityId == _alvoId);
        Assert.Equal("AppUser", linha.EntityType);
        Assert.Equal(TeamRules.AcaoPapelAlterado, linha.Action);
        Assert.Equal(_ownerId, linha.ActorId);
        Assert.Equal("Dona Ana", linha.ActorName);
        Assert.True(linha.Highlight);
        Assert.NotNull(linha.ChangesJson);
        Assert.Contains("MechanicAssistant", linha.ChangesJson);
        Assert.Contains("Mechanic\"", linha.ChangesJson);
        // O papel novo só vale no próximo acesso: o claim `role` do access token dura 8 h.
        Assert.Contains("proximo_acesso", linha.ChangesJson);
    }

    [Fact]
    public async Task Rebaixar_o_ultimo_owner_nao_passa_e_nao_audita()
    {
        using var db = Novo();
        var outroOwner = Guid.CreateVersion7();
        var owner = await db.AppUsers.FirstAsync(u => u.Id == _ownerId);
        var ownersAtivos = await db.AppUsers.CountAsync(u => u.Role == UserRole.Owner && u.IsActive);

        Assert.Equal(1, ownersAtivos);
        Assert.Equal(TeamRuleFailure.UltimoOwner,
            TeamRules.PodeTrocarPapel(outroOwner, UserRole.Owner, owner, UserRole.Manager, ownersAtivos));
        Assert.Empty(db.ActivityLogs);
    }

    public void Dispose() => _conn.Dispose();
}
