using MareAuto.Domain.Common;
using MareAuto.Domain.Enums;

namespace MareAuto.Domain.Entities;

/// <summary>
/// Categoria de despesa (FIN-05). É ENTIDADE e não enum, pelo mesmo motivo de
/// <see cref="MaintenanceType"/>: a oficina renomeia e acrescenta — "Contador", "Descarte de
/// resíduos", "Tarifa da maquininha" — e com enum cada desejo desses viraria migration e deploy.
///
/// <para>
/// <see cref="Code"/> é estável e é por ele que o código referencia (as contas automáticas
/// procuram <c>Parts</c> e <c>Commissions</c>); <see cref="Name"/> é o que a oficina edita. O seed
/// cria só o que falta e NUNCA sobrescreve nome renomeado.
/// </para>
///
/// <para>
/// Categoria não se apaga, só se desativa — e a chave estrangeira <c>Restrict</c> em
/// <c>payables.expense_category_id</c> torna isso impossível de qualquer modo, o que de quebra
/// dispensa um código de erro "categoria em uso".
/// </para>
/// </summary>
public class ExpenseCategory : TenantEntity
{
    /// <summary>Identificador estável, em inglês, referenciado pelo código.</summary>
    public string Code { get; set; } = string.Empty;

    /// <summary>O que a oficina lê e pode renomear.</summary>
    public string Name { get; set; } = string.Empty;

    public ExpenseCategoryKind Kind { get; set; } = ExpenseCategoryKind.Variable;

    /// <summary>Veio do seed. A oficina pode desativar, mas "Restaurar padrão" a recria.</summary>
    public bool IsSystemDefault { get; set; }

    public bool IsActive { get; set; } = true;

    public int SortOrder { get; set; }
}
