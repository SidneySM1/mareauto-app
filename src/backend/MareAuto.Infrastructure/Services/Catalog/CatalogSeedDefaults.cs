
using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;
using MareAuto.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;


namespace MareAuto.Infrastructure.Services.Catalog;

/// <summary>
/// Catálogo padrão de oficina brasileira (PLANO §4.1; CAT-01, CAT-03, CAT-06): ~40 serviços ligados
/// aos tipos de manutenção preventiva de DOMINIO §6 pelo CÓDIGO, os kits "Troca de óleo completa" e
/// "Revisão 10 mil" e 3 fornecedores de exemplo. Roda no provisionamento de cada oficina e também
/// atende a ação "Restaurar catálogo padrão" — por isso é IDEMPOTENTE: só cria o que falta, casando
/// por <c>Code</c>, e nunca mexe em preço que a oficina já ajustou.
///
/// O vínculo com <c>MaintenanceType</c> (módulo <c>manutencao</c>) é por Guid solto: este módulo não
/// referencia a entidade do outro. A resolução código → id usa <see cref="ResolvedorDeTiposDeManutencao"/>
/// quando o módulo de manutenção o registra, e cai numa consulta tolerante à tabela ainda não existir.
/// </summary>
public static class CatalogSeedDefaults
{
    // ───────────────────────── Tabelas padrão ─────────────────────────

    public sealed record ServicoPadrao(
        string Code,
        string Name,
        string Category,
        int StandardMinutes,
        PriceType PriceType,
        decimal Price,
        string? MaintenanceCode,
        int? WarrantyDays = 90,
        int? WarrantyKm = 5000,
        string[]? Synonyms = null);

    public sealed record KitPadrao(string Code, string Name, string Description, (string ServicoCode, decimal Quantidade)[] Itens);

    public sealed record FornecedorPadrao(string Name, string? ContactName, string? Phone, string? Email, int? LeadTimeDays, string? Notes);

    public const string CategoriaMotor = "Motor";
    public const string CategoriaFreios = "Freios";
    public const string CategoriaSuspensao = "Suspensão";
    public const string CategoriaTransmissao = "Transmissão";
    public const string CategoriaEletrica = "Elétrica";
    public const string CategoriaConforto = "Conforto";
    public const string CategoriaRevisao = "Revisão";
    public const string CategoriaGeral = "Geral";

    /// <summary>Categorias oferecidas na tela (filtro do reajuste e do cadastro).</summary>
    public static readonly string[] Categorias =
    [
        CategoriaMotor, CategoriaFreios, CategoriaSuspensao, CategoriaTransmissao,
        CategoriaEletrica, CategoriaConforto, CategoriaRevisao, CategoriaGeral,
    ];

