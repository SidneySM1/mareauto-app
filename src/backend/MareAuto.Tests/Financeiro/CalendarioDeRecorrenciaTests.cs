using MareAuto.Domain.Common;
using MareAuto.Domain.Enums;

namespace MareAuto.Tests.Financeiro;

/// <summary>
/// O ALUGUEL DO DIA 31, e por que ele não pode andar para trás.
///
/// <para>
/// Uma conta fixa calculada de forma ingênua — pegar a última data gerada e somar um mês — produz
/// <c>31/01 → 28/02 → 28/03</c>. A partir daí o aluguel é todo dia 28, para sempre, e ninguém
/// percebe: o defeito nasce em janeiro e só aparece em março, quando o boleto do dia 31 chega e a
/// conta do sistema diz outra coisa.
/// </para>
///
/// <para>
/// Por isso <see cref="CalendarioDeRecorrencia.DataDaOcorrencia"/> recebe o ÍNDICE e não uma data
/// anterior: não existe caminho que encadeie. Estes testes são a trava dessa decisão — o resto do
/// motor pode ser reescrito desde que eles continuem verdes.
/// </para>
/// </summary>
public sealed class CalendarioDeRecorrenciaTests
{
    private static DateOnly D(int ano, int mes, int dia) => new(ano, mes, dia);

    private static DateOnly Ocorrencia(DateOnly ancora, int n, int dia,
        RecurrenceFrequency freq = RecurrenceFrequency.Monthly, int intervalo = 1,
        bool ultimoDia = false, DueDateAdjustment ajuste = DueDateAdjustment.KeepDay) =>
        CalendarioDeRecorrencia.DataDaOcorrencia(ancora, freq, intervalo, n, dia, ultimoDia, ajuste);

    [Fact]
    public void Mensal_no_dia_31_cai_no_28_em_fevereiro_e_VOLTA_ao_31_em_marco()
    {
        // ESTE É O TESTE QUE IMPORTA. A terceira data é a que separa o certo do errado:
        // encadeando daria 28/03, e o aluguel migraria para o dia 28 em definitivo.
        var ancora = D(2027, 1, 31);

        Assert.Equal(D(2027, 1, 31), Ocorrencia(ancora, 0, 31));
        Assert.Equal(D(2027, 2, 28), Ocorrencia(ancora, 1, 31));
        Assert.Equal(D(2027, 3, 31), Ocorrencia(ancora, 2, 31));
        Assert.Equal(D(2027, 4, 30), Ocorrencia(ancora, 3, 31));
        Assert.Equal(D(2027, 5, 31), Ocorrencia(ancora, 4, 31));
    }

    [Fact]
    public void Em_ano_bissexto_fevereiro_recebe_o_dia_29()
    {
        var ancora = D(2028, 1, 31);

        Assert.Equal(D(2028, 2, 29), Ocorrencia(ancora, 1, 31));
        Assert.Equal(D(2028, 3, 31), Ocorrencia(ancora, 2, 31));
    }

    [Fact]
    public void Ultimo_dia_do_mes_NAO_e_a_mesma_coisa_que_dia_31()
    {
        // Quem escolhe "todo último dia" quer 30 em abril e 28 em fevereiro de propósito; quem
        // escolhe dia 31 quer o 31 de volta assim que o mês comportar. São intenções diferentes.
        var ancora = D(2027, 1, 31);

        Assert.Equal(D(2027, 4, 30), Ocorrencia(ancora, 3, 31, ultimoDia: true));
        Assert.Equal(D(2027, 2, 28), Ocorrencia(ancora, 1, 15, ultimoDia: true));
    }

    [Fact]
    public void O_dia_do_mes_e_independente_da_ancora()
    {
        // "Mudou o aluguel para o dia 5" não pode exigir recriar a regra nem reescrever o passado:
        // a âncora segura a contagem de meses, o dia do mês diz onde cai.
        var ancora = D(2027, 1, 31);

        Assert.Equal(D(2027, 3, 5), Ocorrencia(ancora, 2, 5));
    }

    [Theory]
    [InlineData(RecurrenceFrequency.Weekly, 1, 7)]
    [InlineData(RecurrenceFrequency.Weekly, 2, 14)]
    [InlineData(RecurrenceFrequency.Biweekly, 1, 14)]
    public void Semanal_e_quinzenal_somam_dias_e_atravessam_o_mes(
        RecurrenceFrequency freq, int intervalo, int diasPorCiclo)
    {
        // 25/02/2027 + 7 dias cai em março: contagem de dias não tem "dia do mês" para escorregar.
        var ancora = D(2027, 2, 25);

        Assert.Equal(ancora.AddDays(diasPorCiclo), Ocorrencia(ancora, 1, 25, freq, intervalo));
        Assert.Equal(ancora.AddDays(diasPorCiclo * 3), Ocorrencia(ancora, 3, 25, freq, intervalo));
    }

