using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;

namespace MareAuto.Infrastructure.Services.Execution;

/// <summary>
/// Os quatro modelos de checklist padrão (EXE-05): <b>Entrada</b> (rápido, roda no check-in),
/// <b>Revisão geral</b>, <b>Freios</b> e <b>Suspensão</b>.
///
/// Esta classe é a FONTE do seed por oficina e do botão "Restaurar padrão" das Configurações — é a
/// mesma rotina nos dois lugares (como o catálogo e a agenda fazem), para a oficina que apagou um
/// item poder trazê-lo de volta sem perder o que editou.
///
/// Cada item ganha, quando faz sentido, o <c>MaintenanceTypeId</c> pelo CÓDIGO
/// (<see cref="MaintenanceTypeCodes"/>): é o que liga "pastilha no limite" a "troca de pastilhas" no
/// plano preventivo e habilita o "Adicionar ao orçamento" com urgência de segurança (RN-25). O Guid é
/// resolvido na hora do seed; tipo que não existir no tenant simplesmente fica sem vínculo.
/// </summary>
public static class ChecklistSeedDefaults
{
    public const string NomeEntrada = "Entrada";
    public const string NomeRevisaoGeral = "Revisão geral";
    public const string NomeFreios = "Freios";
    public const string NomeSuspensao = "Suspensão";

    /// <summary>Um item do modelo padrão.</summary>
    /// <param name="Label">O que o mecânico lê.</param>
    /// <param name="Grupo">Agrupador na tela.</param>
    /// <param name="CodigoDeManutencao">Código de <see cref="MaintenanceTypeCodes"/>, quando há vínculo.</param>
    /// <param name="PosicaoDePneu">`FL`, `FR`, `RL`, `RR`, `SPARE` para itens de pneu.</param>
    public sealed record ItemPadrao(string Label, string? Grupo = null, string? CodigoDeManutencao = null,
        string? PosicaoDePneu = null);

    /// <summary>Um modelo padrão.</summary>
    /// <param name="Nome">Nome único por oficina.</param>
    /// <param name="Tipo">`CheckIn` (entrada) ou `Inspection`.</param>
    /// <param name="Padrao">Sugerido por padrão na OS.</param>
    /// <param name="ExigidoNoPronto">Entra no gate de T23 quando <c>RequireChecklistOnReady</c> está ligado.</param>
    /// <param name="Ordem">Ordem de exibição.</param>
    /// <param name="Itens">Itens, na ordem.</param>
    public sealed record ModeloPadrao(string Nome, ChecklistKind Tipo, bool Padrao, bool ExigidoNoPronto, int Ordem,
        IReadOnlyList<ItemPadrao> Itens);

