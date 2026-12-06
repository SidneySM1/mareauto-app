using MareAuto.Domain.Common;
using MareAuto.Domain.Enums;

namespace MareAuto.Domain.Entities;

/// <summary>
/// Baia (posição de trabalho) da oficina — DOMINIO §2.9; AGE-01. É o recurso que a agenda usa como
/// coluna na visão "Dia por baia" e o que o <c>AvailabilityService</c> considera ocupado.
/// Quem edita a lista é a tela de Configurações (API §3, <c>/api/configuracoes/baias</c>), que chama
/// o serviço deste módulo: as baias nascem no provisionamento (seed) e a oficina ajusta depois.
/// </summary>
public class Bay : TenantEntity
{
    /// <summary>Filial (multi-filial é P2); nulo = filial padrão.</summary>
    public Guid? BranchId { get; set; }

    /// <summary>Como a oficina chama ("Rampa 1", "Alinhamento").</summary>
    public string Name { get; set; } = string.Empty;

    public BayType Type { get; set; } = BayType.Lift;

    /// <summary>Baia desativada não entra na agenda nem conta conflito; o histórico continua.</summary>
    public bool IsActive { get; set; } = true;

    /// <summary>Ordem das colunas na agenda.</summary>
    public int SortOrder { get; set; }
}
