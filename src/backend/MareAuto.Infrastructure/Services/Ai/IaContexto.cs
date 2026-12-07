using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;
using MareAuto.Infrastructure.Data;
using MareAuto.Infrastructure.Services.Catalog;
using Microsoft.EntityFrameworkCore;

namespace MareAuto.Infrastructure.Services.Ai;

/// <summary>
/// O que os três usos de IA da OS (IA-01, IA-02 e IA-03) precisam saber, já recortado do banco.
///
/// <b>Por que existe um contexto em vez de cada serviço consultar o banco:</b> o prompt é a fronteira
/// de LGPD (IA.md §0), e a fronteira só se sustenta se houver UM lugar que decide o que sai da
/// oficina. Aqui o <see cref="Cliente"/> entra como entidade inteira porque o <see cref="IaFactsBuilder"/>
/// só lê dele o primeiro nome — e há teste de regressão provando isso campo por campo.
/// </summary>
/// <param name="Os">A ordem de serviço (queixa, diagnóstico, DTC, prazo, status).</param>
/// <param name="Cliente">Cliente da OS; ao prompt vai SÓ o primeiro nome.</param>
/// <param name="Veiculo">Veículo da OS; ao prompt vão dados técnicos e a placa PARCIAL.</param>
/// <param name="Historico">Manutenções já registradas neste veículo, da mais recente para a mais antiga.</param>
/// <param name="ItensDoOrcamento">Itens do orçamento vigente, sem valor (IA-03 pede autorização de item).</param>
/// <param name="NomeDaOficina">Nome de exibição do tenant, interpolado no prompt de sistema.</param>
public sealed record IaContextoDaOs(
    ServiceOrder Os,
    Customer? Cliente,
    Vehicle? Veiculo,
    IReadOnlyList<IaHistoricoItem> Historico,
    IReadOnlyList<IaItemDoOrcamento> ItensDoOrcamento,
    string NomeDaOficina);

/// <summary>Uma manutenção já feita: é o que impede a IA de sugerir o que acabou de ser trocado.</summary>
public sealed record IaHistoricoItem(DateOnly Data, string Descricao, int? Km);

/// <summary>Item do orçamento vigente — descrição e urgência, NUNCA valor (ver <see cref="IaFactsBuilder"/>).</summary>
public sealed record IaItemDoOrcamento(string Descricao, Urgency Urgencia, ApprovalStatus Aprovacao);

/// <summary>Linha do catálogo oferecida à IA-02 para ela devolver o <c>catalogoId</c>.</summary>
/// <param name="Id">Id real do catálogo: só estes podem voltar na resposta.</param>
/// <param name="Codigo">Código do item, para a tela mostrar.</param>
/// <param name="Nome">Nome do item.</param>
/// <param name="Categoria">Categoria (serviço) ou aplicação (peça).</param>
/// <param name="Preco">Preço do catálogo — <b>não vai ao prompt</b>; serve para preencher a sugestão depois.</param>
/// <param name="Minutos">Tempo padrão do serviço; idem.</param>
/// <param name="TextoDeBusca">`SearchText` normalizado, usado pelo fallback determinístico.</param>
public sealed record IaItemDeCatalogo(
    Guid Id,
    string Codigo,
    string Nome,
    string Categoria,
    decimal Preco,
    int? Minutos,
    string TextoDeBusca);

/// <summary>Catálogo do tenant recortado para o prompt (IA.md §5: até 120 serviços e 80 peças).</summary>
public sealed record IaCatalogo(
    IReadOnlyList<IaItemDeCatalogo> Servicos,
    IReadOnlyList<IaItemDeCatalogo> Pecas)
{
    public static readonly IaCatalogo Vazio = new([], []);

    /// <summary>Procura um id em serviços e peças — a validação que impede item fantasma (IA.md §5).</summary>
    public (IaItemDeCatalogo Item, string Tipo)? Achar(Guid id)
    {
        var servico = Servicos.FirstOrDefault(s => s.Id == id);
        if (servico is not null) return (servico, CatalogKinds.Servico);

        var peca = Pecas.FirstOrDefault(p => p.Id == id);
        return peca is not null ? (peca, CatalogKinds.Peca) : null;
    }
}