    /// <summary>
    /// Os quatro modelos. "Entrada" é curto de propósito: é preenchido no balcão com o cliente
    /// esperando, e um formulário longo ali não é preenchido — fica pela metade.
    /// </summary>
    public static readonly IReadOnlyList<ModeloPadrao> Modelos =
    [
        new(NomeEntrada, ChecklistKind.CheckIn, Padrao: true, ExigidoNoPronto: false, Ordem: 10,
        [
            new("Nível de óleo do motor", "Fluidos", MaintenanceTypeCodes.OilChange),
            new("Nível de água do radiador", "Fluidos", MaintenanceTypeCodes.Coolant),
            new("Nível do fluido de freio", "Fluidos", MaintenanceTypeCodes.BrakeFluid),
            new("Palhetas do limpador", "Externo", MaintenanceTypeCodes.Wipers),
            new("Luzes (farol, lanterna, seta)", "Externo"),
            new("Pneu dianteiro esquerdo", "Pneus", MaintenanceTypeCodes.Tires, "FL"),
            new("Pneu dianteiro direito", "Pneus", MaintenanceTypeCodes.Tires, "FR"),
            new("Pneu traseiro esquerdo", "Pneus", MaintenanceTypeCodes.Tires, "RL"),
            new("Pneu traseiro direito", "Pneus", MaintenanceTypeCodes.Tires, "RR"),
            new("Estepe e macaco", "Pneus", MaintenanceTypeCodes.Tires, "SPARE"),
            new("Bateria (terminais e carga)", "Elétrica", MaintenanceTypeCodes.Battery),
        ]),

        new(NomeRevisaoGeral, ChecklistKind.Inspection, Padrao: true, ExigidoNoPronto: false, Ordem: 20,
        [
            new("Óleo do motor e filtro", "Motor", MaintenanceTypeCodes.OilChange),
            new("Filtro de ar", "Motor", MaintenanceTypeCodes.AirFilter),
            new("Filtro de combustível", "Motor", MaintenanceTypeCodes.FuelFilter),
            new("Filtro do ar-condicionado", "Motor", MaintenanceTypeCodes.CabinFilter),
            new("Velas de ignição", "Motor", MaintenanceTypeCodes.SparkPlugs),
            new("Correia dentada", "Motor", MaintenanceTypeCodes.TimingBelt),
            new("Correia do alternador", "Motor", MaintenanceTypeCodes.AccessoryBelt),
            new("Água do radiador e mangueiras", "Arrefecimento", MaintenanceTypeCodes.Coolant),
            new("Vazamentos no motor e no câmbio", "Arrefecimento"),
            new("Óleo do câmbio", "Transmissão", MaintenanceTypeCodes.TransmissionFluid),
            new("Pastilhas de freio", "Freios", MaintenanceTypeCodes.BrakePads),
            new("Discos de freio", "Freios", MaintenanceTypeCodes.BrakeDiscs),
            new("Fluido de freio", "Freios", MaintenanceTypeCodes.BrakeFluid),
            new("Amortecedores e batentes", "Suspensão", MaintenanceTypeCodes.Shocks),
            new("Bateria e carga do alternador", "Elétrica", MaintenanceTypeCodes.Battery),
            new("Palhetas e esguicho", "Elétrica", MaintenanceTypeCodes.Wipers),
            new("Ar-condicionado (gás e filtro)", "Conforto", MaintenanceTypeCodes.AcService),
            new("Alinhamento e balanceamento", "Rodagem", MaintenanceTypeCodes.Alignment),
            new("Pneu dianteiro esquerdo", "Pneus", MaintenanceTypeCodes.Tires, "FL"),
            new("Pneu dianteiro direito", "Pneus", MaintenanceTypeCodes.Tires, "FR"),
            new("Pneu traseiro esquerdo", "Pneus", MaintenanceTypeCodes.Tires, "RL"),
            new("Pneu traseiro direito", "Pneus", MaintenanceTypeCodes.Tires, "RR"),
        ]),

        new(NomeFreios, ChecklistKind.Inspection, Padrao: false, ExigidoNoPronto: false, Ordem: 30,
        [
            new("Pastilhas dianteiras", "Dianteiro", MaintenanceTypeCodes.BrakePads),
            new("Discos dianteiros", "Dianteiro", MaintenanceTypeCodes.BrakeDiscs),
            new("Pastilhas/lonas traseiras", "Traseiro", MaintenanceTypeCodes.BrakePads),
            new("Discos/tambores traseiros", "Traseiro", MaintenanceTypeCodes.BrakeDiscs),
            new("Fluido de freio (nível e aspecto)", "Sistema", MaintenanceTypeCodes.BrakeFluid),
            new("Mangueiras e tubulações", "Sistema"),
            new("Cilindro mestre e servo freio", "Sistema"),
            new("Freio de estacionamento", "Sistema"),
            new("Teste de frenagem na via", "Sistema"),
        ]),

        new(NomeSuspensao, ChecklistKind.Inspection, Padrao: false, ExigidoNoPronto: false, Ordem: 40,
        [
            new("Amortecedores dianteiros", "Dianteiro", MaintenanceTypeCodes.Shocks),
            new("Molas e batentes dianteiros", "Dianteiro"),
            new("Bandejas, pivôs e buchas", "Dianteiro"),
            new("Terminais e barra de direção", "Direção"),
            new("Coifas da homocinética", "Direção"),
            new("Amortecedores traseiros", "Traseiro", MaintenanceTypeCodes.Shocks),
            new("Molas e batentes traseiros", "Traseiro"),
            new("Rolamentos de roda", "Rodagem"),
            new("Alinhamento e balanceamento", "Rodagem", MaintenanceTypeCodes.Alignment),
        ]),
    ];

