using MareAuto.Domain.Abstractions;
using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;
using MareAuto.Domain.Events;
using MareAuto.Infrastructure.Data;
using MareAuto.Infrastructure.Services.Common;
using MareAuto.Infrastructure.Services.Security;
using MareAuto.Infrastructure.Services.ServiceOrders;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;

namespace MareAuto.Tests.Os;

/// <summary>
/// Banco e serviços do módulo <c>os</c> para teste: SQLite em memória com o <c>AppDbContext</c> REAL
/// (mesmas <c>Configuration</c>s, mesmos índices), uma oficina com equipe, cliente e veículo, e os
/// serviços montados à mão — sem container de DI, para o teste enxergar exatamente o que entra.
///
/// O despachante de eventos é um FAKE que só coleciona: assim o teste afirma sobre as CHAVES
/// publicadas (<c>service_order.ready</c>…) sem depender do módulo <c>mensagens</c>.
/// </summary>
public sealed class OsBanco : IDisposable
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
    }

    /// <summary>Armazenamento em memória: o teste de assinatura/anexo não toca em disco.</summary>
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
    }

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
    public StorageFake Storage { get; } = new();

    public OsBanco(Action<TenantSettings>? ajustarSettings = null)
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

        // Os termos vêm preenchidos como no provisionamento real (SeedData.ProvisionarTenantAsync):
        // sem eles, o termo de entrega sairia vazio e o teste não exercitaria o snapshot.
        var settings = new TenantSettings
        {
            TenantId = TenantId,
            CheckInTermText = Infrastructure.Data.Seed.SeedData.TermoDeCheckInPadrao,
            DeliveryTermText = Infrastructure.Data.Seed.SeedData.TermoDeEntregaPadrao,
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

        // Dois veículos extras: o seed demo precisa de frota para criar as OS abertas sem repetir
        // veículo (uma OS aberta por veículo), e a lista/Kanban ganham variedade.
        foreach (var (placa, marca, modelo, familia, ano, km) in new[]
                 {
                     ("DEF4G56", "Volkswagen", "Gol 1.0 Flex 12V 5p", "Gol", 2014, 98_400),
                     ("GHI7J89", "Fiat", "Strada Working 1.4 Flex 8V CE", "Strada", 2015, 187_200),
                 })
        {
            var extra = new Vehicle
            {
                TenantId = TenantId,
                CustomerId = cliente.Id,
                Plate = placa,
                PlateFormat = PlateFormat.Mercosul,
                Brand = marca,
                Model = modelo,
                ModelFamily = familia,
                ModelYear = ano,
                CurrentMileage = km,
                HasTimingBelt = true,
            };
            extra.AtualizarSearchText();
            db.Vehicles.Add(extra);
        }

        MecanicoId = CriarUsuario(db, UserRole.Mechanic, "Mecânico Teste");
        RecepcaoId = CriarUsuario(db, UserRole.Receptionist, "Recepção Teste");
        GerenteId = CriarUsuario(db, UserRole.Manager, "Gerente Teste");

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

    /// <summary>Monta os serviços da OS sobre um <c>AppDbContext</c>, com o despachante fake.</summary>
    public Servicos Montar(AppDbContext db)
    {
        var despachante = new DespachanteFake();
        var uow = new UnitOfWork(db, despachante);
        var log = new ActivityLogger(db, new TenantAtualDe(TenantId));
        var tokens = new PublicLinkTokens(_cfg);
        var links = new OsLinks(tokens, _cfg, db);
        var ponte = new OsBridge(db, NullLogger<OsBridge>.Instance);
        var termos = new OsTermos(db);
        var anexos = new AttachmentService(db, Storage, log, _cfg);
        var aceites = new AcceptanceService(db, anexos, log);
        var os = new ServiceOrderService(db, uow, log, new NumberSequenceService(db), ponte, links,
            NullLogger<ServiceOrderService>.Instance);
        var checkin = new CheckInService(db, uow, log, aceites, anexos, termos);
        var entrega = new DeliveryService(db, uow, log, os, aceites, ponte, links, termos);
        var impressao = new PrintService(db, ponte, anexos, termos);
        var timeline = new TimelineService(db, anexos);

        return new Servicos(db, uow, despachante, os, checkin, entrega, aceites, anexos, impressao, timeline,
            links, ponte, tokens);
    }

    /// <summary>Tudo o que um teste precisa ter em mão.</summary>
    public sealed record Servicos(
        AppDbContext Db,
        IUnitOfWork Uow,
        DespachanteFake Despachante,
        IServiceOrderService Os,
        CheckInService CheckIn,
        DeliveryService Entrega,
        AcceptanceService Aceites,
        AttachmentService Anexos,
        PrintService Impressao,
        TimelineService Timeline,
        OsLinks Links,
        OsBridge Ponte,
        IPublicLinkTokens Tokens);

    /// <summary>
    /// Dá à OS um orçamento com um item aprovado e concluído, para as transições T11/T13/T15/T23
    /// passarem pelas pré-condições de DOMINIO §3.
    /// </summary>
    /// <remarks>
    /// POR QUE ISSO VIROU NECESSÁRIO. Estes testes passavam sem orçamento nenhum, mas passavam por
    /// ACIDENTE: a <c>OsBridge</c> lê <c>quotes</c>/<c>quote_items</c> por SQL cru e, enquanto o
    /// módulo <c>orcamento</c> não existia, a tabela não existia, a ponte degradava em silêncio e os
    /// fatos vinham com os PADRÕES PERMISSIVOS de <c>Fatos</c> (<c>ItensNoOrcamento = 1</c>,
    /// <c>TemOrcamentoAberto = true</c>). Quando o <c>orcamento</c> entrou na árvore, a tabela passou
    /// a existir vazia, a ponte parou de degradar e os portões passaram a valer de verdade — 36
    /// testes caíram de uma vez, nenhum deles por defeito de código novo. O comportamento correto é
    /// o de agora: não se envia orçamento vazio nem se marca Pronto com item aprovado em aberto.
    /// </remarks>
    public async Task<Guid> DarOrcamentoAprovadoAsync(AppDbContext db, Guid osId, string descricao = "Pastilhas dianteiras",
        decimal valor = 320m)
    {
        var orcamento = new Quote
        {
            TenantId = TenantId,
            ServiceOrderId = osId,
            Version = 1,
            Status = QuoteStatus.Sent,
            CurrentRound = 1,
            SentAt = DateTime.UtcNow,
            LaborTotal = valor,
            Total = valor,
            ApprovedTotal = valor,
        };
        db.Quotes.Add(orcamento);
        db.QuoteItems.Add(new QuoteItem
        {
            TenantId = TenantId,
            QuoteId = orcamento.Id,
            Round = 1,
            Type = QuoteItemType.Labor,
            Description = descricao,
            Quantity = 1m,
            UnitPrice = valor,
            Total = valor,
            Urgency = Urgency.Recommended,
            // Aprovado E concluído: aprovado destrava T15, concluído destrava T23 (um item aprovado
            // em aberto é exatamente o que o Pronto tem de recusar).
            ApprovalStatus = ApprovalStatus.Approved,
            ApprovalAt = DateTime.UtcNow,
            ExecutionStatus = ExecutionStatus.Done,
            CompletedAt = DateTime.UtcNow,
            SortOrder = 1,
        });
        await db.SaveChangesAsync();
        return orcamento.Id;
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
