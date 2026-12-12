using MareAuto.Domain.Abstractions;
using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;
using MareAuto.Infrastructure.Data;
using MareAuto.Infrastructure.Services.Catalog;
using MareAuto.Infrastructure.Services.Common;
using MareAuto.Infrastructure.Services.Portfolio;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

namespace MareAuto.Tests.Portfolio;

/// <summary>
/// Banco e serviços do módulo <c>portfolio</c> para teste: SQLite em memória com o
/// <c>AppDbContext</c> REAL (mesmas <c>Configuration</c>s, mesmos índices únicos) e o serviço
/// montado à mão, sem container de DI — o teste enxerga exatamente o que entra.
///
/// DUAS OFICINAS, SEMPRE. Esta é a escolha que faz o conjunto valer algo: a rota pública é anônima,
/// o filtro global de tenant está desligado nela, e o erro que ela pode cometer não é um 500 — é
/// mostrar o catálogo da oficina vizinha numa página bonita. Um banco de teste com um tenant só
/// nunca pegaria isso, porque "tudo" e "só o meu" dão o mesmo resultado quando existe um só.
/// </summary>
public sealed class PortfolioBanco : IDisposable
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

    /// <summary>
    /// Storage em memória que MARCA a URL como assinada. É o que permite provar que a capa sai por
    /// <c>GetUrl</c> e não como chave crua: <c>&lt;img src&gt;</c> não manda <c>Authorization</c>, e
    /// a chave crua volta 404 mostrando a silhueta do fallback (ver <c>ImagemDoCarro</c>).
    /// </summary>
    public sealed class StorageFake : IFileStorage
    {
        public string Provider => "Memoria";

        public List<(string Chave, TimeSpan? Validade)> UrlsPedidas { get; } = [];

        public string GetUrl(string key, TimeSpan? ttl = null)
        {
            UrlsPedidas.Add((key, ttl));
            return $"/api/arquivos/{key}?t=assinado";
        }

        public Task<StoredFile> SaveAsync(string key, string contentType, Stream content, CancellationToken ct) =>
            Task.FromResult(new StoredFile(key, GetUrl(key), contentType, 0));

        public Task<FileContent?> OpenAsync(string key, CancellationToken ct) => Task.FromResult<FileContent?>(null);

        public Task<bool> ExistsAsync(string key, CancellationToken ct) => Task.FromResult(true);

        public Task DeleteAsync(string key, CancellationToken ct) => Task.CompletedTask;

        public bool ValidateAccessToken(string key, string? token) => true;
    }

    public const string BaseDoFront = "https://app.mareauto.local";

    private readonly SqliteConnection _conn;
    private readonly TenantFake _tenant = new();
    private readonly IConfiguration _cfg;

    public Guid TenantId { get; } = Guid.CreateVersion7();
    public Guid OutroTenantId { get; } = Guid.CreateVersion7();

    public Guid FilialMucuripeId { get; private set; }
    public Guid FilialMessejanaId { get; private set; }

    public Guid PastilhasId { get; private set; }
    public Guid DiscoId { get; private set; }
    public Guid OleoId { get; private set; }
    public Guid RetificaInativaId { get; private set; }
    public Guid DiagnosticoPorHoraId { get; private set; }
    public Guid ServicoDoVizinhoId { get; private set; }

    public StorageFake Storage { get; } = new();

    /// <summary>Telefone da oficina (E.164 sem <c>+</c>), para a escada do WhatsApp da vitrine.</summary>
    public const string TelefoneDaOficina = "5585999990000";

    public const string TelefoneDaFilial = "5585988887777";

    public PortfolioBanco(bool multifilial = false)
    {
        _cfg = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["App:BaseUrl"] = BaseDoFront,
        }).Build();

        _conn = new SqliteConnection("DataSource=:memory:");
        _conn.Open();

        using var db = NovoSemTenant();
        db.Database.EnsureCreated();

        db.Tenants.Add(new Tenant
        {
            Id = TenantId,
            Name = "Maré Auto Serviços LTDA",
            TradeName = "Maré Auto",
            Slug = "mare",
            Phone = TelefoneDaOficina,
            LogoUrl = "/brand/mare.svg",
            Street = "Rua do Mucuripe",
            Number = "500",
            District = "Mucuripe",
            City = "Fortaleza",
            State = "CE",
            ZipCode = "60165-000",
        });
        db.Tenants.Add(new Tenant
        {
            Id = OutroTenantId,
            Name = "Oficina do Vizinho",
            Slug = "vizinho",
            Phone = "5585977776666",
            City = "Fortaleza",
            State = "CE",
        });

        db.TenantSettings.Add(new TenantSettings
        {
            TenantId = TenantId,
            MultiBranchEnabled = multifilial,
            DefaultHourlyRate = 120m,
        });
        db.TenantSettings.Add(new TenantSettings { TenantId = OutroTenantId, DefaultHourlyRate = 120m });

        var mucuripe = new Branch
        {
            TenantId = TenantId,
            Name = "Mucuripe",
            IsDefault = true,
            Phone = TelefoneDaFilial,
            Street = "Rua do Mucuripe",
            Number = "500",
            District = "Mucuripe",
            City = "Fortaleza",
            State = "CE",
            ZipCode = "60165-000",
        };
        var messejana = new Branch
        {
            TenantId = TenantId,
            Name = "Messejana",
            City = "Fortaleza",
            State = "CE",
        };
        db.Branches.AddRange(mucuripe, messejana);
        FilialMucuripeId = mucuripe.Id;
        FilialMessejanaId = messejana.Id;

        PastilhasId = SemearServico(db, TenantId, "FREIO-PAST", "Troca de pastilhas dianteiras", "Freios", 1, 189.90m,
            minutos: 60, garantiaDias: 90, garantiaKm: 5000, descricao: "Pastilha nova e limpeza do sistema.");
        DiscoId = SemearServico(db, TenantId, "FREIO-DISCO", "Troca de disco de freio", "Freios", 2, 350.00m, minutos: 90);
        OleoId = SemearServico(db, TenantId, "MOTOR-OLEO", "Troca de óleo e filtro", "Motor", 3, 160.00m, minutos: 40);
        RetificaInativaId = SemearServico(db, TenantId, "MOTOR-RETIFICA", "Retífica de motor", "Motor", 4, 6500.00m,
            ativo: false);
        DiagnosticoPorHoraId = SemearServico(db, TenantId, "ELET-DIAG", "Diagnóstico elétrico", "Elétrica", 5, 0m,
            minutos: 90, porHora: true);

        ServicoDoVizinhoId = SemearServico(db, OutroTenantId, "SUSP-ALINHA", "Alinhamento do vizinho", "Suspensão", 1,
            99.90m, minutos: 40);

        db.SaveChanges();
    }

    private static Guid SemearServico(
        AppDbContext db, Guid tenantId, string codigo, string nome, string categoria, int ordem, decimal preco,
        int minutos = 0, int? garantiaDias = null, int? garantiaKm = null, bool ativo = true,
        bool porHora = false, string? descricao = null)
    {
        var s = new ServiceCatalogItem
        {
            TenantId = tenantId,
            Code = codigo,
            Name = nome,
            Category = categoria,
            SortOrder = ordem,
            Price = preco,
            PriceType = porHora ? PriceType.Hourly : PriceType.Fixed,
            StandardMinutes = minutos,
            WarrantyDays = garantiaDias,
            WarrantyKm = garantiaKm,
            IsActive = ativo,
            Description = descricao,
        };
        CatalogText.Atualizar(s);
        db.ServiceCatalogItems.Add(s);
        return s.Id;
    }

    // ───────────────────────── vitrines prontas ─────────────────────────

    /// <summary>
    /// Semeia uma vitrine direto no banco (sem passar pelo criador), para o teste da rota pública
    /// começar do estado que interessa.
    /// </summary>
    public PortfolioSettings SemearVitrine(
        Guid tenantId, string slug, bool publicada = true, bool mostraPrecos = false, Guid? filialId = null,
        string[]? categoriasOcultas = null, Guid[]? servicosOcultos = null, string? capa = null,
        string? whatsapp = null)
    {
        using var db = NovoSemTenant();
        var vitrine = new PortfolioSettings
        {
            TenantId = tenantId,
            BranchId = filialId,
            Slug = slug,
            IsPublished = publicada,
            ShowPrices = mostraPrecos,
            Headline = "Mecânica completa no Mucuripe",
            About = "Oficina de bairro, orçamento antes de mexer.",
            Hours = "Seg a sex, 8h às 18h",
            Highlights = ["Garantia de 90 dias"],
            CategoriesHidden = categoriasOcultas ?? [],
            ServiceIdsHidden = servicosOcultos ?? [],
            CoverStorageKey = capa,
            WhatsappNumber = whatsapp,
        };
        db.PortfolioSettings.Add(vitrine);
        db.SaveChanges();
        return vitrine;
    }

    // ───────────────────────── contextos e serviços ─────────────────────────

    /// <summary>Contexto sem recorte: seed, worker e a rota PÚBLICA (que não tem claim de tenant).</summary>
    public AppDbContext NovoSemTenant()
    {
        _tenant.TenantId = null;
        _tenant.UserId = null;
        _tenant.UserName = null;
        return Criar();
    }

    /// <summary>Contexto recortado no tenant, como numa requisição autenticada do criador.</summary>
    public AppDbContext Novo(Guid? tenantId = null)
    {
        _tenant.TenantId = tenantId ?? TenantId;
        _tenant.UserId = Guid.CreateVersion7();
        _tenant.Role = nameof(UserRole.Owner);
        _tenant.UserName = "Dono Teste";
        return Criar();
    }

    private AppDbContext Criar()
    {
        var opcoes = new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_conn).Options;
        return new AppDbContext(opcoes, _tenant);
    }

    /// <summary>O serviço do módulo sobre um contexto, com o <c>ActivityLogger</c> real.</summary>
    public PortfolioService Servico(AppDbContext db, Guid? tenantId = null) =>
        new(db, new ActivityLogger(db, new TenantAtualDe(tenantId ?? TenantId)), _cfg);

    private sealed class TenantAtualDe(Guid tenantId) : ICurrentTenant
    {
        public Guid? TenantId => tenantId;
        public Guid? BranchId => null;
        public Guid? UserId => null;
        public string? Role => null;
        public string? UserName => "Dono Teste";
        public string? Email => null;
        public bool IsAuthenticated => false;
    }

    public void Dispose()
    {
        _conn.Dispose();
        GC.SuppressFinalize(this);
    }
}