    /// <summary>
    /// Serviços padrão. Preço <c>Hourly</c> deixa o valor-hora nulo de propósito: vale o
    /// <c>DefaultHourlyRate</c> da oficina, então mudar o valor-hora reajusta tudo de uma vez.
    /// </summary>
    public static readonly IReadOnlyList<ServicoPadrao> Servicos =
    [
        new("OLEO-MOTOR", "Troca de óleo do motor (mão de obra)", CategoriaMotor, 30, PriceType.Fixed, 80m, "OilChange", 90, 5000, ["troca de oleo", "lubrificacao"]),
        new("FILTRO-OLEO", "Troca do filtro de óleo", CategoriaMotor, 10, PriceType.Fixed, 25m, "OilFilter"),
        new("FILTRO-AR", "Troca do filtro de ar do motor", CategoriaMotor, 15, PriceType.Fixed, 30m, "AirFilter"),
        new("FILTRO-COMB", "Troca do filtro de combustível", CategoriaMotor, 40, PriceType.Fixed, 90m, "FuelFilter"),
        new("FILTRO-CABINE", "Troca do filtro de cabine (ar-condicionado)", CategoriaConforto, 20, PriceType.Fixed, 45m, "CabinFilter", 90, null, ["filtro de ar condicionado", "filtro antipolen"]),
        new("VELAS", "Troca das velas de ignição", CategoriaMotor, 45, PriceType.Fixed, 110m, "SparkPlugs"),
        new("CORREIA-DENT", "Troca da correia dentada", CategoriaMotor, 240, PriceType.Hourly, 0m, "TimingBelt", 180, 10000, ["correia de distribuicao"]),
        new("CORREIA-ACES", "Troca da correia de acessórios", CategoriaMotor, 60, PriceType.Hourly, 0m, "AccessoryBelt", 90, 5000, ["correia do alternador", "correia poli-v"]),
        new("PASTILHAS-DIANT", "Troca de pastilhas de freio dianteiras", CategoriaFreios, 60, PriceType.Fixed, 140m, "BrakePads", 90, 5000, ["pastilha dianteira"]),
        new("PASTILHAS-TRAS", "Troca de pastilhas de freio traseiras", CategoriaFreios, 60, PriceType.Fixed, 140m, "BrakePads", 90, 5000, ["pastilha traseira"]),
        new("DISCOS-FREIO", "Troca de discos de freio", CategoriaFreios, 90, PriceType.Hourly, 0m, "BrakeDiscs"),
        new("FLUIDO-FREIO", "Troca do fluido de freio", CategoriaFreios, 40, PriceType.Fixed, 90m, "BrakeFluid", 90, null, ["oleo de freio", "dot 4"]),
        new("SANGRIA-FREIO", "Sangria do sistema de freios", CategoriaFreios, 40, PriceType.Fixed, 90m, null, 90, null),
        new("FREIO-INSPECAO", "Inspeção do sistema de freios", CategoriaFreios, 30, PriceType.Fixed, 60m, null, null, null),
        new("ARREFECIMENTO", "Troca do líquido de arrefecimento", CategoriaMotor, 60, PriceType.Fixed, 150m, "Coolant", 90, 5000, ["aditivo do radiador", "agua do radiador"]),
        new("RADIADOR", "Reparo ou troca do radiador", CategoriaMotor, 120, PriceType.Hourly, 0m, null),
        new("BOMBA-AGUA", "Troca da bomba d'água", CategoriaMotor, 150, PriceType.Hourly, 0m, null),
        new("TERMOSTATO", "Troca da válvula termostática", CategoriaMotor, 90, PriceType.Hourly, 0m, null),
        new("OLEO-CAMBIO", "Troca do óleo do câmbio", CategoriaTransmissao, 90, PriceType.Hourly, 0m, "TransmissionFluid", 90, 5000, ["oleo de cambio automatico", "atf", "cvt"]),
        new("EMBREAGEM", "Troca do kit de embreagem", CategoriaTransmissao, 300, PriceType.Hourly, 0m, null, 180, 10000),
        new("BATERIA", "Troca da bateria", CategoriaEletrica, 20, PriceType.Fixed, 40m, "Battery", 90, null),
        new("ALINHAMENTO", "Alinhamento de direção", CategoriaSuspensao, 30, PriceType.Fixed, 80m, "Alignment", 30, 1000),
        new("BALANCEAMENTO", "Balanceamento das rodas", CategoriaSuspensao, 30, PriceType.Fixed, 60m, "Balancing", 30, 1000),
        new("RODIZIO-PNEUS", "Rodízio de pneus", CategoriaSuspensao, 30, PriceType.Fixed, 50m, "TireRotation", 30, null),
        new("TROCA-PNEUS", "Montagem e troca de pneus", CategoriaSuspensao, 40, PriceType.Fixed, 80m, "Tires", 30, null),
        new("GEOMETRIA", "Geometria completa (cambagem e caster)", CategoriaSuspensao, 60, PriceType.Fixed, 140m, null, 30, 1000),
        new("AMORTECEDORES", "Troca de amortecedores", CategoriaSuspensao, 150, PriceType.Hourly, 0m, "Shocks", 180, 10000),
        new("BUCHAS-SUSP", "Troca de buchas da suspensão", CategoriaSuspensao, 120, PriceType.Hourly, 0m, null),
        new("ROLAMENTO-RODA", "Troca de rolamento de roda", CategoriaSuspensao, 90, PriceType.Hourly, 0m, null),
        new("SUSPENSAO-REV", "Revisão da suspensão", CategoriaSuspensao, 90, PriceType.Hourly, 0m, null, null, null),
        new("PALHETAS", "Troca das palhetas do limpador", CategoriaConforto, 10, PriceType.Fixed, 20m, "Wipers", 90, null, ["limpador de parabrisa"]),
        new("AR-HIGIENIZA", "Higienização do ar-condicionado", CategoriaConforto, 60, PriceType.Fixed, 160m, "AcService", 90, null, ["limpeza do ar condicionado"]),
        new("AR-RECARGA", "Recarga de gás do ar-condicionado", CategoriaConforto, 60, PriceType.Fixed, 220m, "AcService", 90, null, ["carga de gas", "r134a"]),
        new("HIGIENIZACAO", "Higienização interna do veículo", CategoriaConforto, 90, PriceType.Fixed, 150m, null, null, null),
        new("ESCAPAMENTO", "Reparo ou troca do escapamento", CategoriaMotor, 90, PriceType.Hourly, 0m, null),
        new("ELETRICA-REV", "Revisão elétrica", CategoriaEletrica, 60, PriceType.Hourly, 0m, null, null, null),
        new("LAMPADA", "Troca de lâmpada", CategoriaEletrica, 15, PriceType.Fixed, 30m, null, 90, null),
        new("DIAGNOSTICO", "Diagnóstico eletrônico (scanner)", CategoriaEletrica, 60, PriceType.Fixed, 120m, null, null, null, ["scanner", "leitura de erro", "luz do painel"]),
        new("INJECAO-REV", "Revisão do sistema de injeção", CategoriaMotor, 120, PriceType.Hourly, 0m, null),
        new("BICOS-LIMPEZA", "Limpeza de bicos injetores", CategoriaMotor, 90, PriceType.Fixed, 260m, null, 90, 5000, ["limpeza de injetores", "ultrassom"]),
        new("GNV-INSPECAO", "Inspeção do cilindro GNV", CategoriaGeral, 60, PriceType.Fixed, 180m, "CngInspection", null, null),
        new("REVISAO-GERAL", "Revisão geral (inspeção completa)", CategoriaRevisao, 90, PriceType.Fixed, 180m, "GeneralInspection", 90, 5000, ["revisao", "check-up"]),
        new("CORREIA-INSP", "Inspeção da correia dentada", CategoriaMotor, 30, PriceType.Fixed, 70m, null, null, null),
        new("MAO-OBRA", "Mão de obra avulsa (hora)", CategoriaGeral, 60, PriceType.Hourly, 0m, null, null, null, ["servico avulso", "hora tecnica"]),
    ];

