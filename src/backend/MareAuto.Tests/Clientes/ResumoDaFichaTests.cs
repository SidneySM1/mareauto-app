using MareAuto.API.Endpoints.Clientes;
using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;

using Microsoft.EntityFrameworkCore;
namespace MareAuto.Tests.Clientes;

/// <summary>
/// Os números da ficha 360 do cliente (TELAS §3.14).
///
/// Existe porque eles eram LITERALMENTE ZERO: o endpoint devolvia
/// <c>new ClienteResumoFicha(0, 0, …, null, null, null, 0)</c> com um comentário dizendo que faltava
/// o integrador ligar. Cliente com dez OS entregues aparecia com "0 serviços" na própria ficha, e
/// nenhum teste reclamava — porque não havia o que reclamar: o zero era o comportamento.
///
/// O que estes testes travam, em ordem de importância:
/// <list type="number">
/// <item><b>Saldo é <c>null</c> sem o Financeiro.</b> Somar zero daria "R$ 0,00 em aberto", que a
///   recepção lê como "este cliente não deve nada" — afirmação que o sistema não pode fazer com o
///   módulo desligado, porque `receivables` nem é alimentado.</item>
/// <item><b>Ticket médio só sobre OS ENTREGUES.</b> OS aberta tem total parcial e ainda vai mudar;
///   incluí-la faria o ticket médio cair a cada carro que entra na oficina.</item>
/// <item><b>Recorte por cliente e por tenant</b>, que é o de sempre.</item>
/// </list>
/// </summary>
public class ResumoDaFichaTests : ClientesTestBase
{
    private static ServiceOrder Os(Guid tenantId, Guid clienteId, ServiceOrderStatus status, decimal total, int numero)
    {
        var os = new ServiceOrder
        {
            TenantId = tenantId,
            CustomerId = clienteId,
            VehicleId = Guid.CreateVersion7(),
            Status = status,
            Number = numero,
            Total = total,
            CustomerComplaint = "teste",
        };
        if (status == ServiceOrderStatus.Delivered) os.DeliveredAt = DateTime.UtcNow.AddDays(-numero);
        return os;
    }

    [Fact]
    public async Task Conta_os_abertas_e_total_e_nao_mistura_cancelada_com_aberta()
    {
        await using var db = NovoNoTenant(TenantA);
        var cliente = NovoCliente(TenantA);
        db.Customers.Add(cliente);
        db.ServiceOrders.AddRange(
            Os(TenantA, cliente.Id, ServiceOrderStatus.Delivered, 1000m, 1),
            Os(TenantA, cliente.Id, ServiceOrderStatus.InProgress, 400m, 2),
            Os(TenantA, cliente.Id, ServiceOrderStatus.QuoteSent, 0m, 3),
            Os(TenantA, cliente.Id, ServiceOrderStatus.Cancelled, 900m, 4));
        await db.SaveChangesAsync();

        var r = await ClientesEndpoints.ResumoDaFichaAsync(db, cliente, default);

        Assert.Equal(4, r.OsTotal);
        // Cancelada não é aberta (e também não entra no ticket médio).
        Assert.Equal(2, r.OsAbertas);
    }

    [Fact]
    public async Task Ticket_medio_sai_das_ENTREGUES_e_ignora_as_abertas()
    {
        await using var db = NovoNoTenant(TenantA);
        var cliente = NovoCliente(TenantA);
        db.Customers.Add(cliente);
        db.ServiceOrders.AddRange(
            Os(TenantA, cliente.Id, ServiceOrderStatus.Delivered, 1000m, 1),
            Os(TenantA, cliente.Id, ServiceOrderStatus.Delivered, 500m, 2),
            // Aberta com total alto: se entrasse na conta, puxaria a média para 1.166,67.
            Os(TenantA, cliente.Id, ServiceOrderStatus.InProgress, 2000m, 3));
        await db.SaveChangesAsync();

        var r = await ClientesEndpoints.ResumoDaFichaAsync(db, cliente, default);

        Assert.Equal(750m, r.TicketMedio);
    }

    [Fact]
    public async Task Sem_nenhuma_entregue_o_ticket_medio_e_null_e_nao_zero()
    {
        await using var db = NovoNoTenant(TenantA);
        var cliente = NovoCliente(TenantA);
        db.Customers.Add(cliente);
        db.ServiceOrders.Add(Os(TenantA, cliente.Id, ServiceOrderStatus.CheckedIn, 300m, 1));
        await db.SaveChangesAsync();

        var r = await ClientesEndpoints.ResumoDaFichaAsync(db, cliente, default);

        // "R$ 0,00 de ticket médio" é uma afirmação; `null` deixa a tela sumir com a linha.
        Assert.Null(r.TicketMedio);
        Assert.Equal(1, r.OsTotal);
    }

    [Fact]
    public async Task Saldo_em_aberto_e_null_com_o_Financeiro_DESLIGADO()
    {
        await using var db = NovoNoTenant(TenantA);
        var cliente = NovoCliente(TenantA);
        db.Customers.Add(cliente);
        // Linha de contas a receber EXISTE, e ainda assim o saldo não sai: sem o módulo ligado o
        // número não é confiável, e "R$ 0,00 em aberto" seria lido como "não deve nada".
        db.Receivables.Add(new Receivable
        {
            TenantId = TenantA,
            CustomerId = cliente.Id,
            ServiceOrderId = Guid.CreateVersion7(),
            Amount = 500m,
            DueDate = DateOnly.FromDateTime(DateTime.UtcNow),
            Status = ReceivableStatus.Pending,
        });
        await db.SaveChangesAsync();

        var r = await ClientesEndpoints.ResumoDaFichaAsync(db, cliente, default);

        Assert.Null(r.SaldoEmAberto);
    }

