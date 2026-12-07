using MareAuto.Domain.Abstractions;
using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;
using MareAuto.Domain.Events;
using MareAuto.Infrastructure.Data;
using MareAuto.Infrastructure.Services.Common;
using MareAuto.Infrastructure.Services.NiveisEquipe;
using MareAuto.Infrastructure.Services.NiveisEquipe.Jobs;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace MareAuto.Tests.NiveisEquipe;

/// <summary>
/// Banco e serviços do lado EQUIPE do módulo <c>niveis</c>: SQLite em memória com o
/// <c>AppDbContext</c> REAL — mesmas <c>Configuration</c>s e, principalmente, o mesmo índice único
/// <c>(tenant_id, user_id)</c> de <c>team_member_profiles</c>, que é a garantia do 1:1 e precisa ser
/// testada de verdade, não simulada.
///
/// <para>
/// <b>A fixture nasce IGUAL ao provisionamento.</b> Tenant, <c>TenantSettings</c>, <b>filial padrão</b>,
/// as duas sequências de numeração e os usuários com <c>BranchId</c> — tudo o que
/// <c>SeedData.ProvisionarTenantAsync</c> cria. Esta regra foi paga com sangue: um defeito passou por
/// 1.976 testes porque a fixture não criava <c>Branch</c> e a seed real criava, ou seja, o banco de
/// teste era mais amigável que a produção. E a escada padrão vem pela MESMA rotina do seed real
/// (<see cref="NiveisEquipeSeedDefaults.GarantirPadroesAsync"/>), não por degraus inventados aqui.
/// </para>
///
/// <para>
/// <b>Todo <c>CreatedAt</c> é estampado à mão.</b> <c>BaseEntity.CreatedAt</c> usa o relógio REAL, e
/// as métricas têm janela de 90 dias contada a partir de um relógio FIXO
/// (<see cref="AgoraUtc"/>) — linha semeada com a data de hoje de verdade vira bomba de tempo
/// (já quebrou um teste nesta base). As fábricas abaixo nunca deixam <c>CreatedAt</c> ao acaso.
/// </para>
///
/// <para>
/// <b>Dois tenants nascem sempre</b>: o de teste e um VIZINHO com movimento próprio. Nível é
/// agregação, e agregação é exatamente onde um vazamento de tenant aparece como "ordens a mais" na
/// conta de alguém — o cenário tem de existir em todo teste, não num teste especial.
/// </para>
/// </summary>
public sealed class NiveisEquipeBanco : IDisposable
{
    /// <summary>Instante de referência: 07/12/2026 (segunda), 13:00 UTC.</summary>
    public static readonly DateTime AgoraUtc = new(2026, 12, 7, 13, 0, 0, DateTimeKind.Utc);

    /// <summary>Fuso dos testes: UTC, para "02:00 local" ser óbvio na aritmética do job.</summary>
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

    /// <summary>Dublê do despachante: o <c>UnitOfWork</c> exige um, e este lado não publica evento.</summary>
    public sealed class DespachanteFake : INotificationDispatcher
    {
        public List<IDomainEvent> Eventos { get; } = [];

        public Task DispatchAsync(IDomainEvent evento, CancellationToken ct)
        {
            Eventos.Add(evento);
            return Task.CompletedTask;
        }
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
    public Guid FilialId { get; } = Guid.CreateVersion7();
    public Guid ClienteId { get; private set; }
    public Guid VeiculoId { get; private set; }
    public Guid DonoId { get; private set; }
    public Guid MecanicoId { get; private set; }
    public Guid OutroMecanicoId { get; private set; }
    public Guid AuxiliarId { get; private set; }
    public Guid RecepcaoId { get; private set; }

    /// <summary>Modelo de checklist com dois itens — o suficiente para "completo" significar algo.</summary>
    public Guid ModeloDeChecklistId { get; private set; }
    public Guid ItemDeChecklist1Id { get; private set; }
    public Guid ItemDeChecklist2Id { get; private set; }

    public Guid ServicoDeCatalogoId { get; private set; }

    public int ProximoNumero { get; private set; } = 1000;

