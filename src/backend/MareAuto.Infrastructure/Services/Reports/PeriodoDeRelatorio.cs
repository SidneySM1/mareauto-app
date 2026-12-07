using System.Globalization;
using MareAuto.Infrastructure.Services.Common;

namespace MareAuto.Infrastructure.Services.Reports;

/// <summary>Agrupamento do eixo do tempo (API §20: <c>agrupar=dia|semana|mes</c>).</summary>
public enum AgrupamentoDeRelatorio
{
    Dia,
    Semana,
    Mes,
}

/// <summary>
/// Janela de datas de um relatório, resolvida UMA vez e usada por todos: <c>de</c>/<c>ate</c> são
/// dias LOCAIS da oficina (é o que o dono digita e o que ele espera ver somado), e
/// <see cref="InicioUtc"/>/<see cref="FimUtc"/> são os instantes UTC correspondentes, que é o que
/// está gravado nas colunas.
///
/// O erro que esta classe existe para evitar: comparar <c>DeliveredAt</c> (UTC) com
/// <c>DateTime.Today</c> (local da máquina). Numa oficina em Manaus, "hoje" acaba às 03:00 UTC do
/// dia seguinte; somar o dia errado em dinheiro é a diferença entre o relatório fechar e não fechar.
///
/// <see cref="FimUtc"/> é EXCLUSIVO (início do dia seguinte): comparação com <c>&lt;</c> pega o dia
/// inteiro sem depender de precisão de milissegundo.
/// </summary>
public sealed record PeriodoDeRelatorio(DateOnly De, DateOnly Ate, AgrupamentoDeRelatorio Agrupamento, TimeZoneInfo Fuso)
{
    /// <summary>Período padrão quando a tela não manda nada: os últimos 30 dias, hoje incluído.</summary>
    public const int DiasPadrao = 30;

    /// <summary>
    /// Teto de dias de uma consulta. Existe porque as agregações deste módulo são feitas em
    /// MEMÓRIA de propósito (ver <c>ReportsService</c>): dois anos de OS de uma oficina cabem com
    /// folga, dez anos de uma rede não cabem, e o limite é melhor que um timeout.
    /// </summary>
    public const int DiasMaximos = 366 * 2;

    public DateTime InicioUtc => FusoHorario.ParaUtc(De.ToDateTime(TimeOnly.MinValue), Fuso.Id);

    /// <summary>Exclusivo: 00:00 do dia seguinte ao <see cref="Ate"/>, em UTC.</summary>
    public DateTime FimUtc => FusoHorario.ParaUtc(Ate.AddDays(1).ToDateTime(TimeOnly.MinValue), Fuso.Id);

    public int Dias => Ate.DayNumber - De.DayNumber + 1;

    /// <summary>O instante UTC cai dentro da janela?</summary>
    public bool Contem(DateTime utc) => utc >= InicioUtc && utc < FimUtc;

    /// <summary>Dia local da oficina de um instante UTC — a chave de agrupamento de tudo aqui.</summary>
    public DateOnly DiaLocal(DateTime utc) =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), Fuso));

    /// <summary>Período imediatamente anterior, do mesmo tamanho (o "vs semana anterior" do resumo).</summary>
    public PeriodoDeRelatorio Anterior()
    {
        var dias = Dias;
        return this with { De = De.AddDays(-dias), Ate = Ate.AddDays(-dias) };
    }

    /// <summary>
    /// Rótulo do balde a que um dia pertence, já em pt-BR e ORDENÁVEL como texto quando possível.
    /// Semana usa a segunda-feira ("semana de 01/12"), porque é assim que oficina conta semana.
    /// </summary>
    public (string Chave, string Rotulo) Balde(DateOnly dia) => Agrupamento switch
    {
        AgrupamentoDeRelatorio.Mes => (dia.ToString("yyyy-MM", CultureInfo.InvariantCulture),
            dia.ToString("MM/yyyy", CultureInfo.InvariantCulture)),
        AgrupamentoDeRelatorio.Semana => Semana(dia),
        _ => (dia.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            dia.ToString("dd/MM", CultureInfo.InvariantCulture)),
    };

    private static (string, string) Semana(DateOnly dia)
    {
        var segunda = dia.AddDays(-((int)dia.DayOfWeek + 6) % 7);
        return (segunda.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            "semana de " + segunda.ToString("dd/MM", CultureInfo.InvariantCulture));
    }

    /// <summary>Todos os baldes do período, inclusive os vazios — gráfico com buraco mente sobre a tendência.</summary>
    public IReadOnlyList<(string Chave, string Rotulo)> Baldes()
    {
        var baldes = new List<(string, string)>();
        var vistos = new HashSet<string>(StringComparer.Ordinal);
        for (var dia = De; dia <= Ate; dia = dia.AddDays(1))
        {
            var (chave, rotulo) = Balde(dia);
            if (vistos.Add(chave)) baldes.Add((chave, rotulo));
        }
        return baldes;
    }

    /// <summary>
    /// Lê <c>de</c>, <c>ate</c> e <c>agrupar</c> do que a tela mandou (tudo opcional) com o fuso da
    /// oficina. Datas invertidas são trocadas, período maior que <see cref="DiasMaximos"/> é cortado
    /// pelo fim, e <c>ate</c> no futuro continua valendo (o dono pode pedir "até o fim do mês").
    /// </summary>
    public static PeriodoDeRelatorio Ler(string? de, string? ate, string? agrupar, string? timezone)
    {
        var fuso = FusoHorario.Obter(timezone);
        var hoje = DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, fuso));

        var fim = Dia(ate) ?? hoje;
        var inicio = Dia(de) ?? fim.AddDays(-(DiasPadrao - 1));
        if (inicio > fim) (inicio, fim) = (fim, inicio);
        if (fim.DayNumber - inicio.DayNumber + 1 > DiasMaximos) inicio = fim.AddDays(-(DiasMaximos - 1));

        return new PeriodoDeRelatorio(inicio, fim, LerAgrupamento(agrupar), fuso);
    }

    private static DateOnly? Dia(string? texto) =>
        DateOnly.TryParse(texto, CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : null;

    private static AgrupamentoDeRelatorio LerAgrupamento(string? texto) => texto?.Trim().ToLowerInvariant() switch
    {
        "semana" => AgrupamentoDeRelatorio.Semana,
        "mes" or "mês" => AgrupamentoDeRelatorio.Mes,
        _ => AgrupamentoDeRelatorio.Dia,
    };

    /// <summary>"01/12/2026 a 06/12/2026" — cabeçalho de relatório e nome de arquivo CSV.</summary>
    public string Rotulo() =>
        $"{De.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture)} a {Ate.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture)}";
}
