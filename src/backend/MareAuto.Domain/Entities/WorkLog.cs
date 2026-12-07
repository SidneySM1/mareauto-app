using MareAuto.Domain.Common;
using MareAuto.Domain.Enums;

namespace MareAuto.Domain.Entities;

/// <summary>
/// Apontamento de tempo do pátio (DOMINIO §2.8; EXE-02). Um registro por "sessão de trabalho": abre
/// com <see cref="StartedAt"/> e fecha com <see cref="EndedAt"/> + <see cref="Minutes"/>.
///
/// Três regras moram aqui e valem para todo o módulo:
/// <list type="number">
///   <item><b>O relógio é o do SERVIDOR</b> (RN-21). O cliente nunca manda <c>inicioEm</c>: o celular
///   do mecânico pode estar com a hora errada, e dois aparelhos diferentes dariam durações diferentes
///   para o mesmo serviço. Só o apontamento manual informa início e fim, e aí é lançamento declarado
///   (<see cref="WorkLogSource.Manual"/>), auditado e com <see cref="Notes"/> obrigatório.</item>
///   <item><b>Um aberto por usuário</b> (RN-21): abrir outro FECHA o anterior com
///   <see cref="PauseReason.OtherJob"/>. O documento pede índice único parcial
///   (<c>UX(TenantId, UserId) WHERE EndedAt IS NULL</c>), que o SQLite dos testes não tem — então a
///   garantia é do <c>WorkLogService</c> e o índice entra na migration (ver notas do integrador).</item>
///   <item><b>Vínculo opcional ao item</b>: <see cref="QuoteItemId"/> nulo = apontamento da OS inteira
///   (diagnóstico, por exemplo). Guid solto, sem navegação: <c>QuoteItem</c> é do módulo
///   <c>orcamento</c> e cada módulo precisa compilar isolado (PLANO §3).</item>
/// </list>
/// </summary>
public class WorkLog : TenantEntity
{
    public Guid ServiceOrderId { get; set; }

    /// <summary>Item do orçamento (<c>quote_items.id</c>); nulo = apontamento da OS inteira.</summary>
    public Guid? QuoteItemId { get; set; }

    /// <summary>Quem apontou (<c>app_users.id</c>) — mecânico ou auxiliar.</summary>
    public Guid UserId { get; set; }

    public WorkLogType Type { get; set; } = WorkLogType.Work;

    public DateTime StartedAt { get; set; } = DateTime.UtcNow;

    public DateTime? EndedAt { get; set; }

    /// <summary>Minutos calculados no fechamento (arredondados para cima, mínimo 1 quando houve trabalho).</summary>
    public int Minutes { get; set; }

    public WorkLogSource Source { get; set; } = WorkLogSource.Timer;

    /// <summary>Motivo do encerramento; nulo quando o apontamento terminou porque o serviço acabou.</summary>
    public PauseReason? PauseReason { get; set; }

    public string? Notes { get; set; }

    /// <summary>Cronômetro rodando.</summary>
    public bool EstaAberto => EndedAt is null;

    /// <summary>
    /// Minutos decorridos até <paramref name="agoraUtc"/> — é o que o front mostra no
    /// <c>Stopwatch</c> enquanto o apontamento está aberto, e o que <see cref="Fechar"/> grava.
    /// Nunca negativo (relógio do servidor ajustado para trás não vira tempo negativo).
    /// </summary>
    public int MinutosDecorridos(DateTime agoraUtc)
    {
        var fim = EndedAt ?? agoraUtc;
        var minutos = (fim - StartedAt).TotalMinutes;
        return minutos <= 0 ? 0 : (int)Math.Ceiling(minutos);
    }

    /// <summary>Fecha o apontamento com o relógio do servidor. Idempotente: já fechado não muda.</summary>
    public void Fechar(DateTime agoraUtc, PauseReason? motivo = null, string? nota = null)
    {
        if (EndedAt is not null) return;
        EndedAt = agoraUtc < StartedAt ? StartedAt : agoraUtc;
        Minutes = MinutosDecorridos(agoraUtc);
        PauseReason = motivo;
        if (!string.IsNullOrWhiteSpace(nota)) Notes = nota;
    }
}
