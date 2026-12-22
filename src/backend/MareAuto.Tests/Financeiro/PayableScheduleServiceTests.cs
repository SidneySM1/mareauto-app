using MareAuto.Domain.Enums;
using MareAuto.Infrastructure.Services.Finance;
using Microsoft.EntityFrameworkCore;

namespace MareAuto.Tests.Financeiro;

/// <summary>
/// AS CONTAS FIXAS contra banco de verdade (FIN-05).
///
/// <para>
/// A aritmética já tem teste próprio e puro em <c>CalendarioDeRecorrenciaTests</c>. O que se prova
/// aqui é o que só aparece com estado em disco: não duplicar entre dois ticks, não cobrar o período
/// pausado, e editar a regra sem reescrever o que já foi pago.
/// </para>
/// </summary>
public sealed class PayableScheduleServiceTests
{
    private static PedidoDeContaFixa Pedido(Guid tenantId, Guid categoriaId, DateOnly inicio,
        decimal valor = 2_400m, RecurrenceFrequency freq = RecurrenceFrequency.Monthly,
        int? diaDoMes = null, int? ocorrencias = null, DateOnly? fim = null,
        DueDateAdjustment ajuste = DueDateAdjustment.KeepDay) =>
        new(tenantId, categoriaId, "Aluguel da oficina", valor, freq, inicio,
            DiaDoMes: diaDoMes, Ocorrencias: ocorrencias, Fim: fim, AjusteDeVencimento: ajuste,
            Favorecido: "Imobiliária Centro");

    [Fact]
    public async Task Criar_a_regra_ja_mostra_as_proximas_contas()
    {
        // É o que a tela precisa: a pessoa cadastra o aluguel e vê os vencimentos na hora, em vez
        // de esperar o job das 9h do dia seguinte para descobrir se acertou o dia.
        using var banco = new FinanceiroBanco();
        using var db = banco.Novo(banco.GerenteId);
        var s = banco.Montar(db);
        var categoria = await banco.CategoriaAsync(db, ExpenseCategoryCodes.Rent);
        var hoje = DateOnly.FromDateTime(DateTime.UtcNow);

        var (regra, geradas, erro) = await s.ContasFixas.CriarAsync(
            Pedido(banco.TenantId, categoria, hoje), default);

        Assert.Null(erro);
        Assert.NotEmpty(geradas);
        Assert.All(geradas, c => Assert.Equal(PayableOrigin.Recurrence, c.Origin));
        Assert.All(geradas, c => Assert.Equal(regra!.Id, c.PayableScheduleId));
        // A janela padrão é de 45 dias: mensal cabe duas (hoje e o mês que vem).
        Assert.Equal(2, geradas.Count);
        Assert.Equal([1, 2], geradas.Select(c => c.OccurrenceNumber).ToArray());
    }

    [Fact]
    public async Task O_aluguel_do_dia_31_nao_escorrega_ao_longo_dos_meses()
    {
        // O mesmo caso do teste puro, agora atravessando o banco: é a conta que a pessoa vai ver.
        using var banco = new FinanceiroBanco();
        using var db = banco.Novo(banco.GerenteId);
        var s = banco.Montar(db);
        var categoria = await banco.CategoriaAsync(db, ExpenseCategoryCodes.Rent);
        var inicio = new DateOnly(2027, 1, 31);

        var (regra, _, _) = await s.ContasFixas.CriarAsync(
            Pedido(banco.TenantId, categoria, inicio, diaDoMes: 31, ocorrencias: 5), default);

        // Gera o ano inteiro de uma vez com a janela larga.
        regra!.LeadDays = 90;
        await s.Uow.CommitAsync(default);
        await s.ContasFixas.GerarOcorrenciasAsync(banco.TenantId, new DateOnly(2027, 4, 1), 100, default);
        await s.Uow.CommitAsync(default);

        var datas = await db.Payables.IgnoreQueryFilters()
            .Where(p => p.PayableScheduleId == regra.Id)
            .OrderBy(p => p.OccurrenceNumber)
            .Select(p => p.DueDate)
            .ToListAsync();

        Assert.Equal(new DateOnly(2027, 1, 31), datas[0]);
        Assert.Equal(new DateOnly(2027, 2, 28), datas[1]);
        Assert.Equal(new DateOnly(2027, 3, 31), datas[2]);  // VOLTOU ao 31
        Assert.Equal(new DateOnly(2027, 4, 30), datas[3]);
        Assert.Equal(new DateOnly(2027, 5, 31), datas[4]);
    }