    public NiveisEquipeBanco(Action<TenantSettings>? ajustarSettings = null, bool comEscadaPadrao = true)
    {
        _conn = new SqliteConnection("DataSource=:memory:");
        _conn.Open();

        using var db = NovoSemTenant();
        db.Database.EnsureCreated();

        db.Tenants.Add(new Tenant
        {
            Id = TenantId, Name = "Oficina Maré", Slug = "mare", Timezone = Fuso, IsActive = true,
            Document = "12345678000190", Phone = "5585988887777", City = "Fortaleza", CreatedAt = AgoraUtc.AddYears(-3),
        });
        db.Tenants.Add(new Tenant
        {
            Id = VizinhoId, Name = "Outra Oficina", Slug = "outra", Timezone = Fuso, IsActive = true,
            CreatedAt = AgoraUtc.AddYears(-3),
        });

        // Níveis LIGADOS por padrão na fixture: o módulo nasce desligado em produção, e testar com
        // ele desligado em todo teste seria testar o 409 vinte vezes. Os testes do desligado passam
        // `ajustarSettings` e dizem isso no nome.
        var settings = new TenantSettings
        {
            TenantId = TenantId,
            TiersEnabled = true,
            TeamLevelsEnabled = true,
            CreatedAt = AgoraUtc.AddYears(-3),
        };
        ajustarSettings?.Invoke(settings);
        db.TenantSettings.Add(settings);
        db.TenantSettings.Add(new TenantSettings
        {
            TenantId = VizinhoId, TiersEnabled = true, TeamLevelsEnabled = true, CreatedAt = AgoraUtc.AddYears(-3),
        });

        // FILIAL PADRÃO (DOMINIO §2.1: toda oficina tem uma) — ver o resumo da classe.
        db.Branches.Add(new Branch
        {
            Id = FilialId, TenantId = TenantId, Name = "Matriz", IsDefault = true, IsActive = true,
            CreatedAt = AgoraUtc.AddYears(-3),
        });

        // As duas sequências que o provisionamento cria.
        db.NumberSequences.Add(new NumberSequence
        {
            TenantId = TenantId, Key = NumberSequenceKeys.ServiceOrder, NextValue = 1, CreatedAt = AgoraUtc.AddYears(-3),
        });
        db.NumberSequences.Add(new NumberSequence
        {
            TenantId = TenantId, Key = NumberSequenceKeys.PurchaseOrder, NextValue = 1, CreatedAt = AgoraUtc.AddYears(-3),
        });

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
            CreatedAt = AgoraUtc.AddYears(-2),
        };
        veiculo.AtualizarSearchText();
        db.Vehicles.Add(veiculo);
        VeiculoId = veiculo.Id;

        DonoId = Usuario(db, "Sidney (Dono)", UserRole.Owner, "dono");
        MecanicoId = Usuario(db, "João Mecânico", UserRole.Mechanic, "mecanico");
        OutroMecanicoId = Usuario(db, "Marcos Mecânico", UserRole.Mechanic, "mecanico2");
        AuxiliarId = Usuario(db, "Pedro Auxiliar", UserRole.MechanicAssistant, "auxiliar");
        RecepcaoId = Usuario(db, "Ana Recepção", UserRole.Receptionist, "recepcao");

        var servico = new ServiceCatalogItem
        {
            TenantId = TenantId, Code = "TRO-OLEO", Name = "Troca de óleo e filtro",
            Category = "Motor", StandardMinutes = 60, Price = 189.90m, IsActive = true,
            SearchText = "troca de oleo e filtro", CreatedAt = AgoraUtc.AddYears(-1),
        };
        db.ServiceCatalogItems.Add(servico);
        ServicoDeCatalogoId = servico.Id;

        var modelo = new ChecklistTemplate
        {
            TenantId = TenantId, Name = "Revisão geral", Kind = ChecklistKind.Inspection,
            IsDefault = true, IsActive = true, CreatedAt = AgoraUtc.AddYears(-1),
        };
        db.ChecklistTemplates.Add(modelo);
        ModeloDeChecklistId = modelo.Id;

        var item1 = new ChecklistItem
        {
            TenantId = TenantId, TemplateId = modelo.Id, Label = "Óleo do motor", SortOrder = 1,
            CreatedAt = AgoraUtc.AddYears(-1),
        };
        var item2 = new ChecklistItem
        {
            TenantId = TenantId, TemplateId = modelo.Id, Label = "Pastilhas de freio", SortOrder = 2,
            CreatedAt = AgoraUtc.AddYears(-1),
        };
        db.ChecklistItems.AddRange(item1, item2);
        ItemDeChecklist1Id = item1.Id;
        ItemDeChecklist2Id = item2.Id;

