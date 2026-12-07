namespace MareAuto.Infrastructure.Services.Reports;

/// <summary>
/// Valores conhecidos de <c>ScheduledReportRun.ReportKey</c> (DOMINIO §2.19; NOTIFICACOES §6).
///
/// Quatro chaves, dois donos diferentes: <see cref="ResumoDiario"/> e <see cref="ResumoSemanal"/>
/// são deste módulo; <see cref="AgendaDeHoje"/> é da <c>agenda</c> e <see cref="PatioParado"/> é do
/// <c>os</c>. Os dois últimos ainda guardam a última execução em memória (foi o que dava para fazer
/// antes desta tabela existir) — ficam declarados aqui para quem for adotá-los não inventar
/// <c>agenda_diaria</c> ou <c>os_paradas</c> e acabar com duas chaves para a mesma coisa.
/// </summary>
public static class ChavesDeRelatorio
{
    public const string ResumoDiario = "daily_owner";
    public const string ResumoSemanal = "weekly";

    /// <summary>Dono: módulo <c>agenda</c> (<c>DailyAgendaJob</c>).</summary>
    public const string AgendaDeHoje = "agenda_today";

    /// <summary>Dono: módulo <c>os</c> (<c>StaleOsJob</c>).</summary>
    public const string PatioParado = "yard_stale";

    public static readonly IReadOnlyList<string> Todas =
        [ResumoDiario, ResumoSemanal, AgendaDeHoje, PatioParado];

    /// <summary>Rótulo pt-BR para o histórico da tela de resumos (TELAS §3.24).</summary>
    public static string Rotulo(string chave) => chave switch
    {
        ResumoDiario => "Resumo do dia",
        ResumoSemanal => "Resumo da semana",
        AgendaDeHoje => "Agenda de hoje",
        PatioParado => "OS paradas",
        _ => chave,
    };
}