    public static readonly IReadOnlyList<KitPadrao> Kits =
    [
        new("KIT-OLEO", "Troca de óleo completa", "Troca de óleo do motor com filtro de óleo e checagem de níveis.",
        [
            ("OLEO-MOTOR", 1m),
            ("FILTRO-OLEO", 1m),
        ]),
        new("KIT-REV10", "Revisão 10 mil", "Revisão de 10.000 km: óleo, filtros, freios e geometria.",
        [
            ("REVISAO-GERAL", 1m),
            ("OLEO-MOTOR", 1m),
            ("FILTRO-OLEO", 1m),
            ("FILTRO-AR", 1m),
            ("FREIO-INSPECAO", 1m),
            ("ALINHAMENTO", 1m),
            ("BALANCEAMENTO", 1m),
            ("RODIZIO-PNEUS", 1m),
        ]),
    ];

    /// <summary>
    /// Fornecedores de exemplo. Sem CPF/CNPJ de propósito: documento inventado reprovaria na
    /// validação e o dono preenche o verdadeiro na primeira compra.
    /// </summary>
    public static readonly IReadOnlyList<FornecedorPadrao> Fornecedores =
    [
        new("Auto Peças Maré", "Marcos", "5585999990001", "contato@autopecasmare.com.br", 1, "Exemplo — ajuste os dados do seu fornecedor."),
        new("Distribuidora Litoral Peças", "Juliana", "5585999990002", "vendas@litoralpecas.com.br", 2, "Exemplo — ajuste os dados do seu fornecedor."),
        new("Retífica e Serviços Nordeste", "Edson", "5585999990003", "orcamento@retificanordeste.com.br", 5, "Exemplo — serviço terceirizado (retífica, usinagem)."),
    ];

