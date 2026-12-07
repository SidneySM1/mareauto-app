using MareAuto.Domain.Abstractions;
using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;
using MareAuto.Infrastructure.Data;
using MareAuto.Infrastructure.Services.Common;
using MareAuto.Infrastructure.Services.Tecnico;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace MareAuto.Tests.Tecnico;

/// <summary>
/// Banco do módulo <c>tecnico</c> para teste: SQLite em memória com o <c>AppDbContext</c> REAL —
/// mesmas <c>Configuration</c>s, mesmo filtro global de tenant, mesmos tipos de coluna. É o que
/// permite provar com o MESMO caminho de código da API que o acervo de uma oficina não enxerga o da
/// outra.
///
/// <b>A fixture nasce igual ao provisionamento</b> (<c>SeedData.ProvisionarTenantAsync</c>): tenant,
/// <c>TenantSettings</c>, filial PADRÃO, as duas <c>NumberSequence</c> e o usuário Dono. Nada disso
/// é usado pelo módulo <c>tecnico</c> — e é exatamente por isso que está aqui. Um defeito passou por
/// 1.976 testes num banco de teste mais amigável que a produção; a fixture que mente sobre o estado
/// inicial é o lugar onde isso acontece.
///
/// <b><see cref="BaseEntity.CreatedAt"/> usa o relógio REAL</b> (<c>DateTime.UtcNow</c> no
/// inicializador da propriedade). Toda linha criada no mesmo teste nasce no mesmo instante, então
/// quem testa a ORDEM estampa <c>CreatedAt</c> à mão — ver <see cref="Link"/>.
/// </summary>
public sealed class TecnicoBanco : IDisposable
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

    /// <summary><see cref="TimeProvider"/> fixo: o uso registrado tem de ter data previsível.</summary>
    public sealed class RelogioFixo(DateTime agora) : TimeProvider
    {
        public DateTime Agora { get; set; } = agora;
        public override DateTimeOffset GetUtcNow() => new(DateTime.SpecifyKind(Agora, DateTimeKind.Utc), TimeSpan.Zero);
    }

    public static readonly DateTime AgoraUtc = new(2026, 12, 7, 13, 30, 0, DateTimeKind.Utc);

    private readonly SqliteConnection _conn;
    private readonly TenantFake _tenant = new();

    public Guid TenantId { get; } = Guid.CreateVersion7();
    public Guid OutroTenantId { get; } = Guid.CreateVersion7();
    public Guid DonoId { get; private set; }
    public Guid FilialId { get; private set; }

    /// <summary>Gol 2012 da oficina (o mesmo veículo dos testes de <c>BuscasProntas</c>).</summary>
    public Guid GolId { get; private set; }

    /// <summary>CG 160 2018 — moto, para o recorte por categoria.</summary>
    public Guid Cg160Id { get; private set; }

    public TecnicoBanco()
    {
        _conn = new SqliteConnection("DataSource=:memory:");
        _conn.Open();

        using var db = NovoSemTenant();
        db.Database.EnsureCreated();

        Provisionar(db, TenantId, "Oficina Maré", "mare");
        Provisionar(db, OutroTenantId, "Oficina do Vizinho", "vizinho");

        var cliente = new Customer
        {
            TenantId = TenantId,
            Name = "Sidney Mota",
            Phone = "5585988887777",
            IsActive = true,
        };
        cliente.AtualizarSearchText();
        db.Customers.Add(cliente);

        var gol = new Vehicle
        {
            TenantId = TenantId,
            CustomerId = cliente.Id,
            Plate = "ABC1D23",
            PlateFormat = PlateFormat.Mercosul,
            Category = VehicleCategory.Car,
            Brand = "Volkswagen",
            Model = "GOL 1.6 MI TOTAL FLEX 8V 4P",
            ModelFamily = "Gol",
            ModelYear = 2012,
            Status = VehicleStatus.Active,
        };
        gol.AtualizarSearchText();
        db.Vehicles.Add(gol);
        GolId = gol.Id;

        var cg = new Vehicle
        {
            TenantId = TenantId,
            CustomerId = cliente.Id,
            Plate = "DEF4G56",
            PlateFormat = PlateFormat.Mercosul,
            Category = VehicleCategory.Motorcycle,
            Brand = "Honda",
            Model = "CG 160 FAN 160 ESDi",
            ModelFamily = "CG 160",
            ModelYear = 2018,
            Status = VehicleStatus.Active,
        };
        cg.AtualizarSearchText();
        db.Vehicles.Add(cg);
        Cg160Id = cg.Id;

        db.SaveChanges();
    }

    /// <summary>Tudo que <c>SeedData.ProvisionarTenantAsync</c> cria para uma oficina nova.</summary>
    private void Provisionar(AppDbContext db, Guid tenantId, string nome, string slug)
    {
        db.Tenants.Add(new Tenant { Id = tenantId, Name = nome, Slug = slug, Timezone = "America/Sao_Paulo", IsActive = true });
        db.TenantSettings.Add(new TenantSettings { TenantId = tenantId });

        var filial = new Branch { TenantId = tenantId, Name = nome, IsDefault = true, IsActive = true };
        db.Branches.Add(filial);

        db.NumberSequences.Add(new NumberSequence { TenantId = tenantId, Key = NumberSequenceKeys.ServiceOrder, NextValue = 1 });
        db.NumberSequences.Add(new NumberSequence { TenantId = tenantId, Key = NumberSequenceKeys.PurchaseOrder, NextValue = 1 });

        var dono = new AppUser
        {
            TenantId = tenantId,
            Name = $"Dono {nome}",
            Email = $"dono@{slug}.local",
            Role = UserRole.Owner,
            BranchId = filial.Id,
            IsActive = true,
            PasswordHash = "hash",
        };
        db.AppUsers.Add(dono);

        if (tenantId == TenantId)
        {
            DonoId = dono.Id;
            FilialId = filial.Id;
        }
    }

    /// <summary>Contexto sem recorte (seed e worker antes de escolher o tenant).</summary>
    public AppDbContext NovoSemTenant()
    {
        _tenant.TenantId = null;
        _tenant.UserId = null;
        return Criar();
    }

    /// <summary>Contexto recortado num tenant, como numa requisição autenticada.</summary>
    public AppDbContext Novo(Guid? tenantId = null, Guid? usuarioId = null, UserRole papel = UserRole.Owner)
    {
        _tenant.TenantId = tenantId ?? TenantId;
        _tenant.UserId = usuarioId ?? DonoId;
        _tenant.Role = papel.ToString();
        _tenant.UserName = "Usuário Teste";
        return Criar();
    }

    private AppDbContext Criar()
    {
        var opcoes = new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_conn).Options;
        return new AppDbContext(opcoes, _tenant);
    }

    /// <summary>Serviço montado como o DI monta, com relógio fixo.</summary>
    public (TechnicalLinkService Servico, IUnitOfWork Uow, RelogioFixo Relogio) Montar(AppDbContext db, DateTime? agora = null)
    {
        var relogio = new RelogioFixo(agora ?? AgoraUtc);
        var log = new ActivityLogger(db, new TenantAtualDe(db.TenantIdAtual ?? TenantId));
        var servico = new TechnicalLinkService(db, log, relogio);
        var uow = new UnitOfWork(db, new DespachanteVazio());
        return (servico, uow, relogio);
    }

    /// <summary>
    /// Um link do acervo. <paramref name="criadoEm"/> estampa <c>CreatedAt</c> à mão, porque
    /// <see cref="BaseEntity"/> usa o relógio real e toda linha de um teste nasceria no mesmo
    /// instante — o desempate por data da ordenação ficaria indefinido.
    /// </summary>
    public TechnicalLink Link(
        AppDbContext db,
        string titulo,
        TechnicalLinkKind tipo = TechnicalLinkKind.Diagrama,
        string? marca = null,
        string? familia = null,
        int? anoDe = null,
        int? anoAte = null,
        VehicleCategory? categoria = null,
        string? sistema = null,
        int usos = 0,
        bool ativo = true,
        Guid? tenantId = null,
        DateTime? criadoEm = null,
        string? url = null)
    {
        var link = new TechnicalLink
        {
            TenantId = tenantId ?? TenantId,
            Title = titulo,
            Url = url ?? $"https://exemplo.local/{Uri.EscapeDataString(titulo)}",
            Kind = tipo,
            Brand = marca,
            ModelFamily = familia,
            YearFrom = anoDe,
            YearTo = anoAte,
            Category = categoria,
            System = sistema,
            UsageCount = usos,
            IsActive = ativo,
            CreatedAt = criadoEm ?? AgoraUtc,
        };
        db.TechnicalLinks.Add(link);
        return link;
    }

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

    /// <summary>
    /// Despachante que não faz nada: o módulo <c>tecnico</c> não publica evento de domínio nenhum
    /// (consultar um diagrama não gera mensagem para ninguém), mas o <c>UnitOfWork</c> exige um.
    /// </summary>
    private sealed class DespachanteVazio : INotificationDispatcher
    {
        public Task DispatchAsync(MareAuto.Domain.Events.IDomainEvent evento, CancellationToken ct) => Task.CompletedTask;
    }

    public void Dispose()
    {
        _conn.Dispose();
        GC.SuppressFinalize(this);
    }
}
