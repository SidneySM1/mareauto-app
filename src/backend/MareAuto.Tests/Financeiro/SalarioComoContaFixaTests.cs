using MareAuto.Domain.Enums;
using MareAuto.Infrastructure.Services.Finance;
using Microsoft.EntityFrameworkCore;

namespace MareAuto.Tests.Financeiro;

/// <summary>
/// O SALÁRIO COMO CONTA FIXA (FIN-05) — e por que NÃO é folha de pagamento.
///
/// <para>
/// O dono perguntou se dava para automatizar salário. Folha calculada não entra, e é decisão: o
/// valor varia com hora extra, falta e adiantamento, e o encargo depende do contador. Um salário
/// que o sistema calcula errado é pior que nenhum — alguém paga o chute.
/// </para>
///
/// <para>
/// O que existe é o meio-termo honesto: o valor gravado na ficha da pessoa vira uma conta fixa
/// mensal. O sistema REPETE o que foi definido. Mudou o valor, muda a regra, e vale para a frente.
/// </para>
/// </summary>
public sealed class SalarioComoContaFixaTests
{
    private static PedidoDeContaFixa DoSalario(Guid tenantId, Guid categoriaId, Guid usuarioId,
        decimal valor, int dia, DateOnly inicio) =>
        new(tenantId, categoriaId, "Salário de Mecânico Teste", valor, RecurrenceFrequency.Monthly, inicio,
            DiaDoMes: dia, Favorecido: "Mecânico Teste", Origem: PayableOrigin.Payroll,
            ChaveDeOrigem: PayableAutomation.ChaveDoSalario(usuarioId));

    [Fact]
    public async Task O_salario_vira_conta_fixa_mensal_com_a_origem_certa()
    {
        using var banco = new FinanceiroBanco();
        using var db = banco.Novo(banco.GerenteId);
        var s = banco.Montar(db);
        var categoria = await banco.CategoriaAsync(db, ExpenseCategoryCodes.Payroll);

        var (regra, geradas, erro) = await s.ContasFixas.CriarAsync(
            DoSalario(banco.TenantId, categoria, banco.MecanicoId, 2_800m, 5, new DateOnly(2027, 1, 5)), default);

        Assert.Null(erro);
        Assert.Equal(RecurrenceFrequency.Monthly, regra!.Frequency);
        Assert.Equal(5, regra.DayOfMonth);
        Assert.Equal(2_800m, regra.Amount);
        Assert.Equal(PayableAutomation.ChaveDoSalario(banco.MecanicoId), regra.SourceKey);
        Assert.All(geradas, c => Assert.Equal(PayableOrigin.Payroll, c.Origin));
    }

    [Fact]
    public async Task Clicar_duas_vezes_NAO_cria_dois_salarios()
    {
        // É o defeito que a chave de origem existe para impedir, e ele seria silencioso: a partir
        // do mês seguinte o mesmo salário sairia duas vezes, e ninguém confere duas linhas iguais
        // numa lista que deveria ter uma.
        using var banco = new FinanceiroBanco();
        using var db = banco.Novo(banco.GerenteId);
        var s = banco.Montar(db);
        var categoria = await banco.CategoriaAsync(db, ExpenseCategoryCodes.Payroll);
        var pedido = DoSalario(banco.TenantId, categoria, banco.MecanicoId, 2_800m, 5, new DateOnly(2027, 1, 5));

        var (primeira, _, _) = await s.ContasFixas.CriarAsync(pedido, default);
        var (segunda, geradas, erro) = await s.ContasFixas.CriarAsync(pedido, default);

        Assert.Null(erro);
        Assert.Equal(primeira!.Id, segunda!.Id);
        Assert.Empty(geradas);
        Assert.Equal(1, await db.PayableSchedules.IgnoreQueryFilters()
            .CountAsync(r => r.TenantId == banco.TenantId));
    }

    [Fact]
    public async Task Duas_pessoas_tem_duas_contas_fixas()
    {
        // A chave carrega o id da pessoa justamente para isto: a idempotência é por pessoa, não
        // por "existe algum salário".
        using var banco = new FinanceiroBanco();
        using var db = banco.Novo(banco.GerenteId);
        var s = banco.Montar(db);
        var categoria = await banco.CategoriaAsync(db, ExpenseCategoryCodes.Payroll);

        await s.ContasFixas.CriarAsync(
            DoSalario(banco.TenantId, categoria, banco.MecanicoId, 2_800m, 5, new DateOnly(2027, 1, 5)), default);
        await s.ContasFixas.CriarAsync(
            DoSalario(banco.TenantId, categoria, banco.GerenteId, 4_500m, 5, new DateOnly(2027, 1, 5)), default);

        Assert.Equal(2, await db.PayableSchedules.IgnoreQueryFilters()
            .CountAsync(r => r.TenantId == banco.TenantId));
    }

    [Fact]
    public async Task Encerrar_a_regra_libera_criar_outra_quando_a_pessoa_volta()
    {
        // Pessoa que sai e volta precisa poder ter salário de novo. A idempotência olha só para
        // regra VIVA; encerrada não bloqueia.
        using var banco = new FinanceiroBanco();
        using var db = banco.Novo(banco.GerenteId);
        var s = banco.Montar(db);
        var categoria = await banco.CategoriaAsync(db, ExpenseCategoryCodes.Payroll);
        var pedido = DoSalario(banco.TenantId, categoria, banco.MecanicoId, 2_800m, 5, new DateOnly(2027, 1, 5));

        var (primeira, _, _) = await s.ContasFixas.CriarAsync(pedido, default);
        await s.ContasFixas.EncerrarAsync(banco.TenantId, primeira!.Id, cancelarFuturas: true,
            DateOnly.FromDateTime(DateTime.UtcNow), banco.GerenteId, default);

        var (segunda, _, erro) = await s.ContasFixas.CriarAsync(pedido, default);

        Assert.Null(erro);
        Assert.NotEqual(primeira.Id, segunda!.Id);
    }

    [Fact]
    public async Task O_salario_do_dia_31_segue_a_mesma_regra_do_aluguel()
    {
        // Nada de caso especial para salário: a aritmética é a mesma, e é testada num lugar só.
        using var banco = new FinanceiroBanco();
        using var db = banco.Novo(banco.GerenteId);
        var s = banco.Montar(db);
        var categoria = await banco.CategoriaAsync(db, ExpenseCategoryCodes.Payroll);

        var (regra, _, _) = await s.ContasFixas.CriarAsync(
            DoSalario(banco.TenantId, categoria, banco.MecanicoId, 3_000m, 31, new DateOnly(2027, 1, 31)), default);

        Assert.Equal(new DateOnly(2027, 2, 28), regra!.DataDaOcorrencia(1));
        Assert.Equal(new DateOnly(2027, 3, 31), regra.DataDaOcorrencia(2));
    }
}
