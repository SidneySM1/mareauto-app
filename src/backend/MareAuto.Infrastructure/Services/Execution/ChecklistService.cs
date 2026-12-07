using MareAuto.Domain.Abstractions;
using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;
using MareAuto.Domain.Events;
using MareAuto.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace MareAuto.Infrastructure.Services.Execution;

/// <summary>
/// <see cref="IChecklistService"/> — modelos de checklist e as respostas na OS (EXE-05; RN-25).
///
/// Duas escolhas de produto que estão no código:
/// <list type="number">
///   <item><b>Arquivar em vez de excluir</b>: um item já respondido em OS antiga é histórico — a
///   inspeção que o cliente assinou. Modelo em uso vira <c>IsActive=false</c> e sai das listas novas;
///   modelo nunca usado é excluído de fato, para a oficina não acumular lixo da experimentação
///   inicial.</item>
///   <item><b>Preço vem do catálogo, nunca do mecânico</b> (RN-09/RN-10): ao adicionar o achado ao
///   orçamento, o serviço lê o serviço do catálogo e calcula hora × minutos quando o preço é por
///   hora. Sem catálogo vinculado, o item entra com preço zero e <c>Pending</c> — quem precifica é o
///   orçamento, no balcão.</item>
/// </list>
/// </summary>
public sealed class ChecklistService : IChecklistService
{
    private readonly AppDbContext _db;
    private readonly IUnitOfWork _uow;
    private readonly IActivityLogger _log;
    private readonly ExecucaoBridge _orcamento;

    public ChecklistService(AppDbContext db, IUnitOfWork uow, IActivityLogger log, ExecucaoBridge orcamento)
    {
        _db = db;
        _uow = uow;
        _log = log;
        _orcamento = orcamento;
    }

    // ───────────────────────── modelos ─────────────────────────

    public async Task<IReadOnlyList<ChecklistTemplate>> ListarTemplatesAsync(Guid tenantId, bool apenasAtivos,
        CancellationToken ct)
    {
        var consulta = _db.ChecklistTemplates.AsNoTracking()
            .Include(t => t.Items)
            .Where(t => t.TenantId == tenantId);
        if (apenasAtivos) consulta = consulta.Where(t => t.IsActive);

        var lista = await consulta.OrderBy(t => t.SortOrder).ThenBy(t => t.Name).ToListAsync(ct);
        foreach (var t in lista)
            t.Items = t.Items.OrderBy(i => i.SortOrder).ThenBy(i => i.Label).ToList();
        return lista;
    }

    public async Task<ChecklistTemplate?> ObterTemplateAsync(Guid tenantId, Guid templateId, CancellationToken ct)
    {
        var t = await _db.ChecklistTemplates.AsNoTracking().Include(x => x.Items)
            .FirstOrDefaultAsync(x => x.Id == templateId && x.TenantId == tenantId, ct);
        if (t is not null) t.Items = t.Items.OrderBy(i => i.SortOrder).ThenBy(i => i.Label).ToList();
        return t;
    }