    [Fact]
    public async Task Dois_ticks_no_mesmo_dia_nao_duplicam_a_ocorrencia()
    {
        // O agendador guarda a última execução em MEMÓRIA: reiniciar a API roda o job na hora.
        using var banco = new FinanceiroBanco();
        using var db = banco.Novo(banco.GerenteId);
        var s = banco.Montar(db);
        var categoria = await banco.CategoriaAsync(db, ExpenseCategoryCodes.Rent);
        var hoje = DateOnly.FromDateTime(DateTime.UtcNow);

        var (regra, geradas, _) = await s.ContasFixas.CriarAsync(Pedido(banco.TenantId, categoria, hoje), default);
        var antes = geradas.Count;

        var segundaRodada = await s.ContasFixas.GerarOcorrenciasAsync(banco.TenantId, hoje, 100, default);
        await s.Uow.CommitAsync(default);
        var terceiraRodada = await s.ContasFixas.GerarOcorrenciasAsync(banco.TenantId, hoje, 100, default);
        await s.Uow.CommitAsync(default);

        Assert.Empty(segundaRodada);
        Assert.Empty(terceiraRodada);
        Assert.Equal(antes, await db.Payables.IgnoreQueryFilters().CountAsync(p => p.PayableScheduleId == regra!.Id));
    }

    [Fact]
    public async Task Regra_criada_com_inicio_no_passado_nao_despeja_um_ano_de_contas_num_tick()
    {
        using var banco = new FinanceiroBanco();
        using var db = banco.Novo(banco.GerenteId);
        var s = banco.Montar(db);
        var categoria = await banco.CategoriaAsync(db, ExpenseCategoryCodes.Rent);
        var hoje = DateOnly.FromDateTime(DateTime.UtcNow);

        var (regra, geradas, _) = await s.ContasFixas.CriarAsync(
            Pedido(banco.TenantId, categoria, hoje.AddYears(-5)), default);

        Assert.Equal(PayableScheduleService.MaxOcorrenciasPorRegra, geradas.Count);
        Assert.Equal(PayableScheduleService.MaxOcorrenciasPorRegra, regra!.GeneratedCount);
    }

    [Fact]
    public async Task O_teto_por_execucao_vale_para_o_tick_inteiro()
    {
        using var banco = new FinanceiroBanco();
        using var db = banco.Novo(banco.GerenteId);
        var s = banco.Montar(db);
        var aluguel = await banco.CategoriaAsync(db, ExpenseCategoryCodes.Rent);
        var hoje = DateOnly.FromDateTime(DateTime.UtcNow);

        // Três regras bem atrasadas; o teto do tick é 5.
        for (var i = 0; i < 3; i++)
            await s.ContasFixas.CriarAsync(Pedido(banco.TenantId, aluguel, hoje.AddYears(-3)) with
            {
                Descricao = $"Conta fixa {i}",
                Frequencia = RecurrenceFrequency.Weekly,
            }, default);

        var geradas = await s.ContasFixas.GerarOcorrenciasAsync(banco.TenantId, hoje, 5, default);
        await s.Uow.CommitAsync(default);

        Assert.True(geradas.Count <= 5, $"gerou {geradas.Count}, o teto era 5");
    }

    [Fact]
    public async Task Regra_pausada_nao_gera_e_ao_retomar_nao_cobra_o_periodo_pausado()
    {
        // Pausa de dois meses não pode virar duas contas vencidas no instante do religamento.
        using var banco = new FinanceiroBanco();
        using var db = banco.Novo(banco.GerenteId);
        var s = banco.Montar(db);
        var categoria = await banco.CategoriaAsync(db, ExpenseCategoryCodes.Rent);
        var inicio = new DateOnly(2027, 1, 10);

        var (regra, _, _) = await s.ContasFixas.CriarAsync(
            Pedido(banco.TenantId, categoria, inicio, diaDoMes: 10), default);
        await s.ContasFixas.PausarAsync(banco.TenantId, regra!.Id, "obra na oficina", banco.GerenteId, default);

        var durante = await s.ContasFixas.GerarOcorrenciasAsync(banco.TenantId, new DateOnly(2027, 4, 1), 100, default);
        Assert.Empty(durante);

        await s.ContasFixas.RetomarAsync(banco.TenantId, regra.Id, new DateOnly(2027, 4, 1), banco.GerenteId, default);

        Assert.Equal(PayableScheduleStatus.Active, regra.Status);
        // A próxima é a de abril em diante, não a de fevereiro que ficou para trás.
        Assert.True(regra.NextDueDate >= new DateOnly(2027, 4, 1),
            $"próxima ficou em {regra.NextDueDate}, cobrando o período pausado");
    }

