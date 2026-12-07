using MareAuto.Domain.Entities;
using MareAuto.Infrastructure.Data;
using MareAuto.Infrastructure.Services.Niveis;
using MareAuto.Infrastructure.Services.Schedule;
using MareAuto.Tests.Agenda;
using Microsoft.EntityFrameworkCore;

namespace MareAuto.Tests.EfeitosDeNivel;

/// <summary>
/// Prioridade do nível na agenda (NIVEIS §1.4: "encaixe e lista de espera ordenam pelo nível antes da
/// ordem de chegada").
///
/// O que estes testes fixam: a agenda continua CRONOLÓGICA, o nível decide o empate de faixa, e com o
/// módulo desligado a ordem é a de chegada — exatamente a de hoje.
/// </summary>
public class AgendaComNivelTests
{
    private static readonly DateOnly Dia = new(2026, 12, 15);

    /// <summary>Um agendamento só com o que a ordenação olha (hora, cliente e chegada).</summary>
    private static Appointment Agendamento(Guid tenantId, Guid? clienteId, TimeOnly inicio, DateTime criadoEm) =>
        new()
        {
            TenantId = tenantId,
            CustomerId = clienteId,
            Date = Dia,
            StartTime = inicio,
            EndTime = AvailabilityService.Somar(inicio, 60),
            EstimatedMinutes = 60,
            CreatedAt = criadoEm,
        };

    [Fact]
    public void Sem_prioridade_a_ordem_e_hora_e_depois_chegada()
    {
        var tenantId = Guid.CreateVersion7();
        var cedo = Agendamento(tenantId, Guid.CreateVersion7(), new TimeOnly(9, 0), new DateTime(2026, 12, 10, 8, 0, 0, DateTimeKind.Utc));
        var tarde = Agendamento(tenantId, Guid.CreateVersion7(), new TimeOnly(9, 0), new DateTime(2026, 12, 11, 8, 0, 0, DateTimeKind.Utc));
        var outraHora = Agendamento(tenantId, Guid.CreateVersion7(), new TimeOnly(8, 0), new DateTime(2026, 12, 12, 8, 0, 0, DateTimeKind.Utc));

        var ordem = PrioridadeDaAgenda.Ordenar([tarde, cedo, outraHora], new Dictionary<Guid, int>());

        Assert.Equal([outraHora.Id, cedo.Id, tarde.Id], ordem.Select(a => a.Id));
    }

    [Fact]
    public void Prioridade_desempata_a_faixa_sem_mexer_na_cronologia()
    {
        var tenantId = Guid.CreateVersion7();
        var comum = Guid.CreateVersion7();
        var ouro = Guid.CreateVersion7();

        // O comum chegou PRIMEIRO; o Ouro, depois. Mesma faixa das 9h.
        var doComum = Agendamento(tenantId, comum, new TimeOnly(9, 0), new DateTime(2026, 12, 10, 8, 0, 0, DateTimeKind.Utc));
        var doOuro = Agendamento(tenantId, ouro, new TimeOnly(9, 0), new DateTime(2026, 12, 11, 8, 0, 0, DateTimeKind.Utc));
        // E um às 8h, de cliente sem nível: continua na frente dos dois.
        var oitoHoras = Agendamento(tenantId, Guid.CreateVersion7(), new TimeOnly(8, 0), new DateTime(2026, 12, 12, 8, 0, 0, DateTimeKind.Utc));

        var ordem = PrioridadeDaAgenda.Ordenar([doComum, doOuro, oitoHoras], new Dictionary<Guid, int> { [ouro] = 2 });

        Assert.Equal([oitoHoras.Id, doOuro.Id, doComum.Id], ordem.Select(a => a.Id));
    }

    [Fact]
    public void So_quem_disputa_faixa_entra_na_consulta_de_prioridade()
    {
        var tenantId = Guid.CreateVersion7();
        var sozinho = Guid.CreateVersion7();
        var a = Guid.CreateVersion7();
        var b = Guid.CreateVersion7();

        var disputa = new List<Appointment>
        {
            Agendamento(tenantId, sozinho, new TimeOnly(8, 0), DateTime.UtcNow),
            Agendamento(tenantId, a, new TimeOnly(9, 0), DateTime.UtcNow),
            Agendamento(tenantId, b, new TimeOnly(9, 0), DateTime.UtcNow),
        };

        var emDisputa = PrioridadeDaAgenda.ClientesEmDisputa(disputa);

        // O das 8h não disputa com ninguém: ler o benefício dele seria consulta a fundo perdido.
        Assert.Equal(2, emDisputa.Count);
        Assert.Contains(a, emDisputa);
        Assert.Contains(b, emDisputa);
        Assert.DoesNotContain(sozinho, emDisputa);
    }

