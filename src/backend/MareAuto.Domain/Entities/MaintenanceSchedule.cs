using MareAuto.Domain.Common;
using MareAuto.Domain.Enums;

namespace MareAuto.Domain.Entities;

/// <summary>
/// Tabela de intervalos por MODELO (DOMINIO §2.10; MAN-04 — geração por IA é P2). Herda
/// <see cref="BaseEntity"/> de propósito: é GLOBAL, sem <c>TenantId</c> e fora do filtro de tenant
/// (lista fechada em DOMINIO §1) — não guarda dado de cliente, só "Honda Civic 2007–2011 troca a
/// correia a cada 60 mil".
///
/// Nesta fase só a entidade e a LEITURA existem. Não há override por tenant aqui: quando o gerente
/// aceita a sugestão, os intervalos são copiados para <c>MaintenancePlan.IntervalKm/IntervalMonths</c>
/// dos veículos que casam — o plano por veículo é o único lugar de ajuste da oficina (MAN-02).
/// </summary>
public class MaintenanceSchedule : BaseEntity
{
    public string Brand { get; set; } = string.Empty;

    /// <summary>Nome curto do modelo ("Civic"), igual ao <c>Vehicle.ModelFamily</c> (RN-05).</summary>
    public string ModelFamily { get; set; } = string.Empty;

    public int? YearFrom { get; set; }

    public int? YearTo { get; set; }

    public ScheduleSource Source { get; set; } = ScheduleSource.Table;

    /// <summary><c>jsonb</c>: <c>[{code, intervalKm, intervalMonths, note}]</c> (ver <see cref="MaintenanceScheduleItem"/>).</summary>
    public string ItemsJson { get; set; } = "[]";

    /// <summary>Chamada de IA que gerou a tabela (módulo integracoes) — Guid solto.</summary>
    public Guid? AiCallLogId { get; set; }

    /// <summary>A faixa de ano cobre o ano do modelo? Limite nulo = aberto.</summary>
    public bool CobreAno(int? anoModelo)
    {
        if (anoModelo is null) return YearFrom is null && YearTo is null;
        return (YearFrom is null || anoModelo >= YearFrom) && (YearTo is null || anoModelo <= YearTo);
    }
}

/// <summary>Um item de <see cref="MaintenanceSchedule.ItemsJson"/>: código do tipo + intervalos sugeridos.</summary>
public sealed record MaintenanceScheduleItem(string Code, int? IntervalKm, int? IntervalMonths, string? Note = null);