    public async Task<ResultadoDeTemplate> SalvarTemplateAsync(TemplateParaSalvar pedido, CancellationToken ct)
    {
        var nome = pedido.Nome?.Trim();
        if (string.IsNullOrWhiteSpace(nome))
            return ResultadoDeTemplate.Falha(ExecucaoErro.Invalido("Dê um nome ao checklist."));

        var itens = pedido.Itens?.Where(i => !string.IsNullOrWhiteSpace(i.Label)).ToList() ?? [];
        if (itens.Count == 0)
            return ResultadoDeTemplate.Falha(ExecucaoErro.Invalido("Um checklist precisa de pelo menos um item."));

        var posicaoInvalida = itens.FirstOrDefault(i =>
            !string.IsNullOrWhiteSpace(i.PosicaoDePneu) &&
            !ChecklistItem.PosicoesDePneu.Contains(i.PosicaoDePneu!, StringComparer.OrdinalIgnoreCase));
        if (posicaoInvalida is not null)
            return ResultadoDeTemplate.Falha(ExecucaoErro.Invalido(
                $"Posição de pneu inválida em \"{posicaoInvalida.Label}\". Use FL, FR, RL, RR ou SPARE."));

        var duplicado = await _db.ChecklistTemplates.AnyAsync(t =>
            t.TenantId == pedido.TenantId && t.Name.ToLower() == nome.ToLower() && t.Id != pedido.TemplateId, ct);
        if (duplicado)
            return ResultadoDeTemplate.Falha(ExecucaoErro.Invalido("Já existe um checklist com este nome."));

        ChecklistTemplate template;
        var avisos = new List<string>();
        var criando = pedido.TemplateId is null;

        if (criando)
        {
            template = new ChecklistTemplate { TenantId = pedido.TenantId };
            _db.ChecklistTemplates.Add(template);
        }
        else
        {
            var existente = await _db.ChecklistTemplates.Include(t => t.Items)
                .FirstOrDefaultAsync(t => t.Id == pedido.TemplateId && t.TenantId == pedido.TenantId, ct);
            if (existente is null)
                return ResultadoDeTemplate.Falha(ExecucaoErro.NaoAchou("Checklist não encontrado."));
            template = existente;
        }

        template.Name = Corta(nome, 120)!;
        template.Kind = pedido.Tipo;
        template.IsDefault = pedido.Padrao;
        template.IsRequiredOnReady = pedido.ExigidoNoPronto;
        template.IsActive = pedido.Ativo;
        template.SortOrder = pedido.Ordem;

        // Lista enviada é a lista final: o que não vem some, o que tem Id é atualizado.
        var atuais = template.Items.ToList();
        var mantidos = new HashSet<Guid>();

        foreach (var item in itens)
        {
            var alvo = item.Id is { } id ? atuais.FirstOrDefault(a => a.Id == id) : null;
            if (alvo is null)
            {
                alvo = new ChecklistItem { TenantId = pedido.TenantId, TemplateId = template.Id };
                template.Items.Add(alvo);
            }
            alvo.Label = Corta(item.Label, 120)!;
            alvo.Group = Corta(item.Grupo, 60);
            alvo.SortOrder = item.Ordem;
            alvo.MaintenanceTypeId = item.MaintenanceTypeId;
            alvo.SuggestedCatalogItemId = item.SuggestedCatalogItemId;
            alvo.TirePosition = string.IsNullOrWhiteSpace(item.PosicaoDePneu)
                ? null
                : item.PosicaoDePneu!.Trim().ToUpperInvariant();
            mantidos.Add(alvo.Id);
        }

        var removidos = atuais.Where(a => !mantidos.Contains(a.Id)).ToList();
        if (removidos.Count > 0)
        {
            var idsRemovidos = removidos.Select(r => r.Id).ToList();
            var respondidos = await _db.ChecklistResults
                .Where(r => r.TenantId == pedido.TenantId && idsRemovidos.Contains(r.ChecklistItemId))
                .Select(r => r.ChecklistItemId)
                .Distinct()
                .ToListAsync(ct);

            foreach (var item in removidos)
            {
                if (respondidos.Contains(item.Id))
                {
                    // Apagar levaria embora a resposta de uma OS já fechada: o item sai do modelo
                    // novo mas a linha fica, para o histórico continuar legível.
                    avisos.Add($"\"{item.Label}\" já foi respondido em alguma OS e saiu do modelo, mas o histórico foi preservado.");
                    template.Items.Remove(item);
                    _db.ChecklistItems.Remove(item);
                    continue;
                }
                template.Items.Remove(item);
                _db.ChecklistItems.Remove(item);
            }
        }

        _log.Log(pedido.TenantId, pedido.AtorId, pedido.AtorNome ?? "Usuário",
            ExecucaoEventKeys.EntidadeChecklistTemplate, template.Id,
            criando ? "execucao.checklist_criado" : "execucao.checklist_editado",
            new { nome = template.Name, tipo = template.Kind.ToString(), itens = itens.Count, exigidoNoPronto = template.IsRequiredOnReady });

        await _uow.CommitAsync(ct);
        return new ResultadoDeTemplate(true, template, avisos);
    }

