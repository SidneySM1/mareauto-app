using MareAuto.Domain.Common;

namespace MareAuto.Domain.Entities;

/// <summary>
/// Uma linha por mudança de nível de alguém da equipe (NIVEIS §3.1 e §3.4: "mudança de nível é
/// sempre auditada"). Nunca se apaga nem se corrige: subiu e caiu no mesmo mês são duas linhas.
///
/// <para>
/// <see cref="Reason"/> é TEXTO, e não o id de um requisito, porque a régua muda com o tempo: a
/// oficina reescreve o requisito do "Mecânico II" em março e, se o histórico guardasse só a
/// referência, a promoção de janeiro passaria a "explicar-se" por uma regra que não existia. O texto
/// é gerado pelo <c>RegrasDeNivel.Descrever</c> na promoção automática e digitado pelo gerente na
/// mudança manual (onde o motivo é obrigatório).
/// </para>
///
/// <para>
/// <see cref="ActorName"/> é desnormalizado pelo mesmo motivo de <c>ServiceOrderStatusHistory</c>: a
/// linha do tempo não pode depender de o usuário que agiu ainda existir.
/// </para>
/// </summary>
public class TeamLevelHistory : TenantEntity
{
    /// <summary>De quem é o histórico (<c>app_users.id</c>).</summary>
    public Guid UserId { get; set; }

    /// <summary>Degrau anterior; nulo na primeira classificação da pessoa.</summary>
    public Guid? FromLevelId { get; set; }

    public Guid ToLevelId { get; set; }

    /// <summary>Por que mudou, em português.</summary>
    public string Reason { get; set; } = string.Empty;

    /// <summary>Verdadeiro na subida feita pelo cálculo; falso quando foi uma pessoa.</summary>
    public bool Automatic { get; set; }

    /// <summary>Quem aplicou; nulo quando foi o cálculo (<see cref="Automatic"/> verdadeiro).</summary>
    public Guid? ActorId { get; set; }

    /// <summary>Nome de quem aplicou, desnormalizado ("Sistema" no cálculo automático).</summary>
    public string ActorName { get; set; } = string.Empty;

    public DateTime ChangedAt { get; set; } = DateTime.UtcNow;

    /// <summary>
    /// Subiu de degrau? Preenchido pelo serviço, que conhece as ordens dos dois degraus. Guardado em
    /// vez de derivado porque o degrau pode ser apagado depois, e aí não haveria mais com o que
    /// comparar — a linha do histórico precisa continuar sabendo se aquilo foi subida ou queda.
    /// </summary>
    public bool IsPromotion { get; set; }
}