    [Fact]
    public async Task Regra_com_numero_de_ocorrencias_para_na_ultima_e_rotula_3_de_3()
    {
        using var banco = new FinanceiroBanco();
        using var db = banco.Novo(banco.GerenteId);
        var s = banco.Montar(db);
        var categoria = await banco.CategoriaAsync(db, ExpenseCategoryCodes.Rent);
        var inicio = new DateOnly(2027, 1, 10);

        var (regra, _, _) = await s.ContasFixas.CriarAsync(
            Pedido(banco.TenantId, categoria, inicio, ocorrencias: 3), default);
        regra!.LeadDays = 90;
        await s.Uow.CommitAsync(default);

        await s.ContasFixas.GerarOcorrenciasAsync(banco.TenantId, new DateOnly(2027, 3, 1), 100, default);
        var encerradas = await s.ContasFixas.EncerrarRegrasVencidasAsync(banco.TenantId, new DateOnly(2027, 4, 1), default);
        await s.Uow.CommitAsync(default);

        var contas = await db.Payables.IgnoreQueryFilters()
            .Where(p => p.PayableScheduleId == regra.Id)
            .OrderBy(p => p.OccurrenceNumber).ToListAsync();

        Assert.Equal(3, contas.Count);
        Assert.Equal("3 de 3", contas[^1].Rotulo);
        Assert.Equal(1, encerradas);
        Assert.Equal(PayableScheduleStatus.Ended, regra.Status);
    }

    [Fact]
    public async Task Regra_com_data_final_nao_passa_dela()
    {
        using var banco = new FinanceiroBanco();
        using var db = banco.Novo(banco.GerenteId);
        var s = banco.Montar(db);
        var categoria = await banco.CategoriaAsync(db, ExpenseCategoryCodes.Rent);

        var (regra, _, _) = await s.ContasFixas.CriarAsync(
            Pedido(banco.TenantId, categoria, new DateOnly(2027, 1, 10), fim: new DateOnly(2027, 3, 31)), default);
        regra!.LeadDays = 90;
        await s.Uow.CommitAsync(default);
        await s.ContasFixas.GerarOcorrenciasAsync(banco.TenantId, new DateOnly(2027, 6, 1), 100, default);
        await s.Uow.CommitAsync(default);

        var datas = await db.Payables.IgnoreQueryFilters()
            .Where(p => p.PayableScheduleId == regra.Id).Select(p => p.DueDate).ToListAsync();

        Assert.All(datas, d => Assert.True(d <= new DateOnly(2027, 3, 31), $"{d} passou do fim"));
    }

    [Fact]
    public async Task Editar_so_o_valor_muda_as_futuras_em_aberto_e_nao_toca_na_paga()
    {
        using var banco = new FinanceiroBanco();
        using var db = banco.Novo(banco.GerenteId);
        var s = banco.Montar(db);
        var categoria = await banco.CategoriaAsync(db, ExpenseCategoryCodes.Rent);
        var hoje = DateOnly.FromDateTime(DateTime.UtcNow);

        var (regra, geradas, _) = await s.ContasFixas.CriarAsync(
            Pedido(banco.TenantId, categoria, hoje, valor: 2_400m), default);

        // A primeira é paga; a segunda continua em aberto no futuro.
        await s.Contas.PagarAsync(new PedidoDeBaixa(banco.TenantId, geradas[0].Id, PaymentMethod.Pix), default);

        var (_, atualizadas, regeradas, erro) = await s.ContasFixas.AtualizarAsync(
            Pedido(banco.TenantId, categoria, hoje, valor: 2_600m) with { Id = regra!.Id }, default);

        Assert.Null(erro);
        Assert.Equal(0, regeradas);
        Assert.Equal(1, atualizadas);
        Assert.Equal(2_400m, geradas[0].Amount);   // a paga não foi tocada
        Assert.Equal(2_600m, geradas[1].Amount);
    }

    [Fact]
    public async Task Mudar_o_dia_do_vencimento_cancela_as_futuras_e_regera_com_numeros_NOVOS()
    {
        // Número de ocorrência não se reaproveita: se reaproveitasse, o índice único deixaria de
        // proteger, e "por que a ocorrência 2 sumiu" não teria resposta em lugar nenhum.
        using var banco = new FinanceiroBanco();
        using var db = banco.Novo(banco.GerenteId);
        var s = banco.Montar(db);
        var categoria = await banco.CategoriaAsync(db, ExpenseCategoryCodes.Rent);

        // Começa no FUTURO de propósito: uma ocorrência que já nasceu vencida é dívida real e a
        // edição da regra não a cancela — o que é certo, mas embaralharia o que este teste mede.
        var inicio = DateOnly.FromDateTime(DateTime.UtcNow).AddDays(3);
        var novoDia = inicio.Day == 20 ? 21 : 20;

        var (regra, geradas, _) = await s.ContasFixas.CriarAsync(
            Pedido(banco.TenantId, categoria, inicio), default);
        var numerosAntigos = geradas.Select(g => g.OccurrenceNumber).ToList();
        Assert.NotEmpty(numerosAntigos);

        var (_, _, regeradas, erro) = await s.ContasFixas.AtualizarAsync(
            Pedido(banco.TenantId, categoria, inicio, diaDoMes: novoDia) with { Id = regra!.Id }, default);

        Assert.Null(erro);
        Assert.True(regeradas > 0, "mudar o dia do vencimento não gerou nenhuma ocorrência nova");

        var vivas = await db.Payables.IgnoreQueryFilters()
            .Where(p => p.PayableScheduleId == regra.Id && p.Status != PayableStatus.Cancelled)
            .ToListAsync();

        Assert.All(vivas, c => Assert.DoesNotContain(c.OccurrenceNumber, numerosAntigos));
        Assert.All(vivas, c => Assert.Equal(novoDia, c.DueDate.Day));
    }