    public async Task<ResultadoDeTemplate> ArquivarTemplateAsync(Guid tenantId, Guid templateId, Guid? atorId,
        string? atorNome, CancellationToken ct)
    {
        var template = await _db.ChecklistTemplates.Include(t => t.Items)
            .FirstOrDefaultAsync(t => t.Id == templateId && t.TenantId == tenantId, ct);
        if (template is null) return ResultadoDeTemplate.Falha(ExecucaoErro.NaoAchou("Checklist não encontrado."));

        var usado = await _db.ChecklistResults.AnyAsync(r => r.TenantId == tenantId && r.ChecklistTemplateId == templateId, ct);
        var avisos = new List<string>();

        if (usado)
        {
            template.IsActive = false;
            avisos.Add("O checklist já foi usado em OS: foi arquivado, e as respostas antigas continuam no histórico.");
        }
        else
        {
            _db.ChecklistItems.RemoveRange(template.Items);
            _db.ChecklistTemplates.Remove(template);
        }

        _log.Log(tenantId, atorId, atorNome ?? "Usuário", ExecucaoEventKeys.EntidadeChecklistTemplate, templateId,
            usado ? "execucao.checklist_arquivado" : "execucao.checklist_excluido",
            new { nome = template.Name });

        await _uow.CommitAsync(ct);
        return new ResultadoDeTemplate(true, usado ? template : null, avisos);
    }

    public async Task<int> RestaurarPadraoAsync(Guid tenantId, Guid? atorId, string? atorNome, CancellationToken ct)
    {
        var criados = await GarantirPadroesAsync(_db, tenantId, ct);
        if (criados > 0)
            _log.Log(tenantId, atorId, atorNome ?? "Usuário", ExecucaoEventKeys.EntidadeChecklistTemplate,
                Guid.Empty, "execucao.checklist_padrao_restaurado", new { itens = criados });

        await _uow.CommitAsync(ct);
        return criados;
    }

    /// <summary>
    /// Cria os modelos e itens padrão que faltam. É o corpo COMPARTILHADO pelo seed por tenant
    /// (<c>SeedData.Execucao.cs</c>) e pelo "Restaurar padrão" — uma rotina, dois lugares, mesmo
    /// resultado. Estático e sem <c>IUnitOfWork</c> porque o seed roda fora do escopo de DI.
    /// </summary>
    public static async Task<int> GarantirPadroesAsync(AppDbContext db, Guid tenantId, CancellationToken ct)
    {
        var tipos = await db.MaintenanceTypes.IgnoreQueryFilters().AsNoTracking()
            .Where(t => t.TenantId == tenantId)
            .Select(t => new { t.Code, t.Id })
            .ToListAsync(ct);
        var porCodigo = tipos
            .GroupBy(t => t.Code, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First().Id, StringComparer.OrdinalIgnoreCase);

        var existentes = await db.ChecklistTemplates.IgnoreQueryFilters()
            .Include(t => t.Items)
            .Where(t => t.TenantId == tenantId)
            .ToListAsync(ct);

        var criados = 0;

        var novos = ChecklistSeedDefaults.ModelosFaltantes(tenantId, existentes.Select(t => t.Name), porCodigo);
        foreach (var t in novos)
        {
            db.ChecklistTemplates.Add(t);
            criados += t.Items.Count;
        }

        // Modelo padrão que já existe pode ter perdido item (a oficina apagou, ou o padrão cresceu).
        foreach (var template in existentes.Where(t => t.IsSystemDefault))
        {
            var faltantes = ChecklistSeedDefaults.ItensFaltantes(template, template.Items.Select(i => i.Label), porCodigo);
            foreach (var item in faltantes)
            {
                db.ChecklistItems.Add(item);
                criados++;
            }
        }

        if (novos.Count > 0 || criados > 0) await db.SaveChangesAsync(ct);
        return criados;
    }

    // ───────────────────────── uso na OS ─────────────────────────