        db.SaveChanges();

        // A ESCADA PELA ROTINA REAL DO SEED, e não por degraus escritos no teste: se os padrões de
        // NiveisEquipeSeedDefaults mudarem, os testes mudam com eles — que é o ponto.
        if (comEscadaPadrao)
        {
            NiveisEquipeSeedDefaults.GarantirPadroesAsync(db, TenantId, CancellationToken.None).GetAwaiter().GetResult();
            NiveisEquipeSeedDefaults.GarantirPadroesAsync(db, VizinhoId, CancellationToken.None).GetAwaiter().GetResult();
            foreach (var nivel in db.ChangeTracker.Entries<TeamLevel>().Select(e => e.Entity))
                nivel.CreatedAt = AgoraUtc.AddYears(-1);
            db.SaveChanges();
        }
    }

    private Guid Usuario(AppDbContext db, string nome, UserRole papel, string prefixo)
    {
        var u = new AppUser
        {
            TenantId = TenantId,
            Name = nome,
            Email = $"{prefixo}@mare.local",
            Role = papel,
            BranchId = FilialId,
            IsActive = true,
            PasswordHash = "hash",
            CreatedAt = AgoraUtc.AddYears(-1),
        };
        db.AppUsers.Add(u);
        return u.Id;
    }

    // ───────────────────────── Contextos ─────────────────────────

    /// <summary>Contexto sem recorte (seed/worker antes de escolher o tenant).</summary>
    public AppDbContext NovoSemTenant()
    {
        _tenant.TenantId = null;
        _tenant.UserId = null;
        _tenant.Role = null;
        _tenant.UserName = null;
        return Criar();
    }

    /// <summary>Contexto recortado no tenant de teste, como numa requisição autenticada.</summary>
    public AppDbContext Novo(Guid? usuarioId = null, UserRole? papel = null, Guid? tenantId = null)
    {
        _tenant.TenantId = tenantId ?? TenantId;
        _tenant.UserId = usuarioId ?? DonoId;
        _tenant.Role = (papel ?? UserRole.Owner).ToString();
        _tenant.UserName = "Usuário Teste";
        return Criar();
    }

