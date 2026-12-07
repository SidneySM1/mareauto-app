using MareAuto.Domain.Common;
using MareAuto.Domain.Enums;

namespace MareAuto.Domain.Entities;

/// <summary>
/// Modelo de checklist (DOMINIO §2.8; EXE-05). Por oficina: a seed cria os quatro padrões (Entrada,
/// Revisão geral, Freios, Suspensão) e a oficina edita na aba Checklists das Configurações — que é o
/// módulo <c>configuracoes</c> chamando o <c>IChecklistService</c>, não escrevendo aqui.
///
/// <see cref="IsSystemDefault"/> marca o que nasceu da seed: o "Restaurar padrão" só recria o que
/// falta e nunca sobrescreve item editado pela oficina (os hooks de seed rodam a cada arranque).
/// </summary>
public class ChecklistTemplate : TenantEntity
{
    public string Name { get; set; } = string.Empty;

    public ChecklistKind Kind { get; set; } = ChecklistKind.Inspection;

    /// <summary>Sugerido por padrão na OS (aparece já aberto na aba Execução).</summary>
    public bool IsDefault { get; set; }

    /// <summary>
    /// Exigido para marcar Pronto quando <c>TenantSettings.RequireChecklistOnReady</c> está ligado:
    /// é o gate de T23 que a <c>ServiceOrderStateMachine</c> consulta pelos fatos da OS.
    /// </summary>
    public bool IsRequiredOnReady { get; set; }

    public bool IsActive { get; set; } = true;

    /// <summary>Criado pela seed (padrão do sistema) — base do "Restaurar padrão".</summary>
    public bool IsSystemDefault { get; set; }

    /// <summary>Ordem de exibição na aba Execução e nas Configurações.</summary>
    public int SortOrder { get; set; }

    public ICollection<ChecklistItem> Items { get; set; } = new List<ChecklistItem>();
}