    public async Task<IReadOnlyList<ChecklistDaOs>> DaOsAsync(Guid tenantId, Guid osId, CancellationToken ct)
    {
        var templates = await ListarTemplatesAsync(tenantId, apenasAtivos: true, ct);
        if (templates.Count == 0) return [];

        var resultados = await _db.ChecklistResults.AsNoTracking()
            .Where(r => r.TenantId == tenantId && r.ServiceOrderId == osId)
            .ToListAsync(ct);

        return templates.Select(t =>
        {
            var doTemplate = resultados
                .Where(r => r.ChecklistTemplateId == t.Id)
                .GroupBy(r => r.ChecklistItemId)
                .ToDictionary(g => g.Key, g => g.OrderByDescending(r => r.CheckedAt).First());
            var respondidos = doTemplate.Values.Count(r => r.Respondido);
            return new ChecklistDaOs(t, doTemplate, respondidos, t.Items.Count);
        }).ToList();
    }

    public async Task<IReadOnlyList<ChecklistResult>> ResultadosAsync(Guid tenantId, Guid osId, CancellationToken ct) =>
        await _db.ChecklistResults.AsNoTracking()
            .Where(r => r.TenantId == tenantId && r.ServiceOrderId == osId)
            .OrderBy(r => r.CheckedAt)
            .ToListAsync(ct);

    public async Task<ResultadoDeResposta> ResponderAsync(RespostaDeChecklist pedido, CancellationToken ct)
    {
        var os = await _db.ServiceOrders.AsNoTracking()
            .FirstOrDefaultAsync(o => o.Id == pedido.OsId && o.TenantId == pedido.TenantId, ct);
        if (os is null) return ResultadoDeResposta.Falha(ExecucaoErro.NaoAchou("OS não encontrada."));
        if (!os.EstaAberta)
            return ResultadoDeResposta.Falha(ExecucaoErro.Operacao("Esta OS está encerrada: o checklist não pode mais ser alterado."));

        var item = await _db.ChecklistItems.AsNoTracking()
            .FirstOrDefaultAsync(i => i.Id == pedido.ItemId && i.TemplateId == pedido.TemplateId && i.TenantId == pedido.TenantId, ct);
        if (item is null) return ResultadoDeResposta.Falha(ExecucaoErro.NaoAchou("Item de checklist não encontrado."));

        if (pedido.PressaoPsi is { } psi && (psi < 5 || psi > 120))
            return ResultadoDeResposta.Falha(ExecucaoErro.Invalido("A pressão deve ficar entre 5 e 120 PSI."));

        var resultado = await _db.ChecklistResults
            .FirstOrDefaultAsync(r => r.TenantId == pedido.TenantId && r.ServiceOrderId == pedido.OsId
                                      && r.ChecklistItemId == pedido.ItemId, ct);

        if (resultado is null)
        {
            resultado = new ChecklistResult
            {
                TenantId = pedido.TenantId,
                ServiceOrderId = pedido.OsId,
                ChecklistTemplateId = pedido.TemplateId,
                ChecklistItemId = pedido.ItemId,
            };
            _db.ChecklistResults.Add(resultado);
        }

        resultado.State = pedido.Estado;
        resultado.Note = Corta(pedido.Nota, 300);
        resultado.TwiOk = pedido.TwiOk;
        resultado.PressurePsi = pedido.PressaoPsi;
        resultado.CheckedById = pedido.AtorId;
        resultado.CheckedAt = DateTime.UtcNow;

        _log.Log(pedido.TenantId, pedido.AtorId, pedido.AtorNome ?? "Usuário",
            ExecucaoEventKeys.EntidadeChecklistResult, resultado.Id, "execucao.checklist_respondido",
            new { osId = os.Id, osNumero = os.Number, item = item.Label, estado = pedido.Estado.ToString(), nota = resultado.Note });

        await _uow.CommitAsync(ct);

        return new ResultadoDeResposta(true, resultado,
            PodeAdicionarAoOrcamento: resultado.EhAchado && item.PodeVirarOrcamento && resultado.AddedToQuoteItemId is null);
    }

    public async Task<bool> ObrigatoriosCompletosAsync(Guid tenantId, Guid osId, CancellationToken ct) =>
        (await PendenciasObrigatoriasAsync(tenantId, osId, ct)).Count == 0;

