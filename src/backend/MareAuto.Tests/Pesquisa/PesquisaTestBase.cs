using MareAuto.Domain.Abstractions;
using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;
using MareAuto.Domain.Events;
using MareAuto.Infrastructure.Data;
using MareAuto.Infrastructure.Services.Common;
using MareAuto.Infrastructure.Services.Security;
using MareAuto.Infrastructure.Services.Survey;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

namespace MareAuto.Tests.Pesquisa;

/// <summary>
/// Base dos testes do módulo pesquisa: SQLite em memória com o tenant, o cliente e o mecânico já
/// criados, mais os dublês do que é de outro módulo (a OS, pela porta <see cref="IPesquisaOsPort"/>)
/// e do dispatcher de notificações (que só registra os eventos despachados).
/// </summary>
public abstract class PesquisaTestBase : IDisposable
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

    /// <summary>Dublê da porta do módulo `os`: a lista de OS entregues é montada pelo teste.</summary>
    protected sealed class OsFake : IPesquisaOsPort
    {
        public List<OsEntregueParaPesquisa> Entregues { get; } = [];

        public Task<IReadOnlyList<OsEntregueParaPesquisa>> EntreguesAsync(Guid tenantId, DateTime de, DateTime ate, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<OsEntregueParaPesquisa>>(
                Entregues.Where(e => e.EntregueEm >= de && e.EntregueEm <= ate).OrderBy(e => e.EntregueEm).ToList());

        public Task<OsEntregueParaPesquisa?> ObterAsync(Guid tenantId, Guid osId, CancellationToken ct) =>
            Task.FromResult(Entregues.FirstOrDefault(e => e.OsId == osId));

        public Task<IReadOnlyDictionary<Guid, OsEntregueParaPesquisa>> ResumosAsync(
            Guid tenantId, IReadOnlyCollection<Guid> osIds, CancellationToken ct) =>
            Task.FromResult<IReadOnlyDictionary<Guid, OsEntregueParaPesquisa>>(
                Entregues.Where(e => osIds.Contains(e.OsId)).ToDictionary(e => e.OsId));
    }

    /// <summary>Dispatcher falso: guarda os eventos em vez de gravar Notification/OutboxMessage.</summary>
    protected sealed class DispatcherFake : INotificationDispatcher
    {
        public List<IDomainEvent> Eventos { get; } = [];

        public Task DispatchAsync(IDomainEvent evento, CancellationToken ct)
        {
            Eventos.Add(evento);
            return Task.CompletedTask;
        }

        public IDomainEvent? Primeiro(string chave) => Eventos.FirstOrDefault(e => e.EventKey == chave);
        public int Quantos(string chave) => Eventos.Count(e => e.EventKey == chave);
    }

    protected sealed class RelogioFixo(DateTime agora) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => new(agora, TimeSpan.Zero);
    }

    protected const string Segredo = "segredo-de-teste-com-mais-de-32-caracteres";
    protected static readonly DateTime AgoraUtc = new(2026, 12, 6, 12, 0, 0, DateTimeKind.Utc);

    protected static readonly IConfiguration Config = new ConfigurationBuilder()
        .AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["App:BaseUrl"] = "https://app.mareauto.local",
            ["PublicLinks:Secret"] = Segredo,
        })
        .Build();

    private readonly SqliteConnection _conn;

    protected readonly TenantFake Tenant = new();
    protected readonly OsFake Os = new();
    protected readonly DispatcherFake Dispatcher = new();
    protected readonly PublicLinkTokens Tokens = new(Segredo);

    protected Guid TenantId { get; } = Guid.CreateVersion7();
    protected Guid OutroTenantId { get; } = Guid.CreateVersion7();
    protected Guid ClienteId { get; } = Guid.CreateVersion7();
    protected Guid MecanicoId { get; } = Guid.CreateVersion7();

    protected PesquisaTestBase()
    {
        _conn = new SqliteConnection("DataSource=:memory:");
        _conn.Open();

        using var db = NovoContexto();
        db.Database.EnsureCreated();

        db.Tenants.Add(new Tenant { Id = TenantId, Name = "Oficina Maré", Slug = "mare", Phone = "5585999990000", IsActive = true });
        db.Tenants.Add(new Tenant { Id = OutroTenantId, Name = "Outra", Slug = "outra", IsActive = true });
        db.TenantSettings.Add(new TenantSettings { TenantId = TenantId, SurveyEnabled = true, SurveyDelayHours = 24 });
        db.Customers.Add(new Customer
        {
            Id = ClienteId,
            TenantId = TenantId,
            Name = "Sidney Mota",
            Phone = "5585988887777",
            PhoneIsWhatsApp = true,
            WhatsAppTransactionalAllowed = true,
        });
        db.AppUsers.Add(new AppUser
        {
            Id = MecanicoId,
            TenantId = TenantId,
            Name = "João Mecânico",
            Email = "joao@mare.local",
            Role = UserRole.Mechanic,
            IsActive = true,
        });
        db.SaveChanges();

        Tenant.TenantId = TenantId;
    }

    protected AppDbContext NovoContexto()
    {
        var opcoes = new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_conn).Options;
        return new AppDbContext(opcoes, Tenant);
    }

    /// <summary>Serviço com tudo ligado no mesmo contexto (como no escopo de uma requisição).</summary>
    protected (AppDbContext Db, SurveyService Servico) Servico(DateTime? agora = null)
    {
        var db = NovoContexto();
        var uow = new UnitOfWork(db, Dispatcher);
        var servico = new SurveyService(db, Tokens, uow, new ActivityLogger(db, Tenant), Os, Config,
            new RelogioFixo(agora ?? AgoraUtc));
        return (db, servico);
    }

    /// <summary>OS entregue de mentira, com consentimento e WhatsApp liberados por padrão.</summary>
    protected OsEntregueParaPesquisa OsEntregue(int numero, DateTime entregueEm, bool consentimento = true, bool whatsApp = true) =>
        new(Guid.CreateVersion7(), numero, ClienteId, "5585988887777", whatsApp, consentimento,
            "Honda Civic 2008", "ABC1D23", entregueEm, MecanicoId);

    /// <summary>Pesquisa já respondida, para os testes de lista e de resumo.</summary>
    protected SatisfactionSurvey PesquisaRespondida(short nota, Guid? osId = null, DateTime? respondidaEm = null) => new()
    {
        TenantId = TenantId,
        ServiceOrderId = osId ?? Guid.CreateVersion7(),
        CustomerId = ClienteId,
        MechanicId = MecanicoId,
        SentAt = (respondidaEm ?? AgoraUtc).AddDays(-1),
        AnsweredAt = respondidaEm ?? AgoraUtc,
        Score = nota,
        FollowUpRequired = nota <= NpsCategorias.NotaDetrator,
    };

    public void Dispose()
    {
        _conn.Dispose();
        GC.SuppressFinalize(this);
    }
}