    private AppDbContext Criar()
    {
        var opcoes = new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_conn).Options;
        return new AppDbContext(opcoes, _tenant);
    }

    // ───────────────────────── Serviços ─────────────────────────

    /// <summary>Serviços do módulo ligados a um contexto, como no escopo de uma requisição.</summary>
    public Servicos Montar(AppDbContext db, DateTime? agora = null)
    {
        var relogio = new RelogioFixo(agora ?? AgoraUtc);
        var despachante = new DespachanteFake();
        var uow = new UnitOfWork(db, despachante);
        var auditoria = new ActivityLogger(db, _tenant);
        var metricas = new MetricasDaEquipe(db);
        var servico = new NiveisEquipeService(db, metricas, uow, auditoria, relogio);
        var leitor = new TeamLevelReader(db);
        var job = new NiveisEquipeJob(db, servico, NullLogger<NiveisEquipeJob>.Instance, relogio);

        return new Servicos(db, uow, despachante, metricas, servico, leitor, job, relogio);
    }

    public sealed record Servicos(
        AppDbContext Db,
        IUnitOfWork Uow,
        DespachanteFake Despachante,
        MetricasDaEquipe Metricas,
        INiveisEquipeService Niveis,
        ITeamLevelReader Leitor,
        NiveisEquipeJob Job,
        RelogioFixo Relogio);

    // ───────────────────────── Fábricas de cenário ─────────────────────────

    /// <summary>
    /// Uma ordem ENTREGUE do mecânico. Sem <c>SaveChanges</c> — quem chama decide quando.
    /// <paramref name="criadaEm"/> e <paramref name="entregueEm"/> são sempre explícitos: a janela de
    /// 90 dias depende deles (ver o resumo da classe).
    /// </summary>
    public ServiceOrder OsEntregue(
        AppDbContext db,
        Guid? mecanicoId = null,
        DateTime? entregueEm = null,
        DateTime? prazo = null,
        DateTime? criadaEm = null,
        Guid? garantiaDe = null,
        Guid? tenantId = null)
    {
        var entregue = entregueEm ?? AgoraUtc.AddDays(-10);
        var os = new ServiceOrder
        {
            TenantId = tenantId ?? TenantId,
            Number = ProximoNumero++,
            CustomerId = ClienteId,
            VehicleId = VeiculoId,
            BranchId = FilialId,
            Status = ServiceOrderStatus.Delivered,
            Origin = garantiaDe is null ? ServiceOrderOrigin.WalkIn : ServiceOrderOrigin.Warranty,
            CustomerComplaint = "Barulho na frente",
            LeadMechanicId = mecanicoId ?? MecanicoId,
            WarrantyOfServiceOrderId = garantiaDe,
            CreatedAt = criadaEm ?? entregue.AddDays(-2),
            CheckedInAt = criadaEm ?? entregue.AddDays(-2),
            LastStatusChangeAt = entregue,
            PromisedAt = prazo,
            ReadyAt = entregue.AddHours(-1),
            DeliveredAt = entregue,
            Total = 500m,
        };
        db.ServiceOrders.Add(os);
        return os;
    }

    /// <summary>Checklist RESPONDIDO por inteiro (os dois itens) na ordem.</summary>
    public void ChecklistCompleto(AppDbContext db, Guid osId, DateTime? em = null)
    {
        foreach (var itemId in new[] { ItemDeChecklist1Id, ItemDeChecklist2Id })
            db.ChecklistResults.Add(new ChecklistResult
            {
                TenantId = TenantId,
                ServiceOrderId = osId,
                ChecklistTemplateId = ModeloDeChecklistId,
                ChecklistItemId = itemId,
                State = ChecklistState.Ok,
                CheckedById = MecanicoId,
                CheckedAt = em ?? AgoraUtc.AddDays(-10),
                CreatedAt = em ?? AgoraUtc.AddDays(-10),
            });
    }

    /// <summary>Checklist começado e não terminado: só um dos dois itens respondido.</summary>
    public void ChecklistPelaMetade(AppDbContext db, Guid osId, DateTime? em = null)
    {
        db.ChecklistResults.Add(new ChecklistResult
        {
            TenantId = TenantId,
            ServiceOrderId = osId,
            ChecklistTemplateId = ModeloDeChecklistId,
            ChecklistItemId = ItemDeChecklist1Id,
            State = ChecklistState.Ok,
            CheckedById = MecanicoId,
            CheckedAt = em ?? AgoraUtc.AddDays(-10),
            CreatedAt = em ?? AgoraUtc.AddDays(-10),
        });
        db.ChecklistResults.Add(new ChecklistResult
        {
            TenantId = TenantId,
            ServiceOrderId = osId,
            ChecklistTemplateId = ModeloDeChecklistId,
            ChecklistItemId = ItemDeChecklist2Id,
            State = ChecklistState.NotChecked,
            CheckedById = MecanicoId,
            CheckedAt = em ?? AgoraUtc.AddDays(-10),
            CreatedAt = em ?? AgoraUtc.AddDays(-10),
        });
    }

    /// <summary>
    /// Item de serviço CONCLUÍDO, com o tempo de catálogo (<c>EstimatedMinutes</c>) e o apontamento
    /// de quem executou — o par que a aderência ao tempo padrão compara.
    /// </summary>
    public QuoteItem ServicoFeito(
        AppDbContext db, Guid osId, int minutosDeCatalogo, int minutosApontados,
        Guid? responsavelId = null, DateTime? concluidoEm = null)
    {
        var quando = concluidoEm ?? AgoraUtc.AddDays(-10);
        var responsavel = responsavelId ?? MecanicoId;

        var orcamento = new Quote
        {
            TenantId = TenantId, ServiceOrderId = osId, Status = QuoteStatus.Approved,
            Total = 189.90m, ApprovedTotal = 189.90m, CreatedAt = quando.AddDays(-1),
        };
        db.Quotes.Add(orcamento);

        var item = new QuoteItem
        {
            TenantId = TenantId,
            QuoteId = orcamento.Id,
            Type = QuoteItemType.Labor,
            ApprovalStatus = ApprovalStatus.Approved,
            Description = "Troca de óleo e filtro",
            ServiceCatalogItemId = ServicoDeCatalogoId,
            Quantity = 1m,
            UnitPrice = 189.90m,
            Total = 189.90m,
            EstimatedMinutes = minutosDeCatalogo,
            AssignedUserId = responsavel,
            ExecutionStatus = ExecutionStatus.Done,
            CompletedAt = quando,
            CreatedAt = quando.AddDays(-1),
        };
        db.QuoteItems.Add(item);

        if (minutosApontados > 0)
            db.WorkLogs.Add(new WorkLog
            {
                TenantId = TenantId,
                ServiceOrderId = osId,
                QuoteItemId = item.Id,
                UserId = responsavel,
                Type = WorkLogType.Work,
                Source = WorkLogSource.Timer,
                StartedAt = quando.AddMinutes(-minutosApontados),
                EndedAt = quando,
                Minutes = minutosApontados,
                CreatedAt = quando,
            });

        return item;
    }

    public SatisfactionSurvey Avaliacao(AppDbContext db, Guid osId, short nota, Guid? mecanicoId = null, DateTime? respondidaEm = null)
    {
        var quando = respondidaEm ?? AgoraUtc.AddDays(-9);
        var s = new SatisfactionSurvey
        {
            TenantId = TenantId,
            ServiceOrderId = osId,
            CustomerId = ClienteId,
            MechanicId = mecanicoId ?? MecanicoId,
            SentAt = quando.AddHours(-1),
            AnsweredAt = quando,
            Score = nota,
            FollowUpRequired = nota <= NpsCategorias.NotaDetrator,
            CreatedAt = quando.AddHours(-1),
        };
        db.SatisfactionSurveys.Add(s);
        return s;
    }

    /// <summary>
    /// Histórico de status da ordem, na ordem informada. É daqui que sai o tempo em "aguardando
    /// peças" que o prazo cumprido desconta (NIVEIS §3.2).
    /// </summary>
    public void Historico(AppDbContext db, Guid osId, params (ServiceOrderStatus Status, DateTime Em)[] etapas)
    {
        foreach (var (status, em) in etapas)
            db.ServiceOrderStatusHistory.Add(new ServiceOrderStatusHistory
            {
                TenantId = TenantId,
                ServiceOrderId = osId,
                ToStatus = status,
                ActorName = "Teste",
                At = em,
                CreatedAt = em,
            });
    }

    /// <summary>Degrau da escada por nome (os padrões de <c>NiveisEquipeSeedDefaults</c>).</summary>
    public TeamLevel Nivel(AppDbContext db, string nome) =>
        db.TeamLevels.IgnoreQueryFilters().Single(n => n.TenantId == TenantId && n.Name == nome);

    /// <summary>Põe a pessoa num degrau direto no banco, para o teste começar de onde precisa.</summary>
    public void FixarNivel(AppDbContext db, Guid userId, string nomeDoNivel, DateTime? desde = null)
    {
        var nivel = Nivel(db, nomeDoNivel);
        var perfil = db.TeamMemberProfiles.IgnoreQueryFilters()
            .FirstOrDefault(p => p.TenantId == TenantId && p.UserId == userId);

        if (perfil is null)
        {
            perfil = new TeamMemberProfile { TenantId = TenantId, UserId = userId, CreatedAt = AgoraUtc.AddDays(-120) };
            db.TeamMemberProfiles.Add(perfil);
        }

        perfil.TeamLevelId = nivel.Id;
        perfil.LevelSince = desde ?? AgoraUtc.AddDays(-120);
        db.SaveChanges();
    }

    public TeamMemberProfile? Perfil(AppDbContext db, Guid userId) =>
        db.TeamMemberProfiles.IgnoreQueryFilters().AsNoTracking()
            .FirstOrDefault(p => p.TenantId == TenantId && p.UserId == userId);

    public List<TeamLevelHistory> HistoricoDeNivel(AppDbContext db, Guid userId) =>
        db.TeamLevelHistory.IgnoreQueryFilters().AsNoTracking()
            .Where(h => h.TenantId == TenantId && h.UserId == userId)
            .OrderBy(h => h.ChangedAt)
            .ToList();

    public List<ActivityLog> Auditoria(AppDbContext db, string? acao = null)
    {
        var consulta = db.ActivityLogs.IgnoreQueryFilters().AsNoTracking().Where(a => a.TenantId == TenantId);
        if (acao is not null) consulta = consulta.Where(a => a.Action == acao);
        return consulta.ToList();
    }

    public void Dispose()
    {
        _conn.Dispose();
        GC.SuppressFinalize(this);
    }
}