    public async Task<IReadOnlyList<string>> PendenciasObrigatoriasAsync(Guid tenantId, Guid osId, CancellationToken ct)
    {
        var obrigatorios = await _db.ChecklistItems.AsNoTracking()
            .Where(i => i.TenantId == tenantId)
            .Join(_db.ChecklistTemplates.AsNoTracking().Where(t => t.TenantId == tenantId && t.IsRequiredOnReady && t.IsActive),
                i => i.TemplateId, t => t.Id, (i, t) => new { i.Id, i.Label, Modelo = t.Name, i.SortOrder })
            .OrderBy(x => x.Modelo).ThenBy(x => x.SortOrder)
            .ToListAsync(ct);

        if (obrigatorios.Count == 0) return [];

        var respondidos = await _db.ChecklistResults.AsNoTracking()
            .Where(r => r.TenantId == tenantId && r.ServiceOrderId == osId && r.State != ChecklistState.NotChecked)
            .Select(r => r.ChecklistItemId)
            .ToListAsync(ct);

        return obrigatorios
            .Where(o => !respondidos.Contains(o.Id))
            .Select(o => $"checklist {o.Modelo}: {o.Label}")
            .ToList();
    }

    public Task<ResultadoDeResposta> AdicionarAoOrcamentoAsync(AdicionarAoOrcamento pedido, CancellationToken ct) =>
        TransacaoDoPatio.NaTransacaoAsync(_db, () => AdicionarAoOrcamentoInternoAsync(pedido, ct), r => r.Ok, ct);