    [Theory]
    [InlineData(RecurrenceFrequency.Monthly, 2, 4)]     // a cada 2 meses
    [InlineData(RecurrenceFrequency.Quarterly, 1, 6)]   // trimestral
    [InlineData(RecurrenceFrequency.Semiannual, 1, 12)] // semestral
    [InlineData(RecurrenceFrequency.Annual, 1, 24)]     // anual
    public void O_intervalo_multiplica_o_ciclo(RecurrenceFrequency freq, int intervalo, int mesesNaSegunda)
    {
        var ancora = D(2027, 1, 10);

        Assert.Equal(ancora.AddMonths(mesesNaSegunda), Ocorrencia(ancora, 2, 10, freq, intervalo));
    }

    [Fact]
    public void Sabado_antecipa_para_sexta_e_domingo_adia_para_segunda()
    {
        var sabado = D(2027, 1, 30);
        var domingo = D(2027, 1, 31);

        Assert.Equal(DayOfWeek.Saturday, sabado.DayOfWeek);
        Assert.Equal(DayOfWeek.Sunday, domingo.DayOfWeek);

        Assert.Equal(D(2027, 1, 29), CalendarioDeRecorrencia.AjustarFimDeSemana(sabado, DueDateAdjustment.PreviousBusinessDay));
        Assert.Equal(D(2027, 2, 1), CalendarioDeRecorrencia.AjustarFimDeSemana(domingo, DueDateAdjustment.NextBusinessDay));
        Assert.Equal(D(2027, 1, 29), CalendarioDeRecorrencia.AjustarFimDeSemana(domingo, DueDateAdjustment.PreviousBusinessDay));
        Assert.Equal(D(2027, 2, 1), CalendarioDeRecorrencia.AjustarFimDeSemana(sabado, DueDateAdjustment.NextBusinessDay));
    }

    [Fact]
    public void Manter_a_data_e_o_padrao_e_nao_mexe_em_nada()
    {
        // É o certo para boleto: título que vence em dia sem expediente é pago no seguinte sem multa.
        var sabado = D(2027, 1, 30);

        Assert.Equal(sabado, CalendarioDeRecorrencia.AjustarFimDeSemana(sabado, DueDateAdjustment.KeepDay));
    }

    [Fact]
    public void Dia_util_nao_e_tocado_por_nenhuma_regra()
    {
        var quarta = D(2027, 1, 27);

        foreach (var regra in Enum.GetValues<DueDateAdjustment>())
            Assert.Equal(quarta, CalendarioDeRecorrencia.AjustarFimDeSemana(quarta, regra));
    }

    [Fact]
    public void O_deslocamento_de_fim_de_semana_NAO_arrasta_a_proxima_ocorrencia()
    {
        // O SEGUNDO defeito silencioso: se a data deslocada virasse a âncora, cada fim de semana
        // empurraria a série um ou dois dias, e em um ano o aluguel do dia 10 estaria no dia 16.
        var ancora = D(2027, 1, 10);

        var primeira = Ocorrencia(ancora, 0, 10, ajuste: DueDateAdjustment.NextBusinessDay);
        var segunda = Ocorrencia(ancora, 1, 10, ajuste: DueDateAdjustment.NextBusinessDay);

        // 10/01/2027 é domingo: a primeira vai para 11.
        Assert.Equal(D(2027, 1, 11), primeira);
        // E a de fevereiro continua no dia 10 (quarta), não no 11.
        Assert.Equal(D(2027, 2, 10), segunda);
    }

    [Fact]
    public void O_intervalo_fora_da_faixa_e_contido_em_vez_de_explodir()
    {
        // Intervalo 0 vindo de um payload mal preenchido não pode gerar a mesma data para sempre
        // (laço infinito no motor); acima do teto é erro de digitação, não intenção.
        var ancora = D(2027, 1, 10);

        Assert.Equal(D(2027, 2, 10), Ocorrencia(ancora, 1, 10, intervalo: 0));
        Assert.Equal(ancora.AddMonths(CalendarioDeRecorrencia.MaxIntervalo),
            Ocorrencia(ancora, 1, 10, intervalo: 99));
    }

    [Fact]
    public void Indice_negativo_e_recusado_em_vez_de_produzir_data_para_tras()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => Ocorrencia(D(2027, 1, 10), -1, 10));
    }
}