/// <summary>
/// Carrega o <see cref="IaContextoDaOs"/> e o <see cref="IaCatalogo"/> do banco.
///
/// Fica separado do <see cref="IaFactsBuilder"/> de propósito: o construtor de fatos é PURO (recebe
/// o contexto e devolve o JSON), e é ele que os testes de LGPD exercitam sem banco nenhum. Aqui só
/// há consulta.
/// </summary>
public sealed class IaContextoLoader
{
    /// <summary>Quantas manutenções já feitas vão no prompt (contexto suficiente, prompt curto).</summary>
    public const int ItensDeHistorico = 5;

    /// <summary>Serviços do catálogo no prompt (IA.md §5).</summary>
    public const int ServicosNoPrompt = 120;

    /// <summary>Peças do catálogo no prompt (IA.md §5).</summary>
    public const int PecasNoPrompt = 80;

    /// <summary>Itens do orçamento vigente levados ao prompt de IA-03.</summary>
    public const int ItensDoOrcamentoNoPrompt = 12;

    private readonly AppDbContext _db;

    public IaContextoLoader(AppDbContext db) => _db = db;

    /// <summary><c>null</c> quando a OS não existe neste tenant (o endpoint devolve 404).</summary>
    public async Task<IaContextoDaOs?> DaOsAsync(Guid tenantId, Guid osId, CancellationToken ct)
    {
        var os = await _db.ServiceOrders.AsNoTracking()
            .FirstOrDefaultAsync(o => o.Id == osId && o.TenantId == tenantId, ct);
        if (os is null) return null;

        var cliente = await _db.Customers.AsNoTracking()
            .FirstOrDefaultAsync(c => c.Id == os.CustomerId && c.TenantId == tenantId, ct);

        var veiculo = await _db.Vehicles.AsNoTracking()
            .FirstOrDefaultAsync(v => v.Id == os.VehicleId && v.TenantId == tenantId, ct);

        var oficina = await _db.Tenants.AsNoTracking().IgnoreQueryFilters()
            .Where(t => t.Id == tenantId)
            .Select(t => new { t.Name, t.TradeName })
            .FirstOrDefaultAsync(ct);

        var nomeDaOficina = string.IsNullOrWhiteSpace(oficina?.TradeName)
            ? (string.IsNullOrWhiteSpace(oficina?.Name) ? "a oficina" : oficina!.Name)
            : oficina!.TradeName!;

        return new IaContextoDaOs(
            os,
            cliente,
            veiculo,
            await HistoricoAsync(tenantId, os.VehicleId, ct),
            await ItensDoOrcamentoAsync(tenantId, osId, ct),
            nomeDaOficina);
    }

    /// <summary>
    /// Histórico técnico do veículo: os registros de manutenção (que vêm de OS, de declarado e de
    /// importação) com o nome do tipo. É o mesmo recorte que o Radar manda ao prompt — o que
    /// interessa à IA é "o que já foi feito e quando".
    /// </summary>
    private async Task<List<IaHistoricoItem>> HistoricoAsync(Guid tenantId, Guid veiculoId, CancellationToken ct)
    {
        var registros = await _db.MaintenanceRecords.AsNoTracking()
            .Where(r => r.TenantId == tenantId && r.VehicleId == veiculoId)
            .OrderByDescending(r => r.PerformedAt)
            .Take(ItensDeHistorico)
            .Select(r => new { r.MaintenanceTypeId, r.PerformedAt, r.Mileage, r.Description })
            .ToListAsync(ct);

        if (registros.Count == 0) return [];

        var tipoIds = registros.Select(r => r.MaintenanceTypeId).Distinct().ToList();
        var nomes = await _db.MaintenanceTypes.AsNoTracking()
            .Where(t => t.TenantId == tenantId && tipoIds.Contains(t.Id))
            .ToDictionaryAsync(t => t.Id, t => t.Name, ct);

        return registros
            .Select(r => new IaHistoricoItem(
                r.PerformedAt,
                string.IsNullOrWhiteSpace(r.Description)
                    ? nomes.GetValueOrDefault(r.MaintenanceTypeId, "Serviço")
                    : r.Description!,
                r.Mileage))
            .ToList();
    }

