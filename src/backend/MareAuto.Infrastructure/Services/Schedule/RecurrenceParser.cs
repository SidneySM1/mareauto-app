using MareAuto.Domain.Entities;

namespace MareAuto.Infrastructure.Services.Schedule;

/// <summary>
/// RRULE SIMPLES para bloqueios de agenda (DOMINIO §2.9: <c>FREQ=WEEKLY;BYDAY=SA</c>). Não é um
/// motor de iCalendar: suporta só o que a oficina usa de verdade — "todo sábado", "a cada 15 dias",
/// "dia 1º de cada mês" — e recusa o resto com mensagem em português, em vez de aceitar uma regra
/// que ninguém sabe o que faz.
///
/// Reconhece: <c>FREQ</c> (DAILY | WEEKLY | MONTHLY), <c>INTERVAL</c> (1–52), <c>BYDAY</c>
/// (MO,TU,WE,TH,FR,SA,SU), <c>BYMONTHDAY</c> (1–31), <c>COUNT</c> (1–520) e <c>UNTIL</c>
/// (<c>YYYYMMDD</c> ou <c>YYYYMMDDTHHMMSSZ</c>). Chaves desconhecidas são erro (digitou errado),
/// porque ignorar em silêncio deixaria a rampa "bloqueada para sempre" sem ninguém entender.
/// </summary>
public static class RecurrenceParser
{
    public const int MaximoDeOcorrencias = 520;

    public enum Frequencia { Diaria, Semanal, Mensal }

    /// <summary>Regra já validada. <see cref="DiasDaSemana"/> vazio = usa o dia da primeira ocorrência.</summary>
    public sealed record Regra(
        Frequencia Freq,
        int Intervalo,
        IReadOnlyList<DayOfWeek> DiasDaSemana,
        int? DiaDoMes,
        int? Contagem,
        DateOnly? Ate)
    {
        public string Normalizada()
        {
            var partes = new List<string> { $"FREQ={Rotulo(Freq)}" };
            if (Intervalo != 1) partes.Add($"INTERVAL={Intervalo}");
            if (DiasDaSemana.Count > 0) partes.Add("BYDAY=" + string.Join(",", DiasDaSemana.Select(Sigla)));
            if (DiaDoMes is { } dia) partes.Add($"BYMONTHDAY={dia}");
            if (Contagem is { } c) partes.Add($"COUNT={c}");
            if (Ate is { } ate) partes.Add($"UNTIL={ate:yyyyMMdd}");
            return string.Join(";", partes);
        }
    }

    private static string Rotulo(Frequencia f) => f switch
    {
        Frequencia.Diaria => "DAILY",
        Frequencia.Semanal => "WEEKLY",
        _ => "MONTHLY",
    };

    private static readonly Dictionary<string, DayOfWeek> Siglas = new(StringComparer.OrdinalIgnoreCase)
    {
        ["SU"] = DayOfWeek.Sunday,
        ["MO"] = DayOfWeek.Monday,
        ["TU"] = DayOfWeek.Tuesday,
        ["WE"] = DayOfWeek.Wednesday,
        ["TH"] = DayOfWeek.Thursday,
        ["FR"] = DayOfWeek.Friday,
        ["SA"] = DayOfWeek.Saturday,
    };

    private static string Sigla(DayOfWeek d) => Siglas.First(p => p.Value == d).Key;