    [Fact]
    public async Task Encerrar_sem_cancelar_futuras_deixa_as_contas_em_pe()
    {
        // Encerrar a regra não paga ninguém: a dívida que já existe continua existindo.
        using var banco = new FinanceiroBanco();
        using var db = banco.Novo(banco.GerenteId);
        var s = banco.Montar(db);
        var categoria = await banco.CategoriaAsync(db, ExpenseCategoryCodes.Rent);
        var hoje = DateOnly.FromDateTime(DateTime.UtcNow);
        var (regra, geradas, _) = await s.ContasFixas.CriarAsync(Pedido(banco.TenantId, categoria, hoje), default);

        var (_, canceladas, erro) = await s.ContasFixas.EncerrarAsync(
            banco.TenantId, regra!.Id, cancelarFuturas: false, hoje, banco.GerenteId, default);

        Assert.Null(erro);
        Assert.Equal(0, canceladas);
        Assert.All(geradas, c => Assert.NotEqual(PayableStatus.Cancelled, c.Status));
        Assert.Equal(PayableScheduleStatus.Ended, regra.Status);
        Assert.Null(regra.NextDueDate);
    }

    [Fact]
    public async Task Encerrar_cancelando_futuras_nao_mexe_na_que_ja_foi_paga()
    {
        using var banco = new FinanceiroBanco();
        using var db = banco.Novo(banco.GerenteId);
        var s = banco.Montar(db);
        var categoria = await banco.CategoriaAsync(db, ExpenseCategoryCodes.Rent);
        var hoje = DateOnly.FromDateTime(DateTime.UtcNow);
        var (regra, geradas, _) = await s.ContasFixas.CriarAsync(Pedido(banco.TenantId, categoria, hoje), default);
        await s.Contas.PagarAsync(new PedidoDeBaixa(banco.TenantId, geradas[0].Id, PaymentMethod.Pix), default);

        var (_, canceladas, _) = await s.ContasFixas.EncerrarAsync(
            banco.TenantId, regra!.Id, cancelarFuturas: true, hoje, banco.GerenteId, default);

        Assert.Equal(1, canceladas);
        Assert.Equal(PayableStatus.Paid, geradas[0].Status);
        Assert.Equal(PayableStatus.Cancelled, geradas[1].Status);
    }

    [Fact]
    public async Task Conta_fixa_de_uma_ocorrencia_so_e_recusada_com_o_caminho_certo_na_mensagem()
    {
        using var banco = new FinanceiroBanco();
        using var db = banco.Novo(banco.GerenteId);
        var s = banco.Montar(db);
        var categoria = await banco.CategoriaAsync(db, ExpenseCategoryCodes.Rent);

        var (regra, _, erro) = await s.ContasFixas.CriarAsync(
            Pedido(banco.TenantId, categoria, DateOnly.FromDateTime(DateTime.UtcNow), ocorrencias: 1), default);

        Assert.Null(regra);
        Assert.Equal(CodigosDoFinanceiro.Validacao, erro!.Code);
        Assert.Contains("Nova conta", erro.Mensagem);
    }

    [Fact]
    public async Task Data_final_antes_do_inicio_e_recusada()
    {
        using var banco = new FinanceiroBanco();
        using var db = banco.Novo(banco.GerenteId);
        var s = banco.Montar(db);
        var categoria = await banco.CategoriaAsync(db, ExpenseCategoryCodes.Rent);
        var hoje = DateOnly.FromDateTime(DateTime.UtcNow);

        var (_, _, erro) = await s.ContasFixas.CriarAsync(
            Pedido(banco.TenantId, categoria, hoje, fim: hoje.AddDays(-1)), default);

        Assert.Equal(CodigosDoFinanceiro.Validacao, erro!.Code);
    }
}
