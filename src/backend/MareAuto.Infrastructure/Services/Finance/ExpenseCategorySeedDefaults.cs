using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;

namespace MareAuto.Infrastructure.Services.Finance;

/// <summary>
/// As categorias de despesa que toda oficina ganha ao ser provisionada (FIN-05) — fonte única do
/// seed por tenant e do "Restaurar padrão", que só RECRIA o que falta e nunca sobrescreve o nome
/// que a oficina editou. Molde de <c>MaintenanceSeedDefaults</c>.
///
/// <para>
/// A lista é de oficina brasileira de bairro, não de livro de contabilidade: tem "Descarte de
/// resíduos" e "Taxas de maquininha" porque essas duas contas chegam todo mês e não cabem em
/// "Outras" sem sumir do relatório.
/// </para>
/// </summary>
public static class ExpenseCategorySeedDefaults
{
    /// <summary>
    /// Quantas categorias o seed cria. É trava de teste de propósito, como <c>TotalDeEventos</c>:
    /// acrescentar uma linha aqui sem pensar no relatório por categoria quebra a suíte, e é para
    /// quebrar.
    /// </summary>
    public const int TotalDeCategorias = 20;

    public sealed record CategoriaPadrao(string Code, string Name, ExpenseCategoryKind Kind)
    {
        public ExpenseCategory Criar(Guid tenantId, int sortOrder) => new()
        {
            TenantId = tenantId,
            Code = Code,
            Name = Name,
            Kind = Kind,
            IsSystemDefault = true,
            IsActive = true,
            SortOrder = sortOrder,
        };
    }

    /// <summary>
    /// A ordem é a de EXIBIÇÃO no Select da tela, e ela não é alfabética nem contábil: as que mais
    /// entram ficam no topo, porque quem lança conta no balcão escolhe na primeira olhada.
    /// </summary>
    public static readonly IReadOnlyList<CategoriaPadrao> Categorias =
    [
        new(ExpenseCategoryCodes.Parts, "Peças e insumos", ExpenseCategoryKind.Variable),
        new(ExpenseCategoryCodes.ThirdParty, "Serviços terceirizados", ExpenseCategoryKind.Variable),
        new(ExpenseCategoryCodes.Consumables, "Materiais de consumo", ExpenseCategoryKind.Variable),
        new(ExpenseCategoryCodes.Rent, "Aluguel", ExpenseCategoryKind.Fixed),
        new(ExpenseCategoryCodes.Electricity, "Energia elétrica", ExpenseCategoryKind.Variable),
        new(ExpenseCategoryCodes.WaterSewage, "Água e esgoto", ExpenseCategoryKind.Variable),
        new(ExpenseCategoryCodes.Internet, "Internet e telefone", ExpenseCategoryKind.Fixed),
        new(ExpenseCategoryCodes.Payroll, "Salários e pró-labore", ExpenseCategoryKind.People),
        new(ExpenseCategoryCodes.PayrollCharges, "Encargos, FGTS e INSS", ExpenseCategoryKind.People),
        new(ExpenseCategoryCodes.Commissions, "Comissões da equipe", ExpenseCategoryKind.People),
        new(ExpenseCategoryCodes.Taxes, "Impostos e Simples", ExpenseCategoryKind.Taxes),
        new(ExpenseCategoryCodes.Accounting, "Contador", ExpenseCategoryKind.Fixed),
        new(ExpenseCategoryCodes.CardFees, "Taxas de maquininha e banco", ExpenseCategoryKind.Variable),
        new(ExpenseCategoryCodes.Tools, "Ferramentas e equipamentos", ExpenseCategoryKind.Variable),
        new(ExpenseCategoryCodes.FacilityMaintenance, "Manutenção predial", ExpenseCategoryKind.Variable),
        new(ExpenseCategoryCodes.Software, "Sistemas e assinaturas", ExpenseCategoryKind.Fixed),
        new(ExpenseCategoryCodes.Insurance, "Seguros", ExpenseCategoryKind.Fixed),
        new(ExpenseCategoryCodes.Marketing, "Marketing e divulgação", ExpenseCategoryKind.Variable),
        new(ExpenseCategoryCodes.WasteDisposal, "Descarte de resíduos", ExpenseCategoryKind.Variable),
        new(ExpenseCategoryCodes.Other, "Outras despesas", ExpenseCategoryKind.Variable),
    ];

    /// <summary>
    /// As que faltam no tenant, comparando por <c>Code</c> sem diferenciar caixa. Devolve lista
    /// vazia quando não há nada a criar — e é isso que torna o seed barato de rodar a cada arranque.
    /// </summary>
    public static List<ExpenseCategory> Faltantes(Guid tenantId, IEnumerable<string> codigosExistentes)
    {
        var existentes = new HashSet<string>(codigosExistentes, StringComparer.OrdinalIgnoreCase);
        var novas = new List<ExpenseCategory>();
        for (var i = 0; i < Categorias.Count; i++)
        {
            var padrao = Categorias[i];
            if (existentes.Contains(padrao.Code)) continue;
            novas.Add(padrao.Criar(tenantId, (i + 1) * 10));
        }
        return novas;
    }
}

/// <summary>
/// Os códigos que o CÓDIGO referencia. Existem como constante porque as contas automáticas
/// precisam achar a categoria certa — e procurar por nome quebraria no dia em que a oficina
/// renomeasse "Peças e insumos" para "Peças".
/// </summary>
public static class ExpenseCategoryCodes
{
    public const string Parts = "Parts";
    public const string ThirdParty = "ThirdParty";
    public const string Consumables = "Consumables";
    public const string Rent = "Rent";
    public const string Electricity = "Electricity";
    public const string WaterSewage = "WaterSewage";
    public const string Internet = "Internet";
    public const string Payroll = "Payroll";
    public const string PayrollCharges = "PayrollCharges";
    public const string Commissions = "Commissions";
    public const string Taxes = "Taxes";
    public const string Accounting = "Accounting";
    public const string CardFees = "CardFees";
    public const string Tools = "Tools";
    public const string FacilityMaintenance = "FacilityMaintenance";
    public const string Software = "Software";
    public const string Insurance = "Insurance";
    public const string Marketing = "Marketing";
    public const string WasteDisposal = "WasteDisposal";
    public const string Other = "Other";
}