    /// <summary>Itens do orçamento vigente (maior versão) — só descrição, urgência e situação.</summary>
    private async Task<List<IaItemDoOrcamento>> ItensDoOrcamentoAsync(Guid tenantId, Guid osId, CancellationToken ct)
    {
        var quoteId = await _db.Quotes.AsNoTracking()
            .Where(q => q.TenantId == tenantId && q.ServiceOrderId == osId)
            .OrderByDescending(q => q.Version)
            .Select(q => (Guid?)q.Id)
            .FirstOrDefaultAsync(ct);

        if (quoteId is null) return [];

        return await _db.QuoteItems.AsNoTracking()
            .Where(i => i.TenantId == tenantId && i.QuoteId == quoteId && i.Type != QuoteItemType.Discount)
            .OrderBy(i => i.SortOrder)
            .Take(ItensDoOrcamentoNoPrompt)
            .Select(i => new IaItemDoOrcamento(i.Description, i.Urgency, i.ApprovalStatus))
            .ToListAsync(ct);
    }

    /// <summary>
    /// Catálogo para a IA-02: os mais usados da oficina MAIS os que casam com as palavras da queixa.
    ///
    /// IA.md §5 pede "até 120 mais usados + os da categoria do sistema provável". O recorte por
    /// palavra da queixa faz o mesmo trabalho de um jeito que não depende de a oficina ter
    /// categorizado o catálogo: sem isso, a oficina que cadastrou "Troca de correia dentada" uma vez
    /// só nunca ofereceria esse id à IA, e a IA devolveria item livre — ou seja, item sem preço, que
    /// é exatamente o que a sugestão deveria evitar.
    /// </summary>
    public async Task<IaCatalogo> CatalogoAsync(Guid tenantId, string textoDaQueixa, CancellationToken ct)
    {
        var termos = IaTermos.Extrair(textoDaQueixa);

        var servicos = await _db.ServiceCatalogItems.AsNoTracking()
            .Where(s => s.TenantId == tenantId && s.IsActive)
            .OrderByDescending(s => s.UsageCount).ThenBy(s => s.SortOrder)
            .Select(s => new IaItemDeCatalogo(s.Id, s.Code, s.Name, s.Category,
                s.Price, s.StandardMinutes > 0 ? (int?)s.StandardMinutes : null, s.SearchText))
            .ToListAsync(ct);

        var pecas = await _db.Parts.AsNoTracking()
            .Where(p => p.TenantId == tenantId && p.IsActive)
            .OrderByDescending(p => p.UsageCount).ThenBy(p => p.Name)
            .Select(p => new IaItemDeCatalogo(p.Id, p.Sku, p.Name, p.Application ?? string.Empty,
                p.SalePrice, null, p.SearchText))
            .ToListAsync(ct);

        return new IaCatalogo(
            Recortar(servicos, termos, ServicosNoPrompt),
            Recortar(pecas, termos, PecasNoPrompt));
    }

    /// <summary>Casados com a queixa primeiro, mais usados depois, até o teto — sem repetir.</summary>
    private static List<IaItemDeCatalogo> Recortar(List<IaItemDeCatalogo> todos, IReadOnlyList<string> termos, int teto)
    {
        if (todos.Count <= teto) return todos;

        var escolhidos = new List<IaItemDeCatalogo>(teto);
        var vistos = new HashSet<Guid>();

        foreach (var item in todos)
        {
            if (escolhidos.Count >= teto) break;
            if (!IaTermos.Casa(item.TextoDeBusca, termos)) continue;
            if (vistos.Add(item.Id)) escolhidos.Add(item);
        }

        foreach (var item in todos)
        {
            if (escolhidos.Count >= teto) break;
            if (vistos.Add(item.Id)) escolhidos.Add(item);
        }

        return escolhidos;
    }
}