    /// <summary>O que foi criado — o endpoint "Restaurar padrão" devolve isto (API §6).</summary>
    public sealed record Resultado(int ServicosCriados, int KitsCriados, int FornecedoresCriados, int VinculosDeManutencao);

    /// <summary>
    /// Ponte opcional com o módulo <c>manutencao</c>: ele pode registrar aqui, no seu
    /// <c>AddManutencao()</c>, um resolvedor código → id de <c>MaintenanceType</c>. Sem registro, o
    /// seed consulta a tabela direto e, se ela ainda não existir, segue sem os vínculos.
    /// </summary>
    public static Func<AppDbContext, Guid, CancellationToken, Task<IReadOnlyDictionary<string, Guid>>>? ResolvedorDeTiposDeManutencao;

    // ───────────────────────── Aplicação ─────────────────────────

    /// <summary>
    /// Cria o que falta no catálogo da oficina. NÃO chama SaveChanges: quem chama confirma (o seed por
    /// tenant salva junto do restante do provisionamento; o endpoint usa o <c>IUnitOfWork</c>).
    /// </summary>
    public static async Task<Resultado> AplicarAsync(AppDbContext db, Guid tenantId, bool incluirFornecedores, CancellationToken ct)
    {
        var valorHora = await db.TenantSettings.IgnoreQueryFilters()
            .Where(s => s.TenantId == tenantId)
            .Select(s => (decimal?)s.DefaultHourlyRate)
            .FirstOrDefaultAsync(ct) ?? 120.00m;

        var tiposPorCodigo = await TiposDeManutencaoAsync(db, tenantId, ct);

        // ── Serviços ──
        var existentes = await db.ServiceCatalogItems.IgnoreQueryFilters()
            .Where(s => s.TenantId == tenantId)
            .ToDictionaryAsync(s => s.Code, StringComparer.OrdinalIgnoreCase, ct);

        var criados = new Dictionary<string, ServiceCatalogItem>(StringComparer.OrdinalIgnoreCase);
        var vinculos = 0;
        var ordem = 0;

        foreach (var padrao in Servicos)
        {
            ordem += 10;
            if (existentes.TryGetValue(padrao.Code, out var jaExiste))
            {
                // Já existe: só completa o vínculo de manutenção que faltava (os preços são da oficina).
                if (jaExiste.MaintenanceTypeId is null && padrao.MaintenanceCode is not null
                    && tiposPorCodigo.TryGetValue(padrao.MaintenanceCode, out var tipoId))
                {
                    jaExiste.MaintenanceTypeId = tipoId;
                    vinculos++;
                }
                continue;
            }

            var servico = new ServiceCatalogItem
            {
                TenantId = tenantId,
                Code = padrao.Code,
                Name = padrao.Name,
                Synonyms = padrao.Synonyms ?? [],
                Category = padrao.Category,
                StandardMinutes = padrao.StandardMinutes,
                PriceType = padrao.PriceType,
                Price = padrao.Price,
                WarrantyDays = padrao.WarrantyDays,
                WarrantyKm = padrao.WarrantyKm,
                IsActive = true,
                SortOrder = ordem,
            };

            if (padrao.MaintenanceCode is not null && tiposPorCodigo.TryGetValue(padrao.MaintenanceCode, out var id))
            {
                servico.MaintenanceTypeId = id;
                vinculos++;
            }

            CatalogPricing.AtualizarPreco(servico, valorHora);
            CatalogText.Atualizar(servico);
            db.ServiceCatalogItems.Add(servico);
            criados[servico.Code] = servico;
        }

        // ── Kits (precisam dos serviços; usa os que acabaram de nascer e os que já existiam) ──
        var kitsExistentes = await db.Kits.IgnoreQueryFilters()
            .Where(k => k.TenantId == tenantId)
            .Select(k => k.Code)
            .ToListAsync(ct);

        var kitsCriados = 0;
        var ordemKit = 0;
        foreach (var padrao in Kits)
        {
            ordemKit += 10;
            if (kitsExistentes.Contains(padrao.Code, StringComparer.OrdinalIgnoreCase)) continue;

            var kit = new Kit
            {
                TenantId = tenantId,
                Code = padrao.Code,
                Name = padrao.Name,
                Description = padrao.Description,
                IsActive = true,
                SortOrder = ordemKit,
            };
            CatalogText.Atualizar(kit);

            var sortItem = 0;
            foreach (var (servicoCode, quantidade) in padrao.Itens)
            {
                var servico = criados.GetValueOrDefault(servicoCode) ?? existentes.GetValueOrDefault(servicoCode);
                if (servico is null) continue; // serviço apagado pela oficina: o kit nasce sem a linha

                sortItem += 10;
                kit.Items.Add(new KitItem
                {
                    TenantId = tenantId,
                    ServiceCatalogItemId = servico.Id,
                    Quantity = quantidade,
                    SortOrder = sortItem,
                });
            }

            db.Kits.Add(kit);
            kitsCriados++;
        }

        // ── Fornecedores de exemplo ──
        var fornecedoresCriados = 0;
        if (incluirFornecedores)
        {
            var nomes = await db.Suppliers.IgnoreQueryFilters()
                .Where(f => f.TenantId == tenantId)
                .Select(f => f.Name)
                .ToListAsync(ct);

            foreach (var padrao in Fornecedores)
            {
                if (nomes.Contains(padrao.Name, StringComparer.OrdinalIgnoreCase)) continue;

                var fornecedor = new Supplier
                {
                    TenantId = tenantId,
                    Name = padrao.Name,
                    ContactName = padrao.ContactName,
                    Phone = padrao.Phone,
                    Email = padrao.Email,
                    LeadTimeDays = padrao.LeadTimeDays,
                    Notes = padrao.Notes,
                    IsActive = true,
                };
                CatalogText.Atualizar(fornecedor);
                db.Suppliers.Add(fornecedor);
                fornecedoresCriados++;
            }
        }

        return new Resultado(criados.Count, kitsCriados, fornecedoresCriados, vinculos);
    }

