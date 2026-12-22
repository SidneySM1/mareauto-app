using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;
using MareAuto.Infrastructure.Services.Finance;
using Microsoft.EntityFrameworkCore;

namespace MareAuto.Tests.Financeiro;

/// <summary>
/// CONTAS A PAGAR: lançar, dar baixa, estornar, cancelar (FIN-05).
///
/// <para>
/// O que estes testes protegem não é a feliz: é a aritmética do saldo e a ordem das recusas. Uma
/// conta cujo saldo fica negativo, ou que aceita baixa depois de cancelada, vira número errado no
/// relatório — e número errado em dinheiro ninguém descobre olhando a tela, só quando o banco não
/// bate no fim do mês.
/// </para>
/// </summary>
public sealed class PayableServiceTests
{
    private static PedidoDeConta Pedido(Guid tenantId, Guid categoriaId, decimal valor = 1_000m,
        DateOnly? vencimento = null, string descricao = "Aluguel da oficina") =>
        new(tenantId, categoriaId, descricao,
            vencimento ?? DateOnly.FromDateTime(DateTime.UtcNow).AddDays(10), valor,
            Favorecido: "Imobiliária Centro");

    [Fact]
    public async Task Conta_manual_nasce_pendente_com_numero_sequencial_da_oficina()
    {
        using var banco = new FinanceiroBanco();
        using var db = banco.Novo(banco.GerenteId);
        var s = banco.Montar(db);
        var categoria = await banco.CategoriaAsync(db, ExpenseCategoryCodes.Rent);

        var (primeira, erro1) = await s.Contas.CriarAsync(Pedido(banco.TenantId, categoria), default);
        var (segunda, erro2) = await s.Contas.CriarAsync(Pedido(banco.TenantId, categoria, 250m, descricao: "Internet"), default);

        Assert.Null(erro1);
        Assert.Null(erro2);
        Assert.Equal(PayableStatus.Pending, primeira!.Status);
        Assert.Equal(PayableOrigin.Manual, primeira.Origin);
        Assert.Equal(1, primeira.Number);
        Assert.Equal(2, segunda!.Number);
        Assert.Equal("única", primeira.Rotulo);
    }

