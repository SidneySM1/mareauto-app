using System.Text.Json;
using MareAuto.Domain.Abstractions;
using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;
using MareAuto.Infrastructure.Data;
using MareAuto.Infrastructure.Services.Ai;
using MareAuto.Infrastructure.Services.Catalog;
using MareAuto.Infrastructure.Services.Integrations;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;

namespace MareAuto.Tests.Ia;

/// <summary>
/// Banco e serviços dos três usos de IA da OS (IA-01, IA-02 e IA-03) para teste: SQLite em memória
/// com o <c>AppDbContext</c> REAL — mesmas <c>Configuration</c>s e o mesmo mapeamento do
/// <c>DiagnosisJson</c> (jsonb) e do <c>DtcCodes</c> (<c>text[]</c>), que são justamente os campos
/// que o prompt lê.
///
/// O dublê de IA é de PORTA (<see cref="KyLlmFake"/>): guarda o prompt que recebeu, o que permite
/// aos testes de LGPD olharem o que SAIU da oficina, e devolve a resposta que o teste quiser. Nenhum
/// teste deste diretório toca a rede: quando é preciso exercitar o cliente de verdade, usa-se a
/// chave <c>kyllm_test_…</c>, que responde fixo sem sair da máquina.
/// </summary>
public sealed class IaBanco : IDisposable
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

    /// <summary>Dados pessoais do cliente de teste: é o que os testes de LGPD procuram no prompt.</summary>
    public const string Telefone = "5585988887777";
    public const string Documento = "39053344705";
    public const string Email = "sidney@exemplo.com.br";
    public const string Rua = "Rua das Palmeiras";
    public const string NomeCompleto = "Sidney Mota de Albuquerque";
    public const string Placa = "ABC1D23";

    public static readonly DateOnly Hoje = new(2026, 12, 7);

    private readonly SqliteConnection _conn;
    private readonly TenantFake _tenant = new();

    public Guid TenantId { get; } = Guid.CreateVersion7();
    public Guid OutroTenantId { get; } = Guid.CreateVersion7();
    public Guid ClienteId { get; private set; }
    public Guid VeiculoId { get; private set; }
    public Guid OsId { get; private set; }
    public Guid MecanicoId { get; private set; }

    /// <summary>Serviços do catálogo semeados, por nome.</summary>
    public Dictionary<string, Guid> ServicosDoCatalogo { get; } = new(StringComparer.Ordinal);

    /// <summary>Peças semeadas, por nome.</summary>
    public Dictionary<string, Guid> PecasDoCatalogo { get; } = new(StringComparer.Ordinal);

    public IaBanco(string queixa = "Barulho ao frear e o pedal está baixo. Range quando freio forte.",
        string? diagnostico = null, Action<Vehicle>? ajustarVeiculo = null, Action<Customer>? ajustarCliente = null)
    {
        _conn = new SqliteConnection("DataSource=:memory:");
        _conn.Open();

        using var db = NovoSemTenant();
        db.Database.EnsureCreated();

        db.Tenants.Add(new Tenant { Id = TenantId, Name = "Oficina Maré", TradeName = "Maré Auto", Slug = "mare", IsActive = true });
        db.Tenants.Add(new Tenant { Id = OutroTenantId, Name = "Outra Oficina", Slug = "outra", IsActive = true });
        db.TenantSettings.Add(new TenantSettings { TenantId = TenantId });

        // Cliente com TODO dado pessoal preenchido: é o que dá valor ao teste de regressão de LGPD.
        var cliente = new Customer
        {
            TenantId = TenantId,
            Name = NomeCompleto,
            Phone = Telefone,
            Phone2 = "558533334444",
            Document = Documento,
            Email = Email,
            Street = Rua,
            Number = "150",
            District = "Centro",
            City = "Fortaleza",
            State = "CE",
            ZipCode = "60000000",
            PhoneIsWhatsApp = true,
            IsActive = true,
        };
        ajustarCliente?.Invoke(cliente);
        cliente.AtualizarSearchText();
        db.Customers.Add(cliente);
        ClienteId = cliente.Id;

        var veiculo = new Vehicle
        {
            TenantId = TenantId,
            CustomerId = cliente.Id,
            Plate = Placa,
            PlateFormat = PlateFormat.Mercosul,
            Brand = "Honda",
            Model = "Civic Sed. LXL 1.8 Flex",
            ModelFamily = "Civic",
            ModelYear = 2008,
            FuelType = FuelType.Flex,
            Transmission = Transmission.Manual,
            CurrentMileage = 146_900,
            Vin = "93HFA16509Z100001",
            Renavam = "12345678901",
            Status = VehicleStatus.Active,
        };
        ajustarVeiculo?.Invoke(veiculo);
        veiculo.AtualizarSearchText();
        db.Vehicles.Add(veiculo);
        VeiculoId = veiculo.Id;

        var mecanico = new AppUser
        {
            TenantId = TenantId, Name = "Beto Mecânico", Email = "beto@mare.local",
            Role = UserRole.Mechanic, IsActive = true, PasswordHash = "hash",
        };
        db.AppUsers.Add(mecanico);
        MecanicoId = mecanico.Id;

        var os = new ServiceOrder
        {
            TenantId = TenantId,
            Number = 1180,
            CustomerId = cliente.Id,
            VehicleId = veiculo.Id,
            Status = ServiceOrderStatus.Diagnosing,
            Origin = ServiceOrderOrigin.WalkIn,
            CustomerComplaint = queixa,
            Diagnosis = diagnostico,
            DtcCodes = ["P0301"],
            MileageIn = 147_000,
            LeadMechanicId = mecanico.Id,
            PromisedAt = Hoje.AddDays(2).ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc),
            Total = 1_250.00m,
        };
        os.AtualizarSearchText();
        db.ServiceOrders.Add(os);
        OsId = os.Id;

        // Catálogo: o que a IA-02 pode escolher. Pastilha e disco casam com a queixa de freio.
        foreach (var (nome, categoria, preco, minutos, usos) in new (string, string, decimal, int, int)[]
                 {
                     ("Troca de pastilhas de freio dianteiras", "Freios", 180m, 60, 40),
                     ("Troca de disco de freio", "Freios", 240m, 90, 12),
                     ("Troca de óleo e filtro", "Manutenção", 189.90m, 40, 90),
                     ("Alinhamento e balanceamento", "Suspensão", 150m, 60, 30),
                 })
        {
            var servico = new ServiceCatalogItem
            {
                TenantId = TenantId,
                Code = $"SRV-{ServicosDoCatalogo.Count + 1:00}",
                Name = nome,
                Category = categoria,
                Price = preco,
                StandardMinutes = minutos,
                UsageCount = usos,
                IsActive = true,
            };
            CatalogText.Atualizar(servico);
            db.ServiceCatalogItems.Add(servico);
            ServicosDoCatalogo[nome] = servico.Id;
        }

        foreach (var (nome, aplicacao, preco) in new (string, string, decimal)[]
                 {
                     ("Pastilha de freio dianteira", "Civic 2006-2011", 120m),
                     ("Filtro de óleo", "Civic 1.8", 35m),
                 })
        {
            var peca = new Part
            {
                TenantId = TenantId,
                Sku = $"PC-{PecasDoCatalogo.Count + 1:00}",
                Name = nome,
                Application = aplicacao,
                SalePrice = preco,
                IsActive = true,
            };
            CatalogText.Atualizar(peca);
            db.Parts.Add(peca);
            PecasDoCatalogo[nome] = peca.Id;
        }

        // Tipo de manutenção + um registro: o histórico que vai ao prompt.
        var tipo = new MaintenanceType
        {
            TenantId = TenantId,
            Code = MaintenanceTypeCodes.OilChange,
            Name = "Troca de óleo e filtro",
            DefaultIntervalKm = 10_000,
            DefaultIntervalMonths = 12,
            Criticality = MaintenanceCriticality.Engine,
            IsActive = true,
        };
        db.MaintenanceTypes.Add(tipo);
        db.MaintenanceRecords.Add(new MaintenanceRecord
        {
            TenantId = TenantId,
            VehicleId = veiculo.Id,
            MaintenanceTypeId = tipo.Id,
            PerformedAt = Hoje.AddMonths(-13),
            Mileage = 137_800,
            Source = RecordSource.ServiceOrder,
        });

        db.SaveChanges();
    }

    // ───────────────────────── Contextos ─────────────────────────

    public AppDbContext NovoSemTenant()
    {
        _tenant.TenantId = null;
        _tenant.UserId = null;
        return Criar();
    }

    public AppDbContext Novo(Guid? tenantId = null)
    {
        _tenant.TenantId = tenantId ?? TenantId;
        _tenant.UserId = MecanicoId;
        _tenant.Role = UserRole.Mechanic.ToString();
        _tenant.UserName = "Beto Mecânico";
        return Criar();
    }

    private AppDbContext Criar()
    {
        var opcoes = new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_conn).Options;
        return new AppDbContext(opcoes, _tenant);
    }

    /// <summary>Serviços dos três usos ligados a um contexto, como no escopo de uma requisição.</summary>
    public Servicos Montar(AppDbContext db, KyLlmFake? ia = null, IaEstado? estado = null)
    {
        var clienteIa = ia ?? new KyLlmFake { Configurado = true };
        var leitor = new IntegracoesFake(estado);
        var disponibilidade = new IaDisponibilidade(leitor, clienteIa);
        var fatos = new IaFactsBuilder();
        var contexto = new IaContextoLoader(db);

        return new Servicos(
            db,
            contexto,
            fatos,
            disponibilidade,
            new IaDiagnosticoService(clienteIa, disponibilidade, fatos, NullLogger<IaDiagnosticoService>.Instance),
            new IaOrcamentoService(clienteIa, disponibilidade, contexto, fatos, NullLogger<IaOrcamentoService>.Instance),
            new IaMensagemService(clienteIa, disponibilidade, fatos, NullLogger<IaMensagemService>.Instance),
            clienteIa);
    }

    public sealed record Servicos(
        AppDbContext Db,
        IaContextoLoader Contexto,
        IaFactsBuilder Fatos,
        IaDisponibilidade Disponibilidade,
        IaDiagnosticoService Diagnostico,
        IaOrcamentoService Orcamento,
        IaMensagemService Mensagem,
        KyLlmFake Ia);

    /// <summary>Contexto da OS de teste, já carregado.</summary>
    public async Task<IaContextoDaOs> ContextoAsync(Servicos s)
    {
        var ctx = await s.Contexto.DaOsAsync(TenantId, OsId, CancellationToken.None);
        Assert.NotNull(ctx);
        return ctx!;
    }

    /// <summary>Catálogo recortado pela queixa da OS de teste.</summary>
    public Task<IaCatalogo> CatalogoAsync(Servicos s, string texto) =>
        s.Contexto.CatalogoAsync(TenantId, texto, CancellationToken.None);

    public void Dispose() => _conn.Dispose();

    // ───────────────────────── Dublês ─────────────────────────

    /// <summary>
    /// Cliente de IA que não sai da máquina: guarda o prompt de sistema e o de usuário de cada
    /// chamada (é o que os testes de LGPD inspecionam) e devolve o que o teste pedir.
    /// </summary>
    public sealed class KyLlmFake : IKyLlmClient
    {
        public bool Configurado { get; set; } = true;
        public string? Resposta { get; set; }
        public string? ErroCodigo { get; set; }
        public int Chamadas { get; private set; }
        public List<string> Prompts { get; } = [];
        public List<string> Sistemas { get; } = [];
        public List<AiUseCase> Usos { get; } = [];
        public List<KyLlmOptions> Opcoes { get; } = [];

        public bool IsConfigured(Guid tenantId) => Configurado;

        public Task<KyLlmResult> CompleteJsonAsync(Guid tenantId, AiUseCase useCase, string system, string user,
            KyLlmOptions opts, CancellationToken ct)
        {
            Chamadas++;
            Prompts.Add(user);
            Sistemas.Add(system);
            Usos.Add(useCase);
            Opcoes.Add(opts);

            if (ErroCodigo is { } erro) return Task.FromResult(KyLlmResult.Indisponivel(erro));
            if (Resposta is null) return Task.FromResult(KyLlmResult.Indisponivel("sem_resposta"));

            var json = KyLlmClient.TentarJson(Resposta);
            return Task.FromResult(json is null
                ? KyLlmResult.Indisponivel("json_invalido")
                : new KyLlmResult(true, json, null, 120, 80, 350, false));
        }
    }

    /// <summary>Leitor de integração que devolve a configuração do KyLLM com os toggles do teste.</summary>
    public sealed class IntegracoesFake : IIntegrationSettingsReader
    {
        private readonly IaEstado? _estado;

        public IntegracoesFake(IaEstado? estado = null) => _estado = estado;

        public Task<IntegrationSnapshot<TConfig, TSecrets>?> GetAsync<TConfig, TSecrets>(Guid tenantId, string provider,
            CancellationToken ct)
            where TConfig : class, new()
            where TSecrets : class, new()
        {
            var config = new TConfig();
            if (config is KyLlmConfig kyllm && _estado is { } e)
                kyllm.Usos = new KyLlmUsos
                {
                    Diagnostico = e.Diagnostico,
                    Orcamento = e.Orcamento,
                    Mensagens = e.Mensagens,
                };

            return Task.FromResult<IntegrationSnapshot<TConfig, TSecrets>?>(
                new IntegrationSnapshot<TConfig, TSecrets>(true, config, new TSecrets(),
                    IntegrationStatus.Ok, null, null));
        }

        public bool IsConfigured(Guid tenantId, string provider) => true;

        public void Invalidate(Guid tenantId, string provider) { }
    }

    /// <summary>Fábrica de <c>HttpClient</c> que estoura se alguém tentar sair para a rede num teste.</summary>
    public sealed class HttpProibido : IHttpClientFactory
    {
        private sealed class Barreira : HttpMessageHandler
        {
            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) =>
                throw new InvalidOperationException(
                    $"Teste tentou chamar a rede ({request.RequestUri}). Use a chave de teste kyllm_test_…");
        }

        public HttpClient CreateClient(string name) => new(new Barreira());
    }

    /// <summary>Cache de verdade (o leitor de integração usa <c>IMemoryCache</c>).</summary>
    public static IMemoryCache NovoCache() => new MemoryCache(new MemoryCacheOptions());

    /// <summary>JSON de uma resposta OpenAI com o conteúdo informado, como o provedor devolve.</summary>
    public static string EnvelopeDeResposta(string conteudo) =>
        JsonSerializer.Serialize(new
        {
            choices = new object[] { new { index = 0, message = new { role = "assistant", content = conteudo }, finish_reason = "stop" } },
            usage = new { prompt_tokens = 900, completion_tokens = 700 },
        });
}