    /// <summary>
    /// Código → id dos tipos de manutenção da oficina. Tolerante de propósito: o módulo
    /// <c>manutencao</c> pode não ter rodado ainda (ou não existir no build), e aí o catálogo nasce
    /// sem os vínculos — "Restaurar padrão" os completa depois.
    /// </summary>
    private static async Task<IReadOnlyDictionary<string, Guid>> TiposDeManutencaoAsync(AppDbContext db, Guid tenantId, CancellationToken ct)
    {
        var vazio = (IReadOnlyDictionary<string, Guid>)new Dictionary<string, Guid>(StringComparer.OrdinalIgnoreCase);

        if (ResolvedorDeTiposDeManutencao is not null)
        {
            try { return await ResolvedorDeTiposDeManutencao(db, tenantId, ct); }
            catch { return vazio; }
        }

        // Fora do PostgreSQL (SQLite dos testes) nem tenta: sem o módulo de manutenção a tabela não existe.
        if (!db.Database.IsNpgsql()) return vazio;

        try
        {
            // Confere a existência da tabela ANTES de consultá-la: um SELECT em tabela inexistente
            // aborta a transação do provisionamento no PostgreSQL e levaria o tenant todo com ele.
            var existe = await db.Database
                .SqlQueryRaw<int>("SELECT count(*)::int AS \"Value\" FROM information_schema.tables WHERE table_schema = 'auto' AND table_name = 'maintenance_types'")
                .FirstOrDefaultAsync(ct);
            if (existe == 0) return vazio;

            var mapa = new Dictionary<string, Guid>(StringComparer.OrdinalIgnoreCase);
            var codigos = Servicos.Where(s => s.MaintenanceCode is not null)
                .Select(s => s.MaintenanceCode!)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToArray();

            foreach (var codigo in codigos)
            {
                var id = await db.Database
                    .SqlQueryRaw<Guid>("SELECT id AS \"Value\" FROM auto.maintenance_types WHERE tenant_id = {0} AND code = {1}", tenantId, codigo)
                    .FirstOrDefaultAsync(ct);
                if (id != Guid.Empty) mapa[codigo] = id;
            }

            return mapa;
        }
        catch
        {
            // Coluna com outro nome, permissão, qualquer surpresa: o catálogo nasce sem vínculo e
            // "Restaurar padrão" os completa depois.
            return vazio;
        }
    }
}