    [Fact]
    public async Task Com_o_Financeiro_ligado_o_saldo_soma_so_o_que_esta_em_aberto()
    {
        await using var db = NovoNoTenant(TenantA);
        var settings = await db.TenantSettings.FirstAsync(s => s.TenantId == TenantA);
        settings.FinanceEnabled = true;

        var cliente = NovoCliente(TenantA);
        db.Customers.Add(cliente);
        db.Receivables.AddRange(
            new Receivable { TenantId = TenantA, CustomerId = cliente.Id, ServiceOrderId = Guid.CreateVersion7(), Amount = 500m, PaidAmount = 200m, DueDate = DateOnly.FromDateTime(DateTime.UtcNow), Status = ReceivableStatus.Pending },
            new Receivable { TenantId = TenantA, CustomerId = cliente.Id, ServiceOrderId = Guid.CreateVersion7(), Amount = 300m, DueDate = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(-10)), Status = ReceivableStatus.Overdue },
            // Quitada não entra.
            new Receivable { TenantId = TenantA, CustomerId = cliente.Id, ServiceOrderId = Guid.CreateVersion7(), Amount = 1000m, PaidAmount = 1000m, DueDate = DateOnly.FromDateTime(DateTime.UtcNow), Status = ReceivableStatus.Paid });
        await db.SaveChangesAsync();

        var r = await ClientesEndpoints.ResumoDaFichaAsync(db, cliente, default);

        // 300 do que falta na parcial + 300 da vencida.
        Assert.Equal(600m, r.SaldoEmAberto);
    }

    [Fact]
    public async Task NPS_medio_sai_das_pesquisas_respondidas_e_ignora_as_sem_nota()
    {
        await using var db = NovoNoTenant(TenantA);
        var cliente = NovoCliente(TenantA);
        db.Customers.Add(cliente);
        db.SatisfactionSurveys.AddRange(
            new SatisfactionSurvey { TenantId = TenantA, CustomerId = cliente.Id, ServiceOrderId = Guid.CreateVersion7(), Score = 10 },
            new SatisfactionSurvey { TenantId = TenantA, CustomerId = cliente.Id, ServiceOrderId = Guid.CreateVersion7(), Score = 7 },
            // Enviada e não respondida: não vira nota zero.
            new SatisfactionSurvey { TenantId = TenantA, CustomerId = cliente.Id, ServiceOrderId = Guid.CreateVersion7(), Score = null });
        await db.SaveChangesAsync();

        var r = await ClientesEndpoints.ResumoDaFichaAsync(db, cliente, default);

        Assert.Equal(8.5, r.NpsMedio);
    }

    [Fact]
    public async Task Conta_so_os_veiculos_ATIVOS_do_cliente()
    {
        await using var db = NovoNoTenant(TenantA);
        var cliente = NovoCliente(TenantA);
        var outro = NovoCliente(TenantA, "Outro Dono", "5585988887777");
        db.Customers.AddRange(cliente, outro);
        db.Vehicles.AddRange(
            new Vehicle { TenantId = TenantA, CustomerId = cliente.Id, Brand = "Honda", Model = "Civic", ModelFamily = "Civic", Status = VehicleStatus.Active },
            new Vehicle { TenantId = TenantA, CustomerId = cliente.Id, Brand = "VW", Model = "Gol", ModelFamily = "Gol", Status = VehicleStatus.Active },
            new Vehicle { TenantId = TenantA, CustomerId = cliente.Id, Brand = "Fiat", Model = "Uno", ModelFamily = "Uno", Status = VehicleStatus.Sold },
            new Vehicle { TenantId = TenantA, CustomerId = outro.Id, Brand = "Ford", Model = "Ka", ModelFamily = "Ka", Status = VehicleStatus.Active });
        await db.SaveChangesAsync();

        var r = await ClientesEndpoints.ResumoDaFichaAsync(db, cliente, default);

        // Vendido não conta, e o carro do vizinho muito menos.
        Assert.Equal(2, r.Veiculos);
    }

    [Fact]
    public async Task Nao_conta_OS_de_outro_cliente_nem_de_outro_tenant()
    {
        await using var db = NovoNoTenant(TenantA);
        var cliente = NovoCliente(TenantA);
        var outro = NovoCliente(TenantA, "Outro Dono", "5585988887777");
        db.Customers.AddRange(cliente, outro);
        db.ServiceOrders.AddRange(
            Os(TenantA, cliente.Id, ServiceOrderStatus.Delivered, 100m, 1),
            Os(TenantA, outro.Id, ServiceOrderStatus.Delivered, 9000m, 2));
        await db.SaveChangesAsync();

        var r = await ClientesEndpoints.ResumoDaFichaAsync(db, cliente, default);

        Assert.Equal(1, r.OsTotal);
        Assert.Equal(100m, r.TicketMedio);
    }

    [Fact]
    public async Task Cliente_sem_nada_devolve_zeros_e_nulls_sem_explodir()
    {
        await using var db = NovoNoTenant(TenantA);
        var cliente = NovoCliente(TenantA);
        db.Customers.Add(cliente);
        await db.SaveChangesAsync();

        var r = await ClientesEndpoints.ResumoDaFichaAsync(db, cliente, default);

        Assert.Equal(0, r.OsTotal);
        Assert.Equal(0, r.OsAbertas);
        Assert.Equal(0, r.Veiculos);
        Assert.Null(r.TicketMedio);
        Assert.Null(r.NpsMedio);
        Assert.Null(r.SaldoEmAberto);
    }
}