    /// <summary>
    /// Monta os modelos que faltam na oficina, olhando os nomes que já existem. Idempotente por
    /// contrato: os hooks de seed rodam a CADA arranque, para todo tenant (PLANO §4.1).
    /// </summary>
    /// <param name="tenantId">Oficina.</param>
    /// <param name="nomesExistentes">Nomes de modelo já cadastrados (comparação sem diferenciar maiúsculas).</param>
    /// <param name="tiposPorCodigo">Código de <see cref="MaintenanceTypeCodes"/> → id do tipo no tenant.</param>
    public static List<ChecklistTemplate> ModelosFaltantes(Guid tenantId, IEnumerable<string> nomesExistentes,
        IReadOnlyDictionary<string, Guid> tiposPorCodigo)
    {
        var existentes = new HashSet<string>(nomesExistentes, StringComparer.OrdinalIgnoreCase);
        var novos = new List<ChecklistTemplate>();

        foreach (var modelo in Modelos)
        {
            if (existentes.Contains(modelo.Nome)) continue;

            var template = new ChecklistTemplate
            {
                TenantId = tenantId,
                Name = modelo.Nome,
                Kind = modelo.Tipo,
                IsDefault = modelo.Padrao,
                IsRequiredOnReady = modelo.ExigidoNoPronto,
                IsActive = true,
                IsSystemDefault = true,
                SortOrder = modelo.Ordem,
            };

            var ordem = 10;
            foreach (var item in modelo.Itens)
            {
                template.Items.Add(new ChecklistItem
                {
                    TenantId = tenantId,
                    TemplateId = template.Id,
                    Label = item.Label,
                    Group = item.Grupo,
                    SortOrder = ordem,
                    TirePosition = item.PosicaoDePneu,
                    MaintenanceTypeId = item.CodigoDeManutencao is { } codigo && tiposPorCodigo.TryGetValue(codigo, out var id)
                        ? id
                        : null,
                });
                ordem += 10;
            }

            novos.Add(template);
        }

        return novos;
    }

    /// <summary>
    /// Itens que faltam num modelo padrão que JÁ existe (a oficina apagou um, ou o padrão ganhou um
    /// item novo numa versão posterior). Nunca mexe no que a oficina editou: compara pelo rótulo.
    /// </summary>
    public static List<ChecklistItem> ItensFaltantes(ChecklistTemplate template, IEnumerable<string> rotulosExistentes,
        IReadOnlyDictionary<string, Guid> tiposPorCodigo)
    {
        var modelo = Modelos.FirstOrDefault(m => string.Equals(m.Nome, template.Name, StringComparison.OrdinalIgnoreCase));
        if (modelo is null) return [];

        var existentes = new HashSet<string>(rotulosExistentes, StringComparer.OrdinalIgnoreCase);
        var novos = new List<ChecklistItem>();
        var ordem = 10;

        foreach (var item in modelo.Itens)
        {
            if (!existentes.Contains(item.Label))
            {
                novos.Add(new ChecklistItem
                {
                    TenantId = template.TenantId,
                    TemplateId = template.Id,
                    Label = item.Label,
                    Group = item.Grupo,
                    SortOrder = ordem,
                    TirePosition = item.PosicaoDePneu,
                    MaintenanceTypeId = item.CodigoDeManutencao is { } codigo && tiposPorCodigo.TryGetValue(codigo, out var id)
                        ? id
                        : null,
                });
            }
            ordem += 10;
        }

        return novos;
    }
}
