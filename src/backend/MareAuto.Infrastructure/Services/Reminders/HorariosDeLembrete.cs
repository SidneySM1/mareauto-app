namespace MareAuto.Infrastructure.Services.Reminders;

/// <summary>
/// Conversões de fuso que todo job deste módulo faz (NOTIFICACOES §6: tudo no fuso do tenant).
///
/// O <c>SchedulerWorker</c> entrega <c>localNow</c> já no fuso da oficina, mas NÃO entrega o fuso —
/// e os jobs precisam gravar instantes em UTC (<c>Reminder.DueAt</c>) e consultar "o dia de hoje da
/// oficina". O deslocamento sai da diferença entre o <c>localNow</c> recebido e o UTC do momento,
/// arredondada ao minuto: é exatamente o offset vigente naquele instante, inclusive em fuso de
/// meia hora e com horário de verão, sem o job precisar carregar o <c>Tenant</c> só para isso.
/// </summary>
public static class HorariosDeLembrete
{
    /// <summary>Hora padrão do lote diário quando o horário é escolha deste módulo (recepção na mesa).</summary>
    public static readonly TimeOnly HorarioDoLote = new(9, 0);

    /// <summary>Hora do aniversário (NOTIFICACOES §3: "10:00 do aniversário").</summary>
    public static readonly TimeOnly HorarioDoAniversario = new(10, 0);

    /// <summary>
    /// Largura da janela de disparo de um lote diário. O tick do agendador é de 1 min e o
    /// <c>Interval</c> do job é de minutos; uma janela de 1 h garante que um atraso pontual (deploy,
    /// pico de carga) não faça a oficina perder o dia inteiro.
    /// </summary>
    public static readonly TimeSpan JanelaDoLote = TimeSpan.FromHours(1);

    /// <summary>Offset do tenant naquele instante, arredondado ao minuto.</summary>
    public static TimeSpan Deslocamento(DateTime localNow, DateTime agoraUtc) =>
        TimeSpan.FromMinutes(Math.Round((localNow - agoraUtc).TotalMinutes));

    /// <summary>Dia de hoje na oficina.</summary>
    public static DateOnly DiaLocal(DateTime localNow) => DateOnly.FromDateTime(localNow);

    /// <summary>Meia-noite de hoje da oficina, em UTC — base das consultas "já rodou hoje?".</summary>
    public static DateTime InicioDoDiaUtc(DateTime localNow, DateTime agoraUtc) =>
        DateTime.SpecifyKind(localNow.Date - Deslocamento(localNow, agoraUtc), DateTimeKind.Utc);

    /// <summary>Instante local → UTC, com o offset do próprio <paramref name="localNow"/>.</summary>
    public static DateTime ParaUtc(DateTime local, DateTime localNow, DateTime agoraUtc) =>
        DateTime.SpecifyKind(local - Deslocamento(localNow, agoraUtc), DateTimeKind.Utc);

    /// <summary>Dia local + hora → UTC.</summary>
    public static DateTime ParaUtc(DateOnly dia, TimeOnly hora, DateTime localNow, DateTime agoraUtc) =>
        ParaUtc(dia.ToDateTime(hora), localNow, agoraUtc);

    /// <summary>
    /// Estamos na janela de disparo do lote de hoje? Fora dela o job sai sem consultar nada —
    /// é o que mantém "lote pequeno diário" (NOTIFICACOES §0 item 4) em vez de um gotejar de
    /// mensagens durante o dia.
    /// </summary>
    public static bool NaJanelaDoLote(DateTime localNow, TimeOnly horario, TimeSpan? janela = null)
    {
        var agora = TimeOnly.FromDateTime(localNow);
        var fim = horario.Add(janela ?? JanelaDoLote);
        // A janela nunca cruza a meia-noite nos horários usados aqui (09:00 e 10:00); se cruzar,
        // compara pelos dois lados em vez de devolver falso o dia inteiro.
        return fim > horario ? agora >= horario && agora < fim : agora >= horario || agora < fim;
    }
}
