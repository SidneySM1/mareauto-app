using MareAuto.Domain.Abstractions;
using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;
using MareAuto.Infrastructure.Data;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace MareAuto.Tests.Fundacao;

/// <summary>Filtro global de tenant do AppDbContext (FUN-01) com SQLite em memória.</summary>
public sealed class TenantFilterTests : IDisposable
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
    private readonly Guid _tenantA = Guid.CreateVersion7();
    private readonly Guid _tenantB = Guid.CreateVersion7();

    public TenantFilterTests()
    {
        _conn = new SqliteConnection("DataSource=:memory:");
        _conn.Open();

        using var db = Novo();
        db.Database.EnsureCreated();

        // Sem tenant atual (filtro desligado), como num seed/worker: TenantId explícito.
        db.Tenants.Add(new Tenant { Id = _tenantA, Name = "Oficina A", Slug = "a" });
        db.Tenants.Add(new Tenant { Id = _tenantB, Name = "Oficina B", Slug = "b" });
        db.Branches.Add(new Branch { TenantId = _tenantA, Name = "Filial A", IsDefault = true });
        db.Branches.Add(new Branch { TenantId = _tenantA, Name = "Filial A2" });
        db.Branches.Add(new Branch { TenantId = _tenantB, Name = "Filial B", IsDefault = true });
        db.AppUsers.Add(new AppUser { TenantId = _tenantA, Name = "Ana", Email = "ana@a.local", Role = UserRole.Owner, Specialties = ["Freios"] });
        db.AppUsers.Add(new AppUser { TenantId = _tenantB, Name = "Bia", Email = "ana@a.local", Role = UserRole.Owner });
        db.NumberSequences.Add(new NumberSequence { TenantId = _tenantA, Key = "OS", NextValue = 10 });
        db.SaveChanges();
    }

    private AppDbContext Novo()
    {
        var opt = new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_conn).Options;
        return new AppDbContext(opt, _tenant);
    }

    [Fact]
    public void Com_tenant_atual_so_ve_as_linhas_do_proprio_tenant()
    {
        _tenant.TenantId = _tenantA;
        using var db = Novo();

        Assert.Equal(2, db.Branches.Count());
        Assert.All(db.Branches.ToList(), b => Assert.Equal(_tenantA, b.TenantId));
        Assert.Equal("Ana", db.AppUsers.Single().Name);
        Assert.Equal(10, db.NumberSequences.Single().NextValue);

        _tenant.TenantId = _tenantB;
        using var db2 = Novo();
        Assert.Equal("Filial B", db2.Branches.Single().Name);
        Assert.Equal("Bia", db2.AppUsers.Single().Name);
        Assert.Empty(db2.NumberSequences);
    }

    [Fact]
    public void O_filtro_e_avaliado_a_cada_consulta_no_mesmo_contexto()
    {
        _tenant.TenantId = _tenantA;
        using var db = Novo();
        Assert.Equal(2, db.Branches.Count());

        _tenant.TenantId = _tenantB;
        Assert.Equal(1, db.Branches.Count());

        _tenant.TenantId = null;
        Assert.Equal(3, db.Branches.Count());
    }

    [Fact]
    public void Sem_tenant_atual_o_filtro_fica_desligado()
    {
        _tenant.TenantId = null;
        using var db = Novo();
        Assert.Equal(3, db.Branches.Count());
        Assert.Equal(2, db.AppUsers.Count());
    }

    [Fact]
    public void Tenant_vazio_nao_casa_com_nada()
    {
        _tenant.TenantId = Guid.Empty;   // autenticado sem claim tenant_id
        using var db = Novo();
        Assert.Empty(db.Branches);
    }

    [Fact]
    public void IgnoreQueryFilters_ve_todos_os_tenants()
    {
        _tenant.TenantId = _tenantA;
        using var db = Novo();
        Assert.Equal(3, db.Branches.IgnoreQueryFilters().Count());
    }

    [Fact]
    public void Entidades_sem_tenant_ficam_fora_do_filtro()
    {
        _tenant.TenantId = _tenantA;
        using var db = Novo();
        Assert.Equal(2, db.Tenants.Count());
        Assert.Empty(db.Model.FindEntityType(typeof(Tenant))!.GetDeclaredQueryFilters());
        Assert.NotEmpty(db.Model.FindEntityType(typeof(Branch))!.GetDeclaredQueryFilters());
    }

    [Fact]
    public void SaveChanges_preenche_TenantId_e_UpdatedAt()
    {
        _tenant.TenantId = _tenantA;
        using (var db = Novo())
        {
            var filial = new Branch { Name = "Nova" };   // sem TenantId
            db.Branches.Add(filial);
            db.SaveChanges();
            Assert.Equal(_tenantA, filial.TenantId);
            Assert.Null(filial.UpdatedAt);

            filial.Name = "Renomeada";
            db.SaveChanges();
            Assert.NotNull(filial.UpdatedAt);
        }

        _tenant.TenantId = _tenantB;
        using var outro = Novo();
        Assert.DoesNotContain(outro.Branches.ToList(), b => b.Name == "Renomeada");
    }

    [Fact]
    public void Gravar_entidade_de_outro_tenant_lanca()
    {
        _tenant.TenantId = _tenantA;
        using var db = Novo();
        db.Branches.Add(new Branch { TenantId = _tenantB, Name = "Intrusa" });
        Assert.Throws<InvalidOperationException>(() => db.SaveChanges());
    }

    [Fact]
    public void Gravar_sem_tenant_nenhum_lanca()
    {
        _tenant.TenantId = null;
        using var db = Novo();
        db.Branches.Add(new Branch { Name = "Sem dono" });
        Assert.Throws<InvalidOperationException>(() => db.SaveChanges());
    }

    [Fact]
    public void Array_de_string_funciona_fora_do_postgres()
    {
        _tenant.TenantId = _tenantA;
        using var db = Novo();
        var ana = db.AppUsers.Single();
        Assert.NotNull(ana.Specialties);
        Assert.Equal(["Freios"], ana.Specialties!);
    }

    [Fact]
    public void Colunas_em_snake_case()
    {
        using var db = Novo();
        var et = db.Model.FindEntityType(typeof(AppUser))!;
        Assert.Equal("tenant_id", et.FindProperty(nameof(AppUser.TenantId))!.GetColumnName());
        Assert.Equal("password_reset_token_hash", et.FindProperty(nameof(AppUser.PasswordResetTokenHash))!.GetColumnName());
        Assert.Equal("app_users", et.GetTableName());
        Assert.Equal("logo_url", AppDbContext.SnakeCase("LogoUrl"));
        Assert.Equal("xmin", AppDbContext.SnakeCase("xmin"));
        Assert.Equal("fipe_code", AppDbContext.SnakeCase("FipeCode"));
    }

    [Fact]
    public void PendingEvents_acumula_e_pode_ser_limpo()
    {
        using var db = Novo();
        db.AddEvent(new MareAuto.Domain.Events.GenericDomainEvent("teste.evento", _tenantA, "Branch", Guid.NewGuid()));
        Assert.Single(db.PendingEvents);
        db.PendingEvents.Clear();
        Assert.Empty(db.PendingEvents);
    }

    public void Dispose() => _conn.Dispose();
}
