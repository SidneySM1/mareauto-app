using MareAuto.Domain.Common;
using MareAuto.Domain.Enums;

namespace MareAuto.Domain.Entities;

/// <summary>
/// Serviço de mão de obra do catálogo (DOMINIO §2.5; CAT-01). O orçamento insere a partir daqui, por
/// isso o item guarda tempo padrão, garantia padrão e o tipo de manutenção preventiva que ele cumpre.
/// </summary>
public class ServiceCatalogItem : TenantEntity
{
    /// <summary>Código curto digitável na busca do orçamento (único por oficina), ex.: <c>OLEO-MOTOR</c>.</summary>
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;

    /// <summary>Como a oficina também chama o serviço ("troca de óleo", "lubrificação") — entra na busca.</summary>
    public string[] Synonyms { get; set; } = [];

    public string? Description { get; set; }

    /// <summary>Agrupador livre da tela (Motor, Freios, Suspensão…), usado também como filtro do reajuste.</summary>
    public string Category { get; set; } = string.Empty;

    /// <summary>Tempo padrão em minutos (a tela digita em horas e converte).</summary>
    public int StandardMinutes { get; set; }

    public PriceType PriceType { get; set; } = PriceType.Fixed;

    /// <summary>
    /// Preço do serviço. Em <see cref="PriceType.Fixed"/> é o valor cobrado; em
    /// <see cref="PriceType.Hourly"/> é o valor calculado (hora × tempo) gravado para a lista não
    /// precisar recalcular — a conta é refeita no salvar e ao mudar o valor-hora.
    /// </summary>
    public decimal Price { get; set; }

    /// <summary>
    /// Valor-hora deste serviço quando a cobrança é por hora. Nulo = usa o
    /// <c>TenantSettings.DefaultHourlyRate</c> da oficina (CAT-01).
    /// </summary>
    public decimal? HourlyRate { get; set; }

    public int? WarrantyDays { get; set; }
    public int? WarrantyKm { get; set; }

    /// <summary>
    /// Tipo de manutenção preventiva que este serviço cumpre (módulo <c>manutencao</c>). Guid solto de
    /// propósito: o catálogo não referencia a entidade de outro módulo; o seed resolve pelo CÓDIGO
    /// (<c>OilChange</c>, <c>BrakePads</c>… DOMINIO §6) e a entrega do serviço fecha o plano do veículo.
    /// </summary>
    public Guid? MaintenanceTypeId { get; set; }

    /// <summary>% de comissão do mecânico neste serviço; nulo = o padrão do usuário.</summary>
    public decimal? CommissionPercent { get; set; }

    /// <summary>Quantas vezes entrou em orçamento — ordena a busca (CAT-04).</summary>
    public int UsageCount { get; set; }

    public bool IsActive { get; set; } = true;
    public int SortOrder { get; set; }

    /// <summary>
    /// Nome + código + sinônimos + categoria, minúsculos e SEM ACENTO (mantido no código, não coluna
    /// gerada, para a mesma busca valer em PostgreSQL e no SQLite dos testes).
    /// </summary>
    public string SearchText { get; set; } = string.Empty;
}
