using MareAuto.Domain.Common;

namespace MareAuto.Domain.Entities;

/// <summary>
/// Marca de que um resumo agendado JÁ FOI ENVIADO neste dia (DOMINIO §2.19; REL-03; NOTIFICACOES §6).
///
/// Existe por um motivo só, e é o mesmo motivo do <c>Reminder.DedupeKey</c>: o
/// <c>SchedulerWorker</c> guarda a última execução em MEMÓRIA, então reiniciar a API às 19:05
/// mandaria o resumo do dia de novo — e resumo repetido no grupo do WhatsApp da oficina é o tipo de
/// erro que faz o dono desligar a notificação inteira. O índice único
/// <c>UX(TenantId, ReportKey, RunDate)</c> é o banco garantindo "uma vez por dia", não o código.
///
/// A tabela guarda também o <see cref="SummaryJson"/> do que foi dito: a tela
/// <c>/relatorios/resumos</c> (P2) mostra o histórico, e quando o dono pergunta "o que o sistema me
/// mandou na segunda?" a resposta existe sem depender da fila do WhatsApp.
///
/// <see cref="ReportKey"/> é string e não enum porque as chaves pertencem a MÓDULOS DIFERENTES
/// (<c>daily_owner</c> e <c>weekly</c> são de <c>relatorios</c>; <c>agenda_today</c> é da
/// <c>agenda</c>; <c>yard_stale</c> é de <c>os</c>) — um enum no Domain faria cada módulo novo
/// precisar editar um arquivo compartilhado. Valores conhecidos em
/// <c>Infrastructure/Services/Reports/ChavesDeRelatorio.cs</c>.
/// </summary>
public class ScheduledReportRun : TenantEntity
{
    /// <summary><c>daily_owner</c>, <c>weekly</c>, <c>agenda_today</c>, <c>yard_stale</c>.</summary>
    public string ReportKey { get; set; } = string.Empty;

    /// <summary>
    /// Dia LOCAL da oficina a que o resumo se refere (<c>DateOnly</c>, não instante): o que não pode
    /// repetir é "o resumo do dia 06/12", e o dia de uma oficina em Manaus não é o mesmo UTC.
    /// </summary>
    public DateOnly RunDate { get; set; }

    /// <summary>Quando saiu, em UTC.</summary>
    public DateTime SentAt { get; set; } = DateTime.UtcNow;

    /// <summary>
    /// Para onde foi, em texto curto para a tela: "Grupo da oficina + 2 no sino", "Dono, Gerente".
    /// Não guarda telefone (a fila do outbox já tem, e aqui seria dado pessoal sem necessidade).
    /// </summary>
    public string Destination { get; set; } = string.Empty;

    /// <summary>As variáveis <c>{{resumo.*}}</c> que foram para o template, como JSON.</summary>
    public string SummaryJson { get; set; } = "{}";

    /// <summary>Tamanho da coluna <see cref="ReportKey"/> (DOMINIO §2.19).</summary>
    public const int TamanhoDaChave = 30;

    /// <summary>Tamanho da coluna <see cref="Destination"/> (DOMINIO §2.19).</summary>
    public const int TamanhoDoDestino = 160;
}
