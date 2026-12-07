using MareAuto.Domain.Abstractions;
using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;
using MareAuto.Domain.Events;
using MareAuto.Infrastructure.Data;
using MareAuto.Infrastructure.Services.Common;
using MareAuto.Infrastructure.Services.Reports;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace MareAuto.Tests.Relatorios;

/// <summary>
/// Banco e serviços do módulo <c>relatorios</c> para teste: SQLite em memória com o
/// <c>AppDbContext</c> REAL — mesmas <c>Configuration</c>s e, principalmente, o mesmo índice único
/// <c>(tenant_id, report_key, run_date)</c>, que é a garantia de "um resumo por dia" e precisa ser
/// testada de verdade, não simulada.
///
/// Dois tenants nascem sempre: o de teste e um VIZINHO com movimento próprio. Relatório é soma, e
/// soma é exatamente onde um vazamento de tenant aparece como "faturamento do mês a mais" — o
/// cenário tem de existir em todo teste, não num teste especial.
/// </summary>
public sealed class RelatoriosBanco : IDisposable
{
    /// <summary>Instante de referência: 07/12/2026 (segunda), 13:00 UTC.</summary>
    public static readonly DateTime AgoraUtc = new(2026, 12, 7, 13, 0, 0, DateTimeKind.Utc);

    /// <summary>Fuso dos testes: UTC, para "hoje" ser óbvio na aritmética.</summary>
    public const string Fuso = "UTC";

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

    /// <summary>Dublê do despachante: guarda os eventos publicados sem precisar do módulo mensagens.</summary>
    public sealed class DespachanteFake : INotificationDispatcher
    {
        public List<IDomainEvent> Eventos { get; } = [];

        public Task DispatchAsync(IDomainEvent evento, CancellationToken ct)
        {
            Eventos.Add(evento);
            return Task.CompletedTask;
        }

        public int Quantos(string chave) => Eventos.Count(e => e.EventKey == chave);

        public IDomainEvent? Primeiro(string chave) => Eventos.FirstOrDefault(e => e.EventKey == chave);
    }

    public sealed class RelogioFixo : TimeProvider
    {
        public DateTime Agora { get; set; }
        public RelogioFixo(DateTime agora) => Agora = agora;
        public override DateTimeOffset GetUtcNow() => new(DateTime.SpecifyKind(Agora, DateTimeKind.Utc), TimeSpan.Zero);
    }

    private readonly SqliteConnection _conn;
    private readonly TenantFake _tenant = new();

    public Guid TenantId { get; } = Guid.CreateVersion7();
    public Guid VizinhoId { get; } = Guid.CreateVersion7();
    public Guid ClienteId { get; private set; }
    public Guid VeiculoId { get; private set; }
    public Guid MecanicoId { get; private set; }
    public Guid AuxiliarId { get; private set; }
    public Guid RecepcaoId { get; private set; }
    public Guid ComercialId { get; private set; }
    public int ProximoNumero { get; private set; } = 1000;

    public RelatoriosBanco(Action<TenantSettings>? ajustarSettings = null)
    {
        _conn = new SqliteConnection("DataSource=:memory:");
        _conn.Open();

        using var db = NovoSemTenant();
        db.Database.EnsureCreated();

        db.Tenants.Add(new Tenant
        {
            Id = TenantId, Name = "Oficina Maré", Slug = "mare", Timezone = Fuso, IsActive = true,
            Document = "12345678000190", Phone = "5585988887777", City = "Fortaleza",
        });
        db.Tenants.Add(new Tenant { Id = VizinhoId, Name = "Outra Oficina", Slug = "outra", Timezone = Fuso, IsActive = true });

        var settings = new TenantSettings { TenantId = TenantId };
        ajustarSettings?.Invoke(settings);
        db.TenantSettings.Add(settings);
        db.TenantSettings.Add(new TenantSettings { TenantId = VizinhoId });

        var cliente = new Customer
        {
            TenantId = TenantId, Name = "Sidney Mota", Phone = "5585988887777",
            PhoneIsWhatsApp = true, IsActive = true, CreatedAt = AgoraUtc.AddYears(-2),
        };
        cliente.AtualizarSearchText();
        db.Customers.Add(cliente);
        ClienteId = cliente.Id;

        var veiculo = new Vehicle
        {
            TenantId = TenantId, CustomerId = cliente.Id, Plate = "ABC1D23",
            PlateFormat = PlateFormat.Mercosul, Brand = "Honda", Model = "Civic Sed. LXL 1.8 Flex",
            ModelFamily = "Civic", ModelYear = 2008, CurrentMileage = 146_900, Status = VehicleStatus.Active,
        };
        veiculo.AtualizarSearchText();
        db.Vehicles.Add(veiculo);
        VeiculoId = veiculo.Id;

        MecanicoId = Usuario(db, "João Mecânico", UserRole.Mechanic);
        AuxiliarId = Usuario(db, "Pedro Auxiliar", UserRole.MechanicAssistant);
        RecepcaoId = Usuario(db, "Ana Recepção", UserRole.Receptionist);
        ComercialId = Usuario(db, "Carla Comercial", UserRole.Sales);

        db.SaveChanges();
    }