    /// <summary>
    /// Interpreta a RRULE. Devolve <c>null</c> com <paramref name="erro"/> preenchido quando a regra
    /// não serve; devolve <c>null</c> com <paramref name="erro"/> nulo quando não há regra (bloqueio único).
    /// </summary>
    public static Regra? Analisar(string? rrule, out string? erro)
    {
        erro = null;
        if (string.IsNullOrWhiteSpace(rrule)) return null;

        var texto = rrule.Trim();
        // Aceita o prefixo "RRULE:" que alguns calendários colam junto.
        if (texto.StartsWith("RRULE:", StringComparison.OrdinalIgnoreCase)) texto = texto[6..];

        Frequencia? freq = null;
        var intervalo = 1;
        var dias = new List<DayOfWeek>();
        int? diaDoMes = null;
        int? contagem = null;
        DateOnly? ate = null;

        foreach (var parte in texto.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var igual = parte.IndexOf('=');
            if (igual <= 0)
            {
                erro = $"Não entendi o trecho \"{parte}\" da repetição. Use algo como FREQ=WEEKLY;BYDAY=SA.";
                return null;
            }

            var chave = parte[..igual].Trim().ToUpperInvariant();
            var valor = parte[(igual + 1)..].Trim();

            switch (chave)
            {
                case "FREQ":
                    freq = valor.ToUpperInvariant() switch
                    {
                        "DAILY" => Frequencia.Diaria,
                        "WEEKLY" => Frequencia.Semanal,
                        "MONTHLY" => Frequencia.Mensal,
                        _ => null,
                    };
                    if (freq is null)
                    {
                        erro = "A repetição aceita FREQ=DAILY, FREQ=WEEKLY ou FREQ=MONTHLY.";
                        return null;
                    }
                    break;

                case "INTERVAL":
                    if (!int.TryParse(valor, out intervalo) || intervalo is < 1 or > 52)
                    {
                        erro = "INTERVAL deve ser um número de 1 a 52.";
                        return null;
                    }
                    break;

                case "BYDAY":
                    foreach (var sigla in valor.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                    {
                        if (!Siglas.TryGetValue(sigla, out var dia))
                        {
                            erro = $"Dia \"{sigla}\" não existe em BYDAY. Use MO, TU, WE, TH, FR, SA ou SU.";
                            return null;
                        }
                        if (!dias.Contains(dia)) dias.Add(dia);
                    }
                    if (dias.Count == 0)
                    {
                        erro = "BYDAY está vazio. Escolha ao menos um dia (ex.: BYDAY=SA).";
                        return null;
                    }
                    break;

                case "BYMONTHDAY":
                    if (!int.TryParse(valor, out var d) || d is < 1 or > 31)
                    {
                        erro = "BYMONTHDAY deve ser um dia do mês de 1 a 31.";
                        return null;
                    }
                    diaDoMes = d;
                    break;

                case "COUNT":
                    if (!int.TryParse(valor, out var c) || c is < 1 or > MaximoDeOcorrencias)
                    {
                        erro = $"COUNT deve ser um número de 1 a {MaximoDeOcorrencias}.";
                        return null;
                    }
                    contagem = c;
                    break;

                case "UNTIL":
                    if (!TentarLerData(valor, out var limite))
                    {
                        erro = "UNTIL deve ser uma data no formato AAAAMMDD (ex.: UNTIL=20270131).";
                        return null;
                    }
                    ate = limite;
                    break;

                // WKST não muda nada neste subconjunto (semana sempre a partir da 1ª ocorrência).
                case "WKST":
                    break;

                default:
                    erro = $"A repetição não aceita \"{chave}\". Use FREQ, INTERVAL, BYDAY, BYMONTHDAY, COUNT ou UNTIL.";
                    return null;
            }
        }

        if (freq is null)
        {
            erro = "Falta FREQ na repetição (ex.: FREQ=WEEKLY;BYDAY=SA).";
            return null;
        }
        if (dias.Count > 0 && freq != Frequencia.Semanal)
        {
            erro = "BYDAY só vale com FREQ=WEEKLY.";
            return null;
        }
        if (diaDoMes is not null && freq != Frequencia.Mensal)
        {
            erro = "BYMONTHDAY só vale com FREQ=MONTHLY.";
            return null;
        }

        dias.Sort();
        return new Regra(freq.Value, intervalo, dias, diaDoMes, contagem, ate);
    }

    /// <summary>Valida sem precisar do resultado: usado no POST/PUT de bloqueio.</summary>
    public static bool Valida(string? rrule, out string? erro)
    {
        Analisar(rrule, out erro);
        return erro is null;
    }

    /// <summary>Uma ocorrência do bloqueio, em hora LOCAL da oficina.</summary>
    public sealed record Ocorrencia(DateTime Inicio, DateTime Fim)
    {
        public DateOnly Data => DateOnly.FromDateTime(Inicio);
    }

    /// <summary>
    /// Expande o bloqueio no intervalo [<paramref name="de"/>, <paramref name="ate"/>] (datas locais,
    /// inclusive). Sem recorrência devolve a ocorrência única quando ela toca o intervalo.
    ///
    /// <paramref name="inicioLocal"/> e <paramref name="fimLocal"/> já vêm no fuso da oficina (quem
    /// chama converte o UTC do banco), porque "todo sábado às 8h" é 8h no balcão — se a conta fosse
    /// em UTC, o horário andaria no horário de verão.
    /// </summary>
    public static IReadOnlyList<Ocorrencia> Expandir(
        DateTime inicioLocal, DateTime fimLocal, string? rrule, DateOnly de, DateOnly ate)
    {
        if (fimLocal <= inicioLocal) return [];

        var duracao = fimLocal - inicioLocal;
        var regra = Analisar(rrule, out var erro);

        // Regra inválida vale como bloqueio único: melhor mostrar o bloqueio de hoje do que sumir com ele.
        if (regra is null || erro is not null)
        {
            var toca = DateOnly.FromDateTime(fimLocal.AddTicks(-1)) >= de && DateOnly.FromDateTime(inicioLocal) <= ate;
            return toca ? [new Ocorrencia(inicioLocal, fimLocal)] : [];
        }

        var limite = regra.Ate;
        var resultado = new List<Ocorrencia>();
        var geradas = 0;
        var primeira = DateOnly.FromDateTime(inicioLocal);
        var hora = TimeOnly.FromDateTime(inicioLocal);

        foreach (var data in Datas(regra, primeira, ate))
        {
            if (limite is { } lim && data > lim) break;
            if (regra.Contagem is { } max && geradas >= max) break;
            geradas++;

            var ini = data.ToDateTime(hora);
            var fim = ini + duracao;
            // O bloqueio pode cruzar a meia-noite: entra se qualquer parte dele cair na janela.
            if (DateOnly.FromDateTime(fim.AddTicks(-1)) >= de && data <= ate)
                resultado.Add(new Ocorrencia(ini, fim));

            if (geradas >= MaximoDeOcorrencias) break;
        }

        return resultado;
    }

    /// <summary>Datas candidatas da regra, da primeira ocorrência até <paramref name="ate"/>.</summary>
    private static IEnumerable<DateOnly> Datas(Regra regra, DateOnly primeira, DateOnly ate)
    {
        switch (regra.Freq)
        {
            case Frequencia.Diaria:
                for (var d = primeira; d <= ate; d = d.AddDays(regra.Intervalo))
                    yield return d;
                break;

            case Frequencia.Semanal:
                // Sem BYDAY, repete no mesmo dia da semana da primeira ocorrência.
                IReadOnlyList<DayOfWeek> dias = regra.DiasDaSemana.Count > 0
                    ? regra.DiasDaSemana
                    : new[] { primeira.DayOfWeek };
                // Começa no domingo da semana da primeira ocorrência e anda de INTERVAL em INTERVAL semanas.
                var semana = primeira.AddDays(-(int)primeira.DayOfWeek);
                while (semana <= ate)
                {
                    foreach (var dia in dias.OrderBy(x => (int)x))
                    {
                        var data = semana.AddDays((int)dia);
                        if (data >= primeira && data <= ate) yield return data;
                    }
                    semana = semana.AddDays(7 * regra.Intervalo);
                }
                break;

            case Frequencia.Mensal:
                var diaDoMes = regra.DiaDoMes ?? primeira.Day;
                var mes = new DateOnly(primeira.Year, primeira.Month, 1);
                while (mes <= ate)
                {
                    // Dia 31 em fevereiro simplesmente não acontece (não empurra para março).
                    if (diaDoMes <= DateTime.DaysInMonth(mes.Year, mes.Month))
                    {
                        var data = new DateOnly(mes.Year, mes.Month, diaDoMes);
                        if (data >= primeira && data <= ate) yield return data;
                    }
                    mes = mes.AddMonths(regra.Intervalo);
                }
                break;
        }
    }

    private static bool TentarLerData(string valor, out DateOnly data)
    {
        data = default;
        var so = valor.Length >= 8 ? valor[..8] : valor;
        if (!DateOnly.TryParseExact(so, "yyyyMMdd", out data)) return false;
        return true;
    }
}