    [Fact]
    public async Task Modulo_desligado_nao_devolve_prioridade_nenhuma()
    {
        using var banco = new AgendaBanco();
        using var db = banco.Novo();

        using (var semTenant = banco.NovoSemTenant())
            await NiveisDeTeste.ProvisionarAsync(semTenant, banco.TenantId);

        var clienteId = await ClienteAsync(banco, db);
        var agendamentos = new List<Appointment>
        {
            Agendamento(banco.TenantId, clienteId, new TimeOnly(9, 0), DateTime.UtcNow),
            Agendamento(banco.TenantId, Guid.CreateVersion7(), new TimeOnly(9, 0), DateTime.UtcNow),
        };

        var pesos = await new PrioridadeDaAgenda(new TierReader(db))
            .PorClienteAsync(banco.TenantId, agendamentos, default);

        Assert.Empty(pesos);
    }

    [Fact]
    public async Task Degrau_ouro_traz_a_prioridade_semeada()
    {
        using var banco = new AgendaBanco();
        using var db = banco.Novo();

        Guid clienteId;
        using (var semTenant = banco.NovoSemTenant())
        {
            await NiveisDeTeste.ProvisionarAsync(semTenant, banco.TenantId);
            await NiveisDeTeste.LigarAsync(semTenant, banco.TenantId);
            clienteId = await ClienteAsync(banco, semTenant);
            await NiveisDeTeste.ClassificarAsync(semTenant, banco.TenantId, clienteId,
                NiveisClienteSeedDefaults.NomeOuro);
        }

        var agendamentos = new List<Appointment>
        {
            Agendamento(banco.TenantId, clienteId, new TimeOnly(9, 0), DateTime.UtcNow),
            Agendamento(banco.TenantId, Guid.CreateVersion7(), new TimeOnly(9, 0), DateTime.UtcNow),
        };

        var pesos = await new PrioridadeDaAgenda(new TierReader(db))
            .PorClienteAsync(banco.TenantId, agendamentos, default);

        // Prioridade 2 é o padrão semeado do degrau Ouro (NIVEIS §1.3).
        Assert.Equal(2, pesos[clienteId]);
    }

    [Fact]
    public async Task Melhor_dos_dois_a_prioridade_mais_alta_vence()
    {
        using var banco = new AgendaBanco();
        using var db = banco.Novo();

        Guid clienteId;
        using (var semTenant = banco.NovoSemTenant())
        {
            await NiveisDeTeste.ProvisionarAsync(semTenant, banco.TenantId);
            await NiveisDeTeste.LigarAsync(semTenant, banco.TenantId, vip: true);
            await NiveisDeTeste.AjustarBeneficiosDoVipAsync(semTenant, banco.TenantId,
                new BeneficiosDeNivel { PrioridadeAgenda = 7 });
            clienteId = await ClienteAsync(banco, semTenant);
            // Degrau base (sem prioridade) + Cliente+ (7): vale 7, nunca a soma.
            await NiveisDeTeste.ClassificarAsync(semTenant, banco.TenantId, clienteId,
                NiveisClienteSeedDefaults.NomeBase, vip: true);
        }

        var agendamentos = new List<Appointment>
        {
            Agendamento(banco.TenantId, clienteId, new TimeOnly(9, 0), DateTime.UtcNow),
            Agendamento(banco.TenantId, Guid.CreateVersion7(), new TimeOnly(9, 0), DateTime.UtcNow),
        };

        var pesos = await new PrioridadeDaAgenda(new TierReader(db))
            .PorClienteAsync(banco.TenantId, agendamentos, default);

        Assert.Equal(7, pesos[clienteId]);
    }

    /// <summary>Um cliente mínimo na oficina de teste (a fixture da agenda não semeia clientes).</summary>
    private static async Task<Guid> ClienteAsync(AgendaBanco banco, AppDbContext db)
    {
        var existente = db.Customers.IgnoreQueryFilters().FirstOrDefault(c => c.TenantId == banco.TenantId);
        if (existente is not null) return existente.Id;

        var cliente = new Customer { TenantId = banco.TenantId, Name = "Cliente de Teste", Phone = "5585999990000" };
        cliente.AtualizarSearchText();
        db.Customers.Add(cliente);
        await db.SaveChangesAsync();
        return cliente.Id;
    }
}