    private Guid Usuario(AppDbContext db, string nome, UserRole papel)
    {
        var u = new AppUser
        {
            TenantId = TenantId, Name = nome, Email = $"{papel}@mare.local".ToLowerInvariant(),
            Role = papel, IsActive = true, PasswordHash = "hash",
        };
        db.AppUsers.Add(u);
        return u.Id;
    }

    /// <summary>Contexto sem recorte (seed/worker antes de escolher o tenant).</summary>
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
        _tenant.UserId = usuarioId;
        _tenant.Role = (papel ?? UserRole.Owner).ToString();
        _tenant.UserName = "Usuário Teste";
        return Criar();
    }

    private AppDbContext Criar()
    {
        var opcoes = new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_conn).Options;
        return new AppDbContext(opcoes, _tenant);
    }

    /// <summary>Serviços do módulo ligados a um contexto, como no escopo de uma requisição.</summary>
    public Servicos Montar(AppDbContext db, DateTime? agora = null)
    {
        var relogio = new RelogioFixo(agora ?? AgoraUtc);
        var despachante = new DespachanteFake();
        var uow = new UnitOfWork(db, despachante);
        var radar = new RadarParaRelatorios(db, NullLogger<RadarParaRelatorios>.Instance);
        var estoque = new EstoqueParaRelatorios(db, NullLogger<EstoqueParaRelatorios>.Instance);
        var relatorios = new ReportsService(db, radar, estoque);
        var painel = new DashboardService(db, radar, relatorios, NullLogger<DashboardService>.Instance, relogio);
        var resumos = new SummaryService(db, uow, relatorios, radar, NullLogger<SummaryService>.Instance, relogio);

        return new Servicos(db, uow, despachante, relatorios, painel, resumos, radar, estoque, relogio);
    }

    public sealed record Servicos(
        AppDbContext Db,
        IUnitOfWork Uow,
        DespachanteFake Despachante,
        IReportsService Relatorios,
        IDashboardService Painel,
        ISummaryService Resumos,
        RadarParaRelatorios Radar,
        EstoqueParaRelatorios Estoque,
        RelogioFixo Relogio);

    /// <summary>Período de um dia só, no fuso dos testes.</summary>
    public static PeriodoDeRelatorio Dia(DateOnly dia) =>
        new(dia, dia, AgrupamentoDeRelatorio.Dia, FusoHorario.Obter(Fuso));

    public static PeriodoDeRelatorio Periodo(DateOnly de, DateOnly ate,
        AgrupamentoDeRelatorio agrupamento = AgrupamentoDeRelatorio.Dia) =>
        new(de, ate, agrupamento, FusoHorario.Obter(Fuso));

    public static DateOnly Hoje => DateOnly.FromDateTime(AgoraUtc);

    // ───────────────────────── Fábricas de cenário ─────────────────────────

    /// <summary>OS no estado que o teste pedir. Sem <c>SaveChanges</c> — quem chama decide quando.</summary>
    public ServiceOrder Os(AppDbContext db,
        ServiceOrderStatus status = ServiceOrderStatus.InProgress,
        DateTime? entregueEm = null,
        DateTime? criadaEm = null,
        decimal total = 0m,
        Guid? mecanicoId = null,
        DateTime? prazo = null,
        bool clienteAguardando = false,
        DateTime? prontaEm = null,
        DateTime? ultimaMudanca = null,
        ServiceOrderOrigin origem = ServiceOrderOrigin.WalkIn,
        Guid? tenantId = null,
        Guid? agenteId = null,
        UserRole? fila = null)
    {
        var criada = criadaEm ?? AgoraUtc.AddDays(-1);
        var os = new ServiceOrder
        {
            TenantId = tenantId ?? TenantId,
            Number = ProximoNumero++,
            CustomerId = ClienteId,
            VehicleId = VeiculoId,
            Status = status,
            Origin = origem,
            CustomerComplaint = "Barulho na frente",
            CreatedAt = criada,
            CheckedInAt = criada,
            LastStatusChangeAt = ultimaMudanca ?? criada,
            PromisedAt = prazo,
            ReadyAt = prontaEm,
            DeliveredAt = entregueEm,
            CustomerWaiting = clienteAguardando,
            LeadMechanicId = mecanicoId,
            AssignedAgentId = agenteId,
            QueueRole = fila,
            LaborTotal = Math.Round(total * 0.6m, 2),
            PartsTotal = Math.Round(total * 0.4m, 2),
            Total = total,
        };
        db.ServiceOrders.Add(os);
        return os;
    }

    /// <summary>Histórico de status de uma OS, na ordem informada (horas a partir de <paramref name="inicio"/>).</summary>
    public void Historico(AppDbContext db, Guid osId, DateTime inicio, params (ServiceOrderStatus Status, double Horas)[] etapas)
    {
        var agora = inicio;
        foreach (var (status, horas) in etapas)
        {
            db.ServiceOrderStatusHistory.Add(new ServiceOrderStatusHistory
            {
                TenantId = TenantId,
                ServiceOrderId = osId,
                ToStatus = status,
                ActorName = "Teste",
                At = agora,
            });
            agora = agora.AddHours(horas);
        }
    }

    public Quote Orcamento(AppDbContext db, Guid osId, QuoteStatus status, DateTime? enviadoEm = null, decimal total = 500m)
    {
        var q = new Quote
        {
            TenantId = TenantId,
            ServiceOrderId = osId,
            Status = status,
            SentAt = enviadoEm,
            Total = total,
            CreatedAt = enviadoEm ?? AgoraUtc.AddDays(-1),
        };
        db.Quotes.Add(q);
        return q;
    }

    public QuoteItem Item(AppDbContext db, Guid orcamentoId, QuoteItemType tipo, ApprovalStatus situacao,
        string descricao = "Troca de óleo", decimal total = 189.90m, Guid? servicoId = null,
        Guid? responsavelId = null, ExecutionStatus execucao = ExecutionStatus.NotStarted,
        int? minutos = null, DateTime? concluidoEm = null)
    {
        var item = new QuoteItem
        {
            TenantId = TenantId,
            QuoteId = orcamentoId,
            Type = tipo,
            ApprovalStatus = situacao,
            Description = descricao,
            Quantity = 1m,
            UnitPrice = total,
            Total = total,
            ServiceCatalogItemId = tipo == QuoteItemType.Labor ? servicoId : null,
            PartId = tipo == QuoteItemType.Part ? servicoId : null,
            AssignedUserId = responsavelId,
            ExecutionStatus = execucao,
            EstimatedMinutes = minutos,
            CompletedAt = concluidoEm,
        };
        db.QuoteItems.Add(item);
        return item;
    }

    public Payment Pagamento(AppDbContext db, Guid osId, decimal valor, DateTime pagoEm,
        PaymentMethod forma = PaymentMethod.Pix, PaymentKind natureza = PaymentKind.Settlement,
        PaymentRecordStatus situacao = PaymentRecordStatus.Paid, Guid? tenantId = null)
    {
        var p = new Payment
        {
            TenantId = tenantId ?? TenantId,
            ServiceOrderId = osId,
            CustomerId = ClienteId,
            Kind = natureza,
            Method = forma,
            Amount = valor,
            NetAmount = valor,
            PaidAt = pagoEm,
            Status = situacao,
            ReceivedById = RecepcaoId,
        };
        db.Payments.Add(p);
        return p;
    }

    public Receivable Parcela(AppDbContext db, Guid osId, decimal valor, DateOnly vencimento,
        ReceivableStatus situacao = ReceivableStatus.Pending, decimal pago = 0m)
    {
        var r = new Receivable
        {
            TenantId = TenantId,
            ServiceOrderId = osId,
            CustomerId = ClienteId,
            DueDate = vencimento,
            Amount = valor,
            PaidAmount = pago,
            Status = situacao,
            AuthorizedById = RecepcaoId,
        };
        db.Receivables.Add(r);
        return r;
    }

    public PartRequest PedidoDePeca(AppDbContext db, Guid osId,
        PartRequestStatus situacao = PartRequestStatus.Requested,
        PartRequestUrgency urgencia = PartRequestUrgency.Normal)
    {
        var p = new PartRequest
        {
            TenantId = TenantId,
            ServiceOrderId = osId,
            Description = "Pastilha de freio dianteira",
            Quantity = 1m,
            Status = situacao,
            Urgency = urgencia,
            RequestedById = MecanicoId,
        };
        db.PartRequests.Add(p);
        return p;
    }

    public Appointment Agendamento(AppDbContext db, DateOnly data, TimeOnly hora, Guid? mecanicoId = null,
        AppointmentStatus situacao = AppointmentStatus.Scheduled)
    {
        var a = new Appointment
        {
            TenantId = TenantId,
            CustomerId = ClienteId,
            VehicleId = VeiculoId,
            MechanicId = mecanicoId,
            Date = data,
            StartTime = hora,
            EndTime = hora.AddHours(1),
            Status = situacao,
            Reason = "Revisão de 150 mil",
            EstimatedMinutes = 60,
            Source = AppointmentSource.Phone,
        };
        db.Appointments.Add(a);
        return a;
    }

    public SatisfactionSurvey Avaliacao(AppDbContext db, Guid osId, short nota, DateTime respondidaEm,
        Guid? mecanicoId = null, bool retornoFeito = false)
    {
        var s = new SatisfactionSurvey
        {
            TenantId = TenantId,
            ServiceOrderId = osId,
            CustomerId = ClienteId,
            MechanicId = mecanicoId,
            SentAt = respondidaEm.AddHours(-1),
            AnsweredAt = respondidaEm,
            Score = nota,
            FollowUpRequired = nota <= NpsCategorias.NotaDetrator,
            FollowUpDoneById = retornoFeito ? RecepcaoId : null,
        };
        db.SatisfactionSurveys.Add(s);
        return s;
    }

    public OutboxMessage MensagemFalhada(AppDbContext db)
    {
        var m = new OutboxMessage
        {
            TenantId = TenantId,
            Channel = OutboxChannel.WhatsAppText,
            Destination = "5585988887777",
            Body = "Mensagem que falhou",
            EventKey = "service_order.ready",
            DedupeKey = Guid.CreateVersion7().ToString(),
            Status = OutboxStatus.Failed,
            Attempts = 3,
            LastError = "número inválido",
        };
        db.OutboxMessages.Add(m);
        return m;
    }

    public IntegrationSetting Integracao(AppDbContext db, string provider, IntegrationStatus situacao,
        bool ligada = true, string? detalhe = null)
    {
        var i = new IntegrationSetting
        {
            TenantId = TenantId,
            Provider = provider,
            Enabled = ligada,
            Status = situacao,
            StatusDetail = detalhe,
            LastCheckedAt = AgoraUtc.AddMinutes(-10),
            OfflineSince = situacao == IntegrationStatus.Error ? AgoraUtc.AddHours(-2) : null,
        };
        db.IntegrationSettings.Add(i);
        return i;
    }

    public Part Peca(AppDbContext db, string sku, decimal saldo, decimal? minimo, decimal? custo = 50m)
    {
        var p = new Part
        {
            TenantId = TenantId,
            Sku = sku,
            Name = "Filtro de óleo " + sku,
            SalePrice = 80m,
            CostPrice = custo,
            AverageCost = custo,
            StockQuantity = saldo,
            MinStockQuantity = minimo,
            IsActive = true,
            SearchText = ("filtro de oleo " + sku).ToLowerInvariant(),
        };
        db.Parts.Add(p);
        return p;
    }

    public WorkLog Apontamento(AppDbContext db, Guid osId, Guid usuarioId, int minutos, DateTime inicio,
        WorkLogType tipo = WorkLogType.Work)
    {
        var w = new WorkLog
        {
            TenantId = TenantId,
            ServiceOrderId = osId,
            UserId = usuarioId,
            Type = tipo,
            StartedAt = inicio,
            EndedAt = inicio.AddMinutes(minutos),
            Minutes = minutos,
            Source = WorkLogSource.Timer,
        };
        db.WorkLogs.Add(w);
        return w;
    }

    public void Dispose()
    {
        _conn.Dispose();
        GC.SuppressFinalize(this);
    }
}
