using MareAuto.Domain.Abstractions;
using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;
using MareAuto.Infrastructure.Data;
using MareAuto.Infrastructure.Data.Seed;
using MareAuto.Infrastructure.Services.Settings;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace MareAuto.Tests.Configuracoes;

/// <summary>
/// Banco de teste do módulo <c>configuracoes</c>: SQLite em memória com o <c>AppDbContext</c> real
/// (mesmas Configurations da produção), filtro de tenant ligado e DUAS oficinas — a segunda existe
/// para os testes provarem que nada vaza entre tenants, que é o risco de uma tela que escreve em
/// <c>Tenant</c> e <c>TenantSettings</c> (as duas tabelas ficam fora/à margem do filtro global).
///
/// Baias e horário padrão vêm do hook do módulo <c>agenda</c> — o mesmo que roda no provisionamento,
/// e não uma lista inventada no teste.
/// </summary>
public sealed class ConfiguracoesBanco : IDisposable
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

    public Guid TenantId { get; } = Guid.CreateVersion7();
    public Guid OutroTenantId { get; } = Guid.CreateVersion7();
    public Guid UsuarioId { get; } = Guid.CreateVersion7();

    public ConfiguracoesBanco(bool semLinhaDeParametros = false)
    {
        _conn = new SqliteConnection("DataSource=:memory:");
        _conn.Open();

        using var db = NovoSemTenant();
        db.Database.EnsureCreated();

        db.Tenants.Add(new Tenant
        {
            Id = TenantId,
            Name = "Oficina Maré",
            Slug = "mare",
            Timezone = "America/Sao_Paulo",
            Phone = "5585999990000",
        });
        db.Tenants.Add(new Tenant { Id = OutroTenantId, Name = "Outra Oficina", Slug = "outra" });

        // `semLinhaDeParametros` cobre o tenant provisionado antes de tenant_settings existir: a tela
        // tem de abrir mesmo assim, com os padrões de DOMINIO §2.2.
        if (!semLinhaDeParametros)
        {
            db.TenantSettings.Add(new TenantSettings
            {
                TenantId = TenantId,
                DeliveryTermText = SeedData.TermoDeEntregaPadrao,
                CheckInTermText = SeedData.TermoDeCheckInPadrao,
                ComplaintChipsJson = System.Text.Json.JsonSerializer.Serialize(SeedData.ChipsDeQueixaPadrao),
            });
        }
        db.TenantSettings.Add(new TenantSettings { TenantId = OutroTenantId });
        db.SaveChanges();

        // Baias (4) + 7 dias de horário pelo hook do módulo agenda.
        SeedData.SeedAgendaAsync(db, TenantId, CancellationToken.None).GetAwaiter().GetResult();
    }

    public AppDbContext NovoSemTenant()
    {
        _tenant.TenantId = null;
        _tenant.UserId = null;
        return Criar();
    }

    /// <summary>Contexto recortado na oficina de teste (como numa requisição autenticada).</summary>
    public AppDbContext Novo(Guid? tenantId = null)
    {
        _tenant.TenantId = tenantId ?? TenantId;
        _tenant.UserId = UsuarioId;
        _tenant.UserName = "Dono Teste";
        _tenant.Role = nameof(UserRole.Owner);
        return Criar();
    }

    private AppDbContext Criar()
    {
        var opcoes = new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_conn).Options;
        return new AppDbContext(opcoes, _tenant);
    }

    // ───────────────────────── Fábricas ─────────────────────────

    public static TenantSettingsService Servico(AppDbContext db) => new(db);

    public static BaiasEHorariosService Agenda(AppDbContext db) => new(db);

    /// <summary>Peça com saldo reservado — o que trava o desligamento do módulo Estoque (API §3).</summary>
    public Guid CriarPecaReservada(AppDbContext db, string nome = "Pastilha de freio", decimal reservada = 2m)
    {
        var peca = new Part
        {
            TenantId = TenantId,
            Sku = Guid.NewGuid().ToString("N")[..8],
            Name = nome,
            SalePrice = 120m,
            StockQuantity = 5m,
            ReservedQuantity = reservada,
            SearchText = nome.ToLowerInvariant(),
        };
        db.Parts.Add(peca);
        db.SaveChanges();
        return peca.Id;
    }

    public Guid PrimeiraBaia(AppDbContext db) => db.Bays.OrderBy(b => b.SortOrder).Select(b => b.Id).First();

    /// <summary>Agendamento futuro na baia: é o que faz a remoção virar desativação.</summary>
    public Guid CriarAgendamento(AppDbContext db, Guid baiaId)
    {
        var a = new Appointment
        {
            TenantId = TenantId,
            BayId = baiaId,
            Date = DateOnly.FromDateTime(DateTime.UtcNow).AddDays(3),
            StartTime = new TimeOnly(9, 0),
            EndTime = new TimeOnly(10, 0),
            Status = AppointmentStatus.Scheduled,
            Reason = "Revisão",
            EstimatedMinutes = 60,
            Source = AppointmentSource.Phone,
            ContactName = "Sidney",
            ContactPhone = "5585999990000",
        };
        db.Appointments.Add(a);
        db.SaveChanges();
        return a.Id;
    }

    public void Dispose() => _conn.Dispose();
}
