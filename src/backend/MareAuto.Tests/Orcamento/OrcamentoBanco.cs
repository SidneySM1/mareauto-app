using MareAuto.Domain.Abstractions;
using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;
using MareAuto.Domain.Events;
using MareAuto.Infrastructure.Data;
using MareAuto.Infrastructure.Services.Catalog;
using MareAuto.Infrastructure.Services.Common;
using MareAuto.Infrastructure.Services.Niveis;
using MareAuto.Infrastructure.Services.NiveisEquipe;
using MareAuto.Infrastructure.Services.Quotes;
using MareAuto.Infrastructure.Services.Quotes.Jobs;
using MareAuto.Infrastructure.Services.Security;
using MareAuto.Infrastructure.Services.ServiceOrders;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;

namespace MareAuto.Tests.Orcamento;

/// <summary>
/// Banco e serviços do módulo <c>orcamento</c> para teste: SQLite em memória com o
/// <c>AppDbContext</c> REAL (mesmas <c>Configuration</c>s, mesmos índices), uma oficina com equipe,
/// cliente, veículo, catálogo (serviço + peça + fornecedor) e os serviços montados à mão — sem
/// container de DI, para o teste enxergar exatamente o que entra.
///
/// O <c>ServiceOrderService</c> é o REAL do módulo <c>os</c>: é o que faz os testes de T09/T11/T15
/// valerem algo, porque a transição passa pela máquina de estados de verdade, com a ponte
/// (<c>OsBridge</c>) lendo as tabelas <c>quotes</c>/<c>quote_items</c> por SQL cru — exatamente como
/// em produção.
///
/// O despachante de eventos é um FAKE que só coleciona: o teste afirma sobre as CHAVES publicadas
/// (<c>quote.sent</c>, <c>quote.approved</c>…) sem depender do módulo <c>mensagens</c>.
/// </summary>
public sealed class OrcamentoBanco : IDisposable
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

        public IDomainEvent? Ultimo(string chave) => Eventos.LastOrDefault(e => e.EventKey == chave);
    }

    /// <summary>Armazenamento em memória: o teste de assinatura do balcão não toca em disco.</summary>
    public sealed class StorageFake : IFileStorage
    {
        private readonly Dictionary<string, byte[]> _arquivos = new(StringComparer.Ordinal);

        public string Provider => "Memoria";

        public async Task<StoredFile> SaveAsync(string key, string contentType, Stream content, CancellationToken ct)
        {
            using var ms = new MemoryStream();
            await content.CopyToAsync(ms, ct);
            _arquivos[key] = ms.ToArray();
            return new StoredFile(key, "/memoria/" + key, contentType, ms.Length);
        }

        public Task<FileContent?> OpenAsync(string key, CancellationToken ct) =>
            Task.FromResult(_arquivos.TryGetValue(key, out var bytes)
                ? new FileContent(new MemoryStream(bytes), "application/octet-stream", bytes.Length, "arquivo")
                : null);

        public Task<bool> ExistsAsync(string key, CancellationToken ct) => Task.FromResult(_arquivos.ContainsKey(key));

        public Task DeleteAsync(string key, CancellationToken ct)
        {
            _arquivos.Remove(key);
            return Task.CompletedTask;
        }

        public string GetUrl(string key, TimeSpan? ttl = null) => "/memoria/" + key;

        public bool ValidateAccessToken(string key, string? token) => true;

        public int Quantidade => _arquivos.Count;

        /// <summary>
        /// Quantos arquivos têm o trecho na chave. Contar TUDO ficou frágil quando o envio do
        /// orçamento passou a guardar o PDF (ORC-13): o teste da assinatura quer saber da
        /// assinatura, não de quantos arquivos existem no mundo.
        /// </summary>
        public int QuantidadeCom(string trecho) =>
            _arquivos.Keys.Count(k => k.Contains(trecho, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>PNG 1×1 válido em base64, para a assinatura do balcão passar pela validação de aceite.</summary>
    public const string AssinaturaFake =
        "data:image/png;base64,iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mP8z8AAAwAB/AF/9p4AAAAASUVORK5CYII=";

    private readonly SqliteConnection _conn;
    private readonly TenantFake _tenant = new();
    private readonly IConfiguration _cfg;

    public Guid TenantId { get; } = Guid.CreateVersion7();
    public Guid OutroTenantId { get; } = Guid.CreateVersion7();
    public Guid ClienteId { get; private set; }
    public Guid VeiculoId { get; private set; }
    public Guid MecanicoId { get; private set; }
    public Guid RecepcaoId { get; private set; }
    public Guid GerenteId { get; private set; }
    public Guid ServicoId { get; private set; }
    public Guid ServicoPorHoraId { get; private set; }
    public Guid PecaId { get; private set; }
    public Guid KitId { get; private set; }
    public Guid FornecedorId { get; private set; }
    public StorageFake Storage { get; } = new();

    public OrcamentoBanco(Action<TenantSettings>? ajustarSettings = null)
    {
        _cfg = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["App:BaseUrl"] = "https://app.mareauto.local",
            ["PublicLinks:Secret"] = "segredo-de-teste-para-links-publicos-0123456789",
            ["Storage:MaxUploadMb"] = "10",
        }).Build();

        _conn = new SqliteConnection("DataSource=:memory:");
        _conn.Open();

        using var db = NovoSemTenant();
        db.Database.EnsureCreated();

        db.Tenants.Add(new Tenant { Id = TenantId, Name = "Oficina Maré", Slug = "mare", Timezone = "America/Sao_Paulo" });
        db.Tenants.Add(new Tenant { Id = OutroTenantId, Name = "Outra Oficina", Slug = "outra" });

        var settings = new TenantSettings
        {
            TenantId = TenantId,
            QuoteValidityDays = 7,
            QuoteReminderHours = 24,
            MaxDiscountPercentWithoutApproval = 10m,
            DefaultHourlyRate = 120m,
        };
        ajustarSettings?.Invoke(settings);
        db.TenantSettings.Add(settings);
        db.TenantSettings.Add(new TenantSettings { TenantId = OutroTenantId });

        db.NumberSequences.Add(new NumberSequence { TenantId = TenantId, Key = "OS", NextValue = 1 });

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
            HasTimingBelt = true,
        };
        veiculo.AtualizarSearchText();
        db.Vehicles.Add(veiculo);
        VeiculoId = veiculo.Id;

        MecanicoId = CriarUsuario(db, UserRole.Mechanic, "Mecânico Teste");
        RecepcaoId = CriarUsuario(db, UserRole.Receptionist, "Recepção Teste");
        GerenteId = CriarUsuario(db, UserRole.Manager, "Gerente Teste");

        // ── catálogo: um serviço fixo, um por hora, uma peça, um kit e um fornecedor ──
        var servico = new ServiceCatalogItem
        {
            TenantId = TenantId,
            Code = "PASTILHAS",
            Name = "Troca de pastilhas dianteiras",
            Category = "Freios",
            StandardMinutes = 60,
            PriceType = PriceType.Fixed,
            Price = 189.90m,
            WarrantyDays = 90,
            WarrantyKm = 5000,
        };
        CatalogText.Atualizar(servico);
        db.ServiceCatalogItems.Add(servico);
        ServicoId = servico.Id;

        var porHora = new ServiceCatalogItem
        {
            TenantId = TenantId,
            Code = "DIAG-ELETRICA",
            Name = "Diagnóstico elétrico",
            Category = "Elétrica",
            StandardMinutes = 90,
            PriceType = PriceType.Hourly,
            HourlyRate = null,
            Price = 180m,
        };
        CatalogText.Atualizar(porHora);
        db.ServiceCatalogItems.Add(porHora);
        ServicoPorHoraId = porHora.Id;

        var fornecedor = new Supplier { TenantId = TenantId, Name = "Retífica Central", LeadTimeDays = 5 };
        CatalogText.Atualizar(fornecedor);
        db.Suppliers.Add(fornecedor);
        FornecedorId = fornecedor.Id;

        var peca = new Part
        {
            TenantId = TenantId,
            Sku = "PAST-DIANT",
            Name = "Jogo de pastilhas dianteiras",
            Unit = "JG",
            CostPrice = 90m,
            SalePrice = 162m,
            MarkupPercent = 80m,
            WarrantyDays = 90,
            StockQuantity = 10m,
            PreferredSupplierId = fornecedor.Id,
        };
        CatalogText.Atualizar(peca);
        db.Parts.Add(peca);
        PecaId = peca.Id;

        var kit = new Kit { TenantId = TenantId, Code = "KIT-FREIO", Name = "Kit freio dianteiro" };
        CatalogText.Atualizar(kit);
        db.Kits.Add(kit);
        KitId = kit.Id;
        db.KitItems.Add(new KitItem { TenantId = TenantId, KitId = kit.Id, ServiceCatalogItemId = servico.Id, Quantity = 1m, SortOrder = 1 });
        db.KitItems.Add(new KitItem { TenantId = TenantId, KitId = kit.Id, PartId = peca.Id, Quantity = 1m, SortOrder = 2 });

        db.SaveChanges();
    }

    private Guid CriarUsuario(AppDbContext db, UserRole papel, string nome)
    {
        var u = new AppUser
        {
            TenantId = TenantId,
            Name = nome,
            Email = $"{papel}@mare.local".ToLowerInvariant(),
            Role = papel,
            IsActive = true,
            PasswordHash = "hash",
        };
        db.AppUsers.Add(u);
        return u.Id;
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
        _tenant.UserId = usuarioId ?? RecepcaoId;
        _tenant.Role = (papel ?? UserRole.Receptionist).ToString();
        _tenant.UserName = "Usuário Teste";
        return Criar();
    }

    private AppDbContext Criar()
    {
        var opcoes = new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_conn).Options;
        return new AppDbContext(opcoes, _tenant);
    }

    /// <summary>Monta os serviços do orçamento (e os da OS de que eles dependem) sobre um contexto.</summary>
    /// <summary>
    /// Serviços SEM o gerador de PDF (ORC-13): é como uma instalação que não o tem, e prova que o
    /// envio do orçamento continua funcionando em texto.
    /// </summary>
    public Servicos MontarSemPdf(AppDbContext db) => Montar(db, comPdf: false);

    public Servicos Montar(AppDbContext db) => Montar(db, comPdf: true);

    private Servicos Montar(AppDbContext db, bool comPdf)
    {
        var despachante = new DespachanteFake();
        var uow = new UnitOfWork(db, despachante);
        var log = new ActivityLogger(db, new TenantAtualDe(TenantId));
        var tokens = new PublicLinkTokens(_cfg);
        var links = new OsLinks(tokens, _cfg, db);
        var ponte = new OsBridge(db, NullLogger<OsBridge>.Instance);
        var anexos = new AttachmentService(db, Storage, log, _cfg);
        var aceites = new AcceptanceService(db, anexos, log);
        var catalogo = new CatalogSearchService(db);

        var os = new ServiceOrderService(db, uow, log, new NumberSequenceService(db), ponte, links,
            NullLogger<ServiceOrderService>.Instance);

        // As portas REAIS de `niveis`: o teste do desconto do nível e do limite de desconto exercita
        // a leitura de verdade (escada, estado do cliente, degrau da equipe), não um fake.
        var quotes = new QuoteService(db, uow, log, os, links, NullLogger<QuoteService>.Instance, catalogo,
            new TierReader(db), new TeamLevelReader(db),
            comPdf ? new OrcamentoPdfService(db, Storage) : null);
        var aprovacao = new QuoteApprovalService(db, uow, log, os, quotes, aceites, links);
        var estimativas = new EstimateService(db, uow, log, os, quotes);
        var expiracao = new QuoteExpirationJob(db, uow, log, os, quotes, NullLogger<QuoteExpirationJob>.Instance);
        var lembrete = new QuoteReminderJob(db, uow, log, os, quotes, NullLogger<QuoteReminderJob>.Instance);

        return new Servicos(db, uow, despachante, os, quotes, aprovacao, estimativas, expiracao,
            lembrete, links, ponte, tokens, aceites);
    }

    /// <summary>Tudo o que um teste precisa ter em mão.</summary>
    public sealed record Servicos(
        AppDbContext Db,
        IUnitOfWork Uow,
        DespachanteFake Despachante,
        IServiceOrderService Os,
        QuoteService Quotes,
        QuoteApprovalService Aprovacao,
        EstimateService Estimativas,
        QuoteExpirationJob Expiracao,
        QuoteReminderJob Lembrete,
        OsLinks Links,
        OsBridge Ponte,
        IPublicLinkTokens Tokens,
        AcceptanceService Aceites);

    /// <summary>
    /// Cria uma OS pronta para orçar, no status pedido. Vai por <c>CriarPelaNovaEntradaAsync</c>
    /// (T03) e, quando preciso, ajusta o status direto — o teste de transição é o das rotas de
    /// orçamento, não o da criação.
    /// </summary>
    public async Task<ServiceOrder> CriarOsAsync(Servicos s, ServiceOrderStatus status = ServiceOrderStatus.CheckedIn,
        string queixa = "Barulho na frente ao frear")
    {
        var r = await s.Os.CriarPelaNovaEntradaAsync(new NovaEntrada(
            TenantId, ClienteId, VeiculoId, queixa,
            Km: 146_900, AtorId: RecepcaoId, AtorNome: "Recepção Teste", AtorPapel: UserRole.Receptionist), default);
        Assert.True(r.Ok, r.Erro?.Mensagem);

        var os = r.Os!;
        if (status != ServiceOrderStatus.CheckedIn)
        {
            os.Status = status;
            os.CheckInIncomplete = false;
            await s.Db.SaveChangesAsync();
        }

        s.Despachante.Eventos.Clear();
        return os;
    }

    /// <summary><see cref="ICurrentTenant"/> fixo, para o <c>ActivityLogger</c> ter ator fora de requisição.</summary>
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
