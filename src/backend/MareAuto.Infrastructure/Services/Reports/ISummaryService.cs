namespace MareAuto.Infrastructure.Services.Reports;

/// <summary>O que aconteceu com uma tentativa de enviar resumo (API §20 <c>/resumos/enviar-agora</c>).</summary>
/// <param name="Enviado">Falso quando a regra está desligada, já saiu hoje, ou não havia nada a dizer.</param>
/// <param name="Motivo">Frase em português para o toast da tela — nunca um código seco.</param>
public sealed record ResultadoDeResumo(
    bool Enviado,
    string Motivo,
    DateOnly Dia,
    IReadOnlyDictionary<string, object?> Variaveis)
{
    public static ResultadoDeResumo Nao(string motivo, DateOnly dia) =>
        new(false, motivo, dia, new Dictionary<string, object?>());
}

/// <summary>Uma linha do histórico de <c>ScheduledReportRun</c> (TELAS §3.24, sub-rota de resumos).</summary>
public sealed record ResumoEnviado(
    Guid Id,
    string Chave,
    string Rotulo,
    DateOnly Dia,
    DateTime EnviadoEm,
    string Destino,
    string ResumoJson);

/// <summary>
/// Resumos agendados (REL-03, P2; NOTIFICACOES §6). Dois textos, duas horas, uma tabela de
/// idempotência — ver <c>ScheduledReportRun</c>.
/// </summary>
public interface ISummaryService
{
    /// <summary>
    /// Resumo do dia. <paramref name="manual"/> (botão "Enviar agora") reenvia mesmo que já tenha
    /// saído, ignorando o dedupe do despachante: quem clica está pedindo de novo de propósito.
    /// </summary>
    Task<ResultadoDeResumo> EnviarDiarioAsync(Guid tenantId, DateOnly dia, bool manual, CancellationToken ct);

    /// <summary>Resumo da semana que terminou no domingo anterior a <paramref name="dia"/>.</summary>
    Task<ResultadoDeResumo> EnviarSemanalAsync(Guid tenantId, DateOnly dia, bool manual, CancellationToken ct);

    Task<IReadOnlyList<ResumoEnviado>> HistoricoAsync(Guid tenantId, int limite, CancellationToken ct);
}