    [Fact]
    public async Task Conta_sem_fornecedor_e_sem_favorecido_e_recusada()
    {
        // Lista com dívida sem dono é lista que ninguém consegue usar: "R$ 2.400 para quem?".
        using var banco = new FinanceiroBanco();
        using var db = banco.Novo(banco.GerenteId);
        var s = banco.Montar(db);
        var categoria = await banco.CategoriaAsync(db, ExpenseCategoryCodes.Rent);

        var (conta, erro) = await s.Contas.CriarAsync(
            Pedido(banco.TenantId, categoria) with { Favorecido = null, FornecedorId = null }, default);

        Assert.Null(conta);
        Assert.Equal(CodigosDoFinanceiro.Validacao, erro!.Code);
        Assert.Contains("para quem", erro.Mensagem, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Categoria_de_outra_oficina_nao_serve()
    {
        using var banco = new FinanceiroBanco();
        using var db = banco.Novo(banco.GerenteId);
        var s = banco.Montar(db);

        var (conta, erro) = await s.Contas.CriarAsync(Pedido(banco.TenantId, Guid.CreateVersion7()), default);

        Assert.Null(conta);
        Assert.Equal(CodigosDoFinanceiro.Validacao, erro!.Code);
    }

    [Fact]
    public async Task Baixa_parcial_mantem_a_conta_em_aberto_e_abate_so_o_principal()
    {
        using var banco = new FinanceiroBanco();
        using var db = banco.Novo(banco.GerenteId);
        var s = banco.Montar(db);
        var categoria = await banco.CategoriaAsync(db, ExpenseCategoryCodes.Rent);
        var (conta, _) = await s.Contas.CriarAsync(Pedido(banco.TenantId, categoria, 1_000m), default);

        var (atualizada, baixa, erro) = await s.Contas.PagarAsync(
            new PedidoDeBaixa(banco.TenantId, conta!.Id, PaymentMethod.Pix, Valor: 400m), default);

        Assert.Null(erro);
        Assert.Equal(400m, baixa!.Amount);
        Assert.Equal(600m, atualizada!.Saldo);
        Assert.Equal(PayableStatus.Pending, atualizada.Status);
        Assert.True(atualizada.EstaAberta);
    }

    [Fact]
    public async Task Baixa_total_marca_paga_e_guarda_quem_pagou_e_o_comprovante()
    {
        using var banco = new FinanceiroBanco();
        using var db = banco.Novo(banco.GerenteId);
        var s = banco.Montar(db);
        var categoria = await banco.CategoriaAsync(db, ExpenseCategoryCodes.Rent);
        var (conta, _) = await s.Contas.CriarAsync(Pedido(banco.TenantId, categoria, 1_000m), default);

        var (atualizada, baixa, erro) = await s.Contas.PagarAsync(
            new PedidoDeBaixa(banco.TenantId, conta!.Id, PaymentMethod.Transfer,
                ComprovanteChave: "tenant/os/comprovante.jpg", AtorId: banco.GerenteId), default);

        Assert.Null(erro);
        Assert.Equal(PayableStatus.Paid, atualizada!.Status);
        Assert.Equal(0m, atualizada.Saldo);
        Assert.NotNull(atualizada.PaidAt);
        Assert.Equal(banco.GerenteId, baixa!.PaidById);
        Assert.Equal("tenant/os/comprovante.jpg", baixa.ReceiptFileKey);
    }

    [Fact]
    public async Task Baixa_maior_que_o_saldo_e_recusada_dizendo_o_saldo()
    {
        using var banco = new FinanceiroBanco();
        using var db = banco.Novo(banco.GerenteId);
        var s = banco.Montar(db);
        var categoria = await banco.CategoriaAsync(db, ExpenseCategoryCodes.Rent);
        var (conta, _) = await s.Contas.CriarAsync(Pedido(banco.TenantId, categoria, 1_000m), default);

        var (_, _, erro) = await s.Contas.PagarAsync(
            new PedidoDeBaixa(banco.TenantId, conta!.Id, PaymentMethod.Pix, Valor: 1_500m), default);

        Assert.Equal(CodigosDoFinanceiro.Validacao, erro!.Code);
        Assert.Equal(1_000m, erro.Saldo);
    }

    [Fact]
    public async Task Juros_pagos_nao_aumentam_o_principal_mas_entram_no_desembolso()
    {
        // ESTE É O TESTE DA DECISÃO: se juros entrassem no principal, `Saldo = Amount − PaidAmount`
        // deixaria de valer e apareceria um terceiro valor para discordar dos outros dois.
        using var banco = new FinanceiroBanco();
        using var db = banco.Novo(banco.GerenteId);
        var s = banco.Montar(db);
        var categoria = await banco.CategoriaAsync(db, ExpenseCategoryCodes.Rent);
        var (conta, _) = await s.Contas.CriarAsync(Pedido(banco.TenantId, categoria, 1_000m), default);

        var (atualizada, baixa, _) = await s.Contas.PagarAsync(
            new PedidoDeBaixa(banco.TenantId, conta!.Id, PaymentMethod.Boleto, Juros: 37.50m), default);

        Assert.Equal(1_000m, baixa!.Amount);          // principal
        Assert.Equal(37.50m, baixa.LateFee);
        Assert.Equal(1_037.50m, baixa.CashOut);       // o que saiu do caixa
        Assert.Equal(1_000m, atualizada!.Amount);     // o combinado não mudou
        Assert.Equal(PayableStatus.Paid, atualizada.Status);
    }

    [Fact]
    public async Task Desconto_entra_no_desembolso_sem_deixar_a_conta_em_aberto()
    {
        using var banco = new FinanceiroBanco();
        using var db = banco.Novo(banco.GerenteId);
        var s = banco.Montar(db);
        var categoria = await banco.CategoriaAsync(db, ExpenseCategoryCodes.Rent);
        var (conta, _) = await s.Contas.CriarAsync(Pedido(banco.TenantId, categoria, 1_000m), default);

        var (atualizada, baixa, _) = await s.Contas.PagarAsync(
            new PedidoDeBaixa(banco.TenantId, conta!.Id, PaymentMethod.Pix, Desconto: 50m), default);

        Assert.Equal(950m, baixa!.CashOut);
        Assert.Equal(PayableStatus.Paid, atualizada!.Status);
        Assert.Equal(0m, atualizada.Saldo);
    }

    [Fact]
    public async Task Conta_cancelada_nao_aceita_baixa()
    {
        using var banco = new FinanceiroBanco();
        using var db = banco.Novo(banco.GerenteId);
        var s = banco.Montar(db);
        var categoria = await banco.CategoriaAsync(db, ExpenseCategoryCodes.Rent);
        var (conta, _) = await s.Contas.CriarAsync(Pedido(banco.TenantId, categoria), default);
        await s.Contas.CancelarAsync(banco.TenantId, conta!.Id, "lançamento errado", banco.GerenteId, null, default);

        var (_, _, erro) = await s.Contas.PagarAsync(
            new PedidoDeBaixa(banco.TenantId, conta.Id, PaymentMethod.Pix), default);

        Assert.Equal(CodigosDoFinanceiro.OperacaoInvalida, erro!.Code);
    }

    [Fact]
    public async Task Conta_com_pagamento_nao_pode_ser_cancelada_so_estornada()
    {
        // Cancelar aqui apagaria do relatório um desembolso que de fato saiu do caixa.
        using var banco = new FinanceiroBanco();
        using var db = banco.Novo(banco.GerenteId);
        var s = banco.Montar(db);
        var categoria = await banco.CategoriaAsync(db, ExpenseCategoryCodes.Rent);
        var (conta, _) = await s.Contas.CriarAsync(Pedido(banco.TenantId, categoria, 1_000m), default);
        await s.Contas.PagarAsync(new PedidoDeBaixa(banco.TenantId, conta!.Id, PaymentMethod.Pix, Valor: 100m), default);

        var (_, erro) = await s.Contas.CancelarAsync(banco.TenantId, conta.Id, "desisti", banco.GerenteId, null, default);

        Assert.Equal(CodigosDoFinanceiro.OperacaoInvalida, erro!.Code);
        Assert.Contains("Estorne", erro.Mensagem, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Estorno_e_linha_nova_e_devolve_a_conta_para_aberta()
    {
        using var banco = new FinanceiroBanco();
        using var db = banco.Novo(banco.GerenteId);
        var s = banco.Montar(db);
        var categoria = await banco.CategoriaAsync(db, ExpenseCategoryCodes.Rent);
        var (conta, _) = await s.Contas.CriarAsync(Pedido(banco.TenantId, categoria, 1_000m), default);
        var (_, baixa, _) = await s.Contas.PagarAsync(
            new PedidoDeBaixa(banco.TenantId, conta!.Id, PaymentMethod.Pix), default);

        var (atualizada, estorno, erro) = await s.Contas.EstornarBaixaAsync(
            banco.TenantId, baixa!.Id, "pagamento em duplicidade", banco.GerenteId, default);

        Assert.Null(erro);
        Assert.Equal(-1_000m, estorno!.Amount);
        Assert.Equal(baixa.Id, estorno.ReversalOfId);
        Assert.Equal(0m, atualizada!.PaidAmount);
        Assert.True(atualizada.EstaAberta);

        // A original CONTINUA na tabela, marcada: é o histórico que a conciliação lê.
        var linhas = await db.PayablePayments.IgnoreQueryFilters()
            .Where(b => b.PayableId == conta.Id).ToListAsync();
        Assert.Equal(2, linhas.Count);
        Assert.Contains(linhas, b => b.Id == baixa.Id && b.Status == PaymentRecordStatus.Refunded);
    }

    [Fact]
    public async Task Estorno_do_mesmo_pagamento_duas_vezes_e_recusado()
    {
        using var banco = new FinanceiroBanco();
        using var db = banco.Novo(banco.GerenteId);
        var s = banco.Montar(db);
        var categoria = await banco.CategoriaAsync(db, ExpenseCategoryCodes.Rent);
        var (conta, _) = await s.Contas.CriarAsync(Pedido(banco.TenantId, categoria, 500m), default);
        var (_, baixa, _) = await s.Contas.PagarAsync(
            new PedidoDeBaixa(banco.TenantId, conta!.Id, PaymentMethod.Pix), default);
        await s.Contas.EstornarBaixaAsync(banco.TenantId, baixa!.Id, "engano", banco.GerenteId, default);

        var (_, _, erro) = await s.Contas.EstornarBaixaAsync(
            banco.TenantId, baixa.Id, "engano de novo", banco.GerenteId, default);

        Assert.Equal(CodigosDoFinanceiro.OperacaoInvalida, erro!.Code);
    }

    [Fact]
    public async Task Editar_para_valor_menor_que_o_ja_pago_e_recusado()
    {
        // Senão o saldo ficaria negativo e a conta viraria "paga" sem ninguém quitar a diferença.
        using var banco = new FinanceiroBanco();
        using var db = banco.Novo(banco.GerenteId);
        var s = banco.Montar(db);
        var categoria = await banco.CategoriaAsync(db, ExpenseCategoryCodes.Rent);
        var (conta, _) = await s.Contas.CriarAsync(Pedido(banco.TenantId, categoria, 1_000m), default);
        await s.Contas.PagarAsync(new PedidoDeBaixa(banco.TenantId, conta!.Id, PaymentMethod.Pix, Valor: 600m), default);

        var (_, erro) = await s.Contas.AtualizarAsync(
            Pedido(banco.TenantId, categoria, 400m) with { Id = conta.Id }, default);

        Assert.Equal(CodigosDoFinanceiro.Validacao, erro!.Code);
    }

    [Fact]
    public async Task Conta_lancada_com_vencimento_no_passado_ja_NASCE_vencida()
    {
        // `CriarAsync` chama `RecalcularStatus` no lançamento, então o job não tem o que virar:
        // quem digita o boleto atrasado da semana passada vê "Vencida" na hora, e não só no dia
        // seguinte, quando o job rodasse.
        using var banco = new FinanceiroBanco();
        using var db = banco.Novo(banco.GerenteId);
        var s = banco.Montar(db);
        var categoria = await banco.CategoriaAsync(db, ExpenseCategoryCodes.Rent);
        var hoje = DateOnly.FromDateTime(DateTime.UtcNow);

        var (ontem, _) = await s.Contas.CriarAsync(
            Pedido(banco.TenantId, categoria, vencimento: hoje.AddDays(-1)), default);
        var (venceHoje, _) = await s.Contas.CriarAsync(
            Pedido(banco.TenantId, categoria, vencimento: hoje, descricao: "Internet"), default);

        Assert.Equal(PayableStatus.Overdue, ontem!.Status);
        Assert.Equal(3, ontem.DiasDeAtraso(hoje.AddDays(2)));
        // Vencer HOJE ainda é estar em dia: o boleto do dia pode ser pago até o fim do expediente.
        Assert.Equal(PayableStatus.Pending, venceHoje!.Status);
    }

    [Fact]
    public async Task O_job_vira_a_conta_quando_o_dia_passa()
    {
        using var banco = new FinanceiroBanco();
        using var db = banco.Novo(banco.GerenteId);
        var s = banco.Montar(db);
        var categoria = await banco.CategoriaAsync(db, ExpenseCategoryCodes.Rent);
        var hoje = DateOnly.FromDateTime(DateTime.UtcNow);

        var (amanha, _) = await s.Contas.CriarAsync(
            Pedido(banco.TenantId, categoria, vencimento: hoje.AddDays(1)), default);
        Assert.Equal(PayableStatus.Pending, amanha!.Status);

        // Dois dias depois, o job roda com o dia LOCAL da oficina.
        var viradas = await s.Contas.MarcarVencidasAsync(banco.TenantId, hoje.AddDays(2), default);
        await s.Uow.CommitAsync(default);

        Assert.Equal(1, viradas);
        Assert.Equal(PayableStatus.Overdue, amanha.Status);
    }

    [Fact]
    public async Task Conta_de_outra_oficina_nao_e_alcancada()
    {
        using var banco = new FinanceiroBanco();
        using var db = banco.Novo(banco.GerenteId);
        var s = banco.Montar(db);
        var categoria = await banco.CategoriaAsync(db, ExpenseCategoryCodes.Rent);
        var (conta, _) = await s.Contas.CriarAsync(Pedido(banco.TenantId, categoria), default);

        var (achada, erro) = await s.Contas.CancelarAsync(
            banco.OutroTenantId, conta!.Id, "tentando de fora", null, null, default);

        Assert.Null(achada);
        Assert.Equal(CodigosDoFinanceiro.NaoEncontrado, erro!.Code);
    }

    [Fact]
    public async Task O_aviso_de_conta_vencida_NUNCA_tem_cliente()
    {
        // O guard-rail do módulo: o despachante usa o CustomerId para escolher o caminho do
        // cliente. Preenchido, o cliente receberia WhatsApp sobre o aluguel da oficina.
        using var banco = new FinanceiroBanco();
        using var db = banco.Novo(banco.GerenteId);
        var s = banco.Montar(db);
        var categoria = await banco.CategoriaAsync(db, ExpenseCategoryCodes.Rent);
        var hoje = DateOnly.FromDateTime(DateTime.UtcNow);
        var (conta, _) = await s.Contas.CriarAsync(
            Pedido(banco.TenantId, categoria, vencimento: hoje.AddDays(-5)), default);

        await s.Contas.MarcarVencidasAsync(banco.TenantId, hoje, default);
        var paraAvisar = await s.Contas.ParaAvisarAsync(banco.TenantId, hoje, default);
        await s.Contas.PrepararAvisoAsync(paraAvisar[0], default);
        await s.Uow.CommitAsync(default);

        var evento = s.Despachante.Ultimo("payable.overdue");
        Assert.NotNull(evento);
        Assert.Null(evento!.CustomerId);
        Assert.Equal(1, conta!.RemindersSent);
    }

    [Fact]
    public async Task Conta_vencida_recebe_no_maximo_dois_avisos()
    {
        using var banco = new FinanceiroBanco();
        using var db = banco.Novo(banco.GerenteId);
        var s = banco.Montar(db);
        var categoria = await banco.CategoriaAsync(db, ExpenseCategoryCodes.Rent);
        var hoje = DateOnly.FromDateTime(DateTime.UtcNow);
        var (conta, _) = await s.Contas.CriarAsync(
            Pedido(banco.TenantId, categoria, vencimento: hoje.AddDays(-5)), default);
        await s.Contas.MarcarVencidasAsync(banco.TenantId, hoje, default);

        // Dois avisos já dados, e o último fora da janela de 20 h: mesmo assim o terceiro não sai.
        conta!.RemindersSent = 2;
        conta.LastReminderAt = DateTime.UtcNow.AddDays(-30);
        await s.Uow.CommitAsync(default);

        var paraAvisar = await s.Contas.ParaAvisarAsync(banco.TenantId, hoje, default);

        Assert.Empty(paraAvisar);
    }

    [Fact]
    public async Task Avisada_ha_pouco_nao_entra_de_novo_na_fila()
    {
        using var banco = new FinanceiroBanco();
        using var db = banco.Novo(banco.GerenteId);
        var s = banco.Montar(db);
        var categoria = await banco.CategoriaAsync(db, ExpenseCategoryCodes.Rent);
        var hoje = DateOnly.FromDateTime(DateTime.UtcNow);
        var (conta, _) = await s.Contas.CriarAsync(
            Pedido(banco.TenantId, categoria, vencimento: hoje.AddDays(-5)), default);
        await s.Contas.MarcarVencidasAsync(banco.TenantId, hoje, default);
        conta!.RemindersSent = 1;
        conta.LastReminderAt = DateTime.UtcNow.AddHours(-2);
        await s.Uow.CommitAsync(default);

        Assert.Empty(await s.Contas.ParaAvisarAsync(banco.TenantId, hoje, default));
    }
}