    private async Task<ResultadoDeResposta> AdicionarAoOrcamentoInternoAsync(AdicionarAoOrcamento pedido, CancellationToken ct)
    {
        var resultado = await _db.ChecklistResults
            .FirstOrDefaultAsync(r => r.Id == pedido.ResultadoId && r.ServiceOrderId == pedido.OsId
                                      && r.TenantId == pedido.TenantId, ct);
        if (resultado is null) return ResultadoDeResposta.Falha(ExecucaoErro.NaoAchou("Resultado de checklist não encontrado."));
        if (resultado.AddedToQuoteItemId is not null)
            return ResultadoDeResposta.Falha(ExecucaoErro.Operacao("Este achado já foi adicionado ao orçamento."));
        if (!resultado.EhAchado)
            return ResultadoDeResposta.Falha(ExecucaoErro.Operacao(
                "Só itens marcados como Atenção ou Trocar podem virar item do orçamento."));

        var item = await _db.ChecklistItems.AsNoTracking()
            .FirstOrDefaultAsync(i => i.Id == resultado.ChecklistItemId && i.TenantId == pedido.TenantId, ct);
        if (item is null) return ResultadoDeResposta.Falha(ExecucaoErro.NaoAchou("Item de checklist não encontrado."));

        var os = await _db.ServiceOrders.FirstOrDefaultAsync(o => o.Id == pedido.OsId && o.TenantId == pedido.TenantId, ct);
        if (os is null) return ResultadoDeResposta.Falha(ExecucaoErro.NaoAchou("OS não encontrada."));

        var quote = await _orcamento.QuoteVigenteAsync(pedido.TenantId, pedido.OsId, ct);
        if (quote is null)
            return ResultadoDeResposta.Falha(ExecucaoErro.Operacao(
                "Esta OS ainda não tem orçamento. Abra o orçamento antes de adicionar o achado do checklist."));

        // Serviço do catálogo: o informado pelo usuário vence o sugerido pelo item do modelo.
        var servicoId = pedido.ServicoDoCatalogoId ?? item.SuggestedCatalogItemId;
        var servico = servicoId is { } id
            ? await _db.ServiceCatalogItems.AsNoTracking().FirstOrDefaultAsync(s => s.Id == id && s.TenantId == pedido.TenantId, ct)
            : null;

        var settings = await _db.TenantSettings.AsNoTracking().FirstOrDefaultAsync(s => s.TenantId == pedido.TenantId, ct);

        // RN-25: urgência de segurança quando o tipo de manutenção é de segurança.
        var criticidade = item.MaintenanceTypeId is { } tipoId
            ? await _db.MaintenanceTypes.AsNoTracking()
                .Where(t => t.Id == tipoId && t.TenantId == pedido.TenantId)
                .Select(t => (MaintenanceCriticality?)t.Criticality)
                .FirstOrDefaultAsync(ct)
            : null;
        var urgencia = criticidade == MaintenanceCriticality.Safety ? "Safety" : "Recommended";

        var quantidade = pedido.Quantidade is > 0 ? pedido.Quantidade!.Value : 1m;
        var preco = PrecoDoServico(servico, settings);

        // RN-14: durante a execução o item adicional entra no round seguinte e marca a OS com
        // orçamento pendente; antes disso, entra no round corrente.
        var emExecucao = os.Status is ServiceOrderStatus.InProgress or ServiceOrderStatus.WaitingParts;
        var round = emExecucao ? quote.CurrentRound + 1 : quote.CurrentRound;

        var itensAtuais = await _orcamento.ItensAsync(pedido.TenantId, pedido.OsId, ct);
        var ordem = itensAtuais.Count == 0 ? 10 : itensAtuais.Max(i => i.Ordem) + 10;

        var descricao = servico?.Name ?? item.Label;
        var explicacao = resultado.State == ChecklistState.Replace
            ? $"Verificado no checklist: {item.Label} precisa de troca."
            : $"Verificado no checklist: {item.Label} requer atenção.";
        if (!string.IsNullOrWhiteSpace(resultado.Note)) explicacao += $" {resultado.Note!.Trim()}";

        var novoItemId = await _orcamento.InserirItemDeChecklistAsync(pedido.TenantId, new ExecucaoBridge.NovoItemDeChecklist(
            QuoteId: quote.Id,
            Round: round,
            Tipo: "Labor",
            Descricao: descricao,
            Explicacao: explicacao,
            Urgencia: urgencia,
            Quantidade: quantidade,
            PrecoUnitario: preco,
            MinutosEstimados: servico?.StandardMinutes,
            ServiceCatalogItemId: servico?.Id,
            MaintenanceTypeId: item.MaintenanceTypeId ?? servico?.MaintenanceTypeId,
            GarantiaDias: servico?.WarrantyDays,
            GarantiaKm: servico?.WarrantyKm,
            Ordem: ordem), DateTime.UtcNow, ct);

        if (novoItemId is null)
            return ResultadoDeResposta.Falha(ExecucaoErro.Operacao(
                "Não foi possível criar o item no orçamento. Abra a aba Orçamento e adicione o serviço."));

        resultado.AddedToQuoteItemId = novoItemId;

        // RN-14: round novo significa decisão pendente do cliente.
        if (emExecucao) os.HasPendingQuote = true;

        _log.Log(pedido.TenantId, pedido.AtorId, pedido.AtorNome ?? "Usuário",
            ExecucaoEventKeys.EntidadeChecklistResult, resultado.Id, "execucao.checklist_virou_orcamento",
            new { osId = os.Id, osNumero = os.Number, item = item.Label, quoteItemId = novoItemId, round, urgencia, preco });

        await _uow.CommitAsync(ct);
        return new ResultadoDeResposta(true, resultado, false, novoItemId);
    }

    /// <summary>
    /// RN-09 — mão de obra por hora usa <c>DefaultHourlyRate</c> × minutos/60 no momento de adicionar
    /// (depois o item é editável no orçamento). Preço fixo vai direto.
    /// </summary>
    public static decimal PrecoDoServico(ServiceCatalogItem? servico, TenantSettings? settings)
    {
        if (servico is null) return 0m;
        if (servico.PriceType == PriceType.Fixed) return servico.Price;

        var hora = servico.HourlyRate ?? settings?.DefaultHourlyRate ?? 0m;
        var minutos = servico.StandardMinutes > 0 ? servico.StandardMinutes : 60;
        return Math.Round(hora * minutos / 60m, 2, MidpointRounding.AwayFromZero);
    }

    private static string? Corta(string? valor, int max)
    {
        if (string.IsNullOrWhiteSpace(valor)) return null;
        var limpo = valor.Trim();
        return limpo.Length <= max ? limpo : limpo[..max];
    }
}
