using MareAuto.Infrastructure.Services.Schedule;

namespace MareAuto.Tests.Agenda;

/// <summary>
/// RRULE simples dos bloqueios (DOMINIO §2.9). O que importa aqui: "todo sábado" bloqueia só os
/// sábados, regra mal digitada não vira bloqueio eterno em silêncio, e a expansão respeita COUNT e
/// UNTIL.
/// </summary>
public class RecurrenceParserTests
{
    [Fact]
    public void Semanal_com_byday_aceita_e_normaliza()
    {
        var regra = RecurrenceParser.Analisar("FREQ=WEEKLY;BYDAY=SA", out var erro);

        Assert.Null(erro);
        Assert.NotNull(regra);
        Assert.Equal(RecurrenceParser.Frequencia.Semanal, regra!.Freq);
        Assert.Equal([DayOfWeek.Saturday], regra.DiasDaSemana);
        Assert.Equal("FREQ=WEEKLY;BYDAY=SA", regra.Normalizada());
    }

    [Fact]
    public void Aceita_prefixo_rrule_e_intervalo()
    {
        var regra = RecurrenceParser.Analisar("RRULE:FREQ=WEEKLY;INTERVAL=2;BYDAY=MO,WE", out var erro);

        Assert.Null(erro);
        Assert.Equal(2, regra!.Intervalo);
        Assert.Equal([DayOfWeek.Monday, DayOfWeek.Wednesday], regra.DiasDaSemana);
    }

    [Fact]
    public void Sem_regra_nao_e_erro()
    {
        Assert.Null(RecurrenceParser.Analisar(null, out var erro));
        Assert.Null(erro);
        Assert.True(RecurrenceParser.Valida("   ", out _));
    }

    [Theory]
    [InlineData("FREQ=HOURLY")]                   // frequência fora do subconjunto
    [InlineData("BYDAY=SA")]                      // sem FREQ
    [InlineData("FREQ=WEEKLY;BYDAY=XX")]          // dia inexistente
    [InlineData("FREQ=DAILY;BYDAY=SA")]           // BYDAY só com WEEKLY
    [InlineData("FREQ=WEEKLY;BYMONTHDAY=5")]      // BYMONTHDAY só com MONTHLY
    [InlineData("FREQ=WEEKLY;INTERVAL=0")]
    [InlineData("FREQ=WEEKLY;BYSETPOS=1")]        // chave não suportada
    [InlineData("FREQ=WEEKLY;UNTIL=amanha")]
    public void Regra_invalida_explica_em_portugues(string rrule)
    {
        var regra = RecurrenceParser.Analisar(rrule, out var erro);

        Assert.Null(regra);
        Assert.False(string.IsNullOrWhiteSpace(erro));
        Assert.False(RecurrenceParser.Valida(rrule, out _));
    }

    [Fact]
    public void Expande_todo_sabado_do_mes()
    {
        // Primeira ocorrência: sábado 02/01/2027, 08:00–12:00.
        var inicio = new DateTime(2027, 1, 2, 8, 0, 0);
        var fim = new DateTime(2027, 1, 2, 12, 0, 0);

        var ocorrencias = RecurrenceParser.Expandir(
            inicio, fim, "FREQ=WEEKLY;BYDAY=SA", new DateOnly(2027, 1, 1), new DateOnly(2027, 1, 31));

        Assert.Equal(5, ocorrencias.Count); // 02, 09, 16, 23 e 30 de janeiro
        Assert.All(ocorrencias, o => Assert.Equal(DayOfWeek.Saturday, o.Inicio.DayOfWeek));
        Assert.All(ocorrencias, o => Assert.Equal(new TimeOnly(8, 0), TimeOnly.FromDateTime(o.Inicio)));
        Assert.All(ocorrencias, o => Assert.Equal(TimeSpan.FromHours(4), o.Fim - o.Inicio));
    }

    [Fact]
    public void Intervalo_de_duas_semanas_pula_uma()
    {
        var inicio = new DateTime(2027, 1, 4, 8, 0, 0); // segunda
        var fim = inicio.AddHours(2);

        var ocorrencias = RecurrenceParser.Expandir(
            inicio, fim, "FREQ=WEEKLY;INTERVAL=2;BYDAY=MO", new DateOnly(2027, 1, 1), new DateOnly(2027, 2, 28));

        Assert.Equal(
            [new DateOnly(2027, 1, 4), new DateOnly(2027, 1, 18), new DateOnly(2027, 2, 1), new DateOnly(2027, 2, 15)],
            ocorrencias.Select(o => o.Data).ToArray());
    }

    [Fact]
    public void Count_e_until_limitam_a_serie()
    {
        var inicio = new DateTime(2027, 3, 1, 9, 0, 0);
        var fim = inicio.AddHours(1);

        var porCount = RecurrenceParser.Expandir(
            inicio, fim, "FREQ=DAILY;COUNT=3", new DateOnly(2027, 3, 1), new DateOnly(2027, 3, 31));
        Assert.Equal(3, porCount.Count);

        var porUntil = RecurrenceParser.Expandir(
            inicio, fim, "FREQ=DAILY;UNTIL=20270305", new DateOnly(2027, 3, 1), new DateOnly(2027, 3, 31));
        Assert.Equal(5, porUntil.Count);
        Assert.Equal(new DateOnly(2027, 3, 5), porUntil[^1].Data);
    }

    [Fact]
    public void Mensal_pula_mes_sem_o_dia()
    {
        // Dia 31: fevereiro e abril simplesmente não acontecem (não empurra para o dia 1º).
        var inicio = new DateTime(2027, 1, 31, 8, 0, 0);
        var fim = inicio.AddHours(1);

        var ocorrencias = RecurrenceParser.Expandir(
            inicio, fim, "FREQ=MONTHLY;BYMONTHDAY=31", new DateOnly(2027, 1, 1), new DateOnly(2027, 4, 30));

        Assert.Equal([new DateOnly(2027, 1, 31), new DateOnly(2027, 3, 31)], ocorrencias.Select(o => o.Data).ToArray());
    }

    [Fact]
    public void Sem_recorrencia_devolve_so_a_ocorrencia_que_toca_o_periodo()
    {
        var inicio = new DateTime(2027, 5, 10, 8, 0, 0);
        var fim = inicio.AddHours(3);

        Assert.Single(RecurrenceParser.Expandir(inicio, fim, null, new DateOnly(2027, 5, 10), new DateOnly(2027, 5, 10)));
        Assert.Empty(RecurrenceParser.Expandir(inicio, fim, null, new DateOnly(2027, 5, 11), new DateOnly(2027, 5, 20)));
    }

    [Fact]
    public void Regra_invalida_na_expansao_vale_como_bloqueio_unico()
    {
        // Preferimos mostrar o bloqueio de hoje a sumir com ele por causa de uma regra mal digitada.
        var inicio = new DateTime(2027, 6, 1, 8, 0, 0);
        var fim = inicio.AddHours(1);

        var ocorrencias = RecurrenceParser.Expandir(
            inicio, fim, "FREQ=NADA", new DateOnly(2027, 6, 1), new DateOnly(2027, 6, 30));

        Assert.Single(ocorrencias);
        Assert.Equal(new DateOnly(2027, 6, 1), ocorrencias[0].Data);
    }
}
