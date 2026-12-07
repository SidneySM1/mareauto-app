using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;

namespace MareAuto.Infrastructure.Services.Execution;

/// <summary>
/// <b>A PORTA DO MÓDULO <c>execucao</c> PARA O MÓDULO <c>configuracoes</c></b> (PLANO §3.21, aba
/// Checklists) e a regra de checklist da OS (EXE-05; RN-25).
///
/// As Configurações NÃO escrevem em <c>ChecklistTemplate</c>/<c>ChecklistItem</c>: elas chamam
/// <see cref="ListarTemplatesAsync"/>, <see cref="SalvarTemplateAsync"/>,
/// <see cref="ArquivarTemplateAsync"/> e <see cref="RestaurarPadraoAsync"/>. Assim a validação (nome
/// único, item obrigatório, posição de pneu válida) e o <c>ActivityLog</c> ficam num lugar só.
///
/// Na OS, <see cref="ResponderAsync"/> é UPSERT por item (salvamento item a item, EXE-05) e
/// <see cref="AdicionarAoOrcamentoAsync"/> transforma o achado em item de orçamento
/// <c>Source=Checklist</c> (RN-25).
/// </summary>
public interface IChecklistService
{
    // ── Modelos (Configurações › Checklists) ──────────────────────────────

    /// <summary>Modelos da oficina com os itens carregados, na ordem de exibição.</summary>
    Task<IReadOnlyList<ChecklistTemplate>> ListarTemplatesAsync(Guid tenantId, bool apenasAtivos, CancellationToken ct);

    Task<ChecklistTemplate?> ObterTemplateAsync(Guid tenantId, Guid templateId, CancellationToken ct);

    /// <summary>
    /// Cria ou atualiza um modelo COM seus itens (a lista enviada é a lista final: item que não vem
    /// é removido, item com <c>Id</c> é atualizado, item sem <c>Id</c> é criado). Item já respondido
    /// em alguma OS não é apagado — seria apagar histórico —, e sim desativado pela remoção do
    /// modelo; o serviço devolve o aviso em <see cref="ResultadoDeTemplate.Avisos"/>.
    /// </summary>
    Task<ResultadoDeTemplate> SalvarTemplateAsync(TemplateParaSalvar pedido, CancellationToken ct);

    /// <summary>
    /// Arquiva o modelo (<c>IsActive=false</c>) em vez de excluir: os resultados já respondidos nas
    /// OS continuam fazendo sentido. Modelo nunca usado é excluído de fato.
    /// </summary>
    Task<ResultadoDeTemplate> ArquivarTemplateAsync(Guid tenantId, Guid templateId, Guid? atorId, string? atorNome,
        CancellationToken ct);

    /// <summary>
    /// "Restaurar padrão": recria os quatro modelos de <see cref="ChecklistSeedDefaults"/> que
    /// faltarem e os itens que faltarem dentro deles. Não sobrescreve o que a oficina editou.
    /// Devolve quantos itens foram criados.
    /// </summary>
    Task<int> RestaurarPadraoAsync(Guid tenantId, Guid? atorId, string? atorNome, CancellationToken ct);

    // ── Uso na OS ─────────────────────────────────────────────────────────

    /// <summary>
    /// Modelos aplicáveis à OS com os resultados já existentes e o progresso (<c>8/20</c>) —
    /// <c>GET /api/execucao/os/{osId}/checklists</c>.
    /// </summary>
    Task<IReadOnlyList<ChecklistDaOs>> DaOsAsync(Guid tenantId, Guid osId, CancellationToken ct);

    /// <summary>Resultados crus da OS (o módulo <c>os</c> mostra os do check-in na própria aba).</summary>
    Task<IReadOnlyList<ChecklistResult>> ResultadosAsync(Guid tenantId, Guid osId, CancellationToken ct);

    /// <summary>
    /// Responde um item (UPSERT por <c>(OS, item)</c>). Devolve
    /// <see cref="ResultadoDeResposta.PodeAdicionarAoOrcamento"/>, que é o que a tela usa para
    /// oferecer o botão (RN-25).
    /// </summary>
    Task<ResultadoDeResposta> ResponderAsync(RespostaDeChecklist pedido, CancellationToken ct);

    /// <summary>
    /// Todo item de modelo <c>IsRequiredOnReady</c> está respondido? É o gate de T23 quando
    /// <c>RequireChecklistOnReady</c> está ligado. Sem modelo obrigatório, devolve <c>true</c>.
    /// </summary>
    Task<bool> ObrigatoriosCompletosAsync(Guid tenantId, Guid osId, CancellationToken ct);

    /// <summary>
    /// Itens de checklist obrigatório ainda sem resposta — os motivos que o 409 de "marcar pronto"
    /// publica, em português e já com o nome do item.
    /// </summary>
    Task<IReadOnlyList<string>> PendenciasObrigatoriasAsync(Guid tenantId, Guid osId, CancellationToken ct);

    /// <summary>
    /// RN-25 — cria o item de orçamento <c>Source=Checklist</c> a partir do achado e guarda o vínculo
    /// em <c>ChecklistResult.AddedToQuoteItemId</c>. Urgência <c>Safety</c> quando o tipo de
    /// manutenção é de segurança, senão <c>Recommended</c>.
    /// </summary>
    Task<ResultadoDeResposta> AdicionarAoOrcamentoAsync(AdicionarAoOrcamento pedido, CancellationToken ct);
}

/// <summary>Modelo + resultados da OS (resposta de <c>GET …/checklists</c>).</summary>
/// <param name="Template">Modelo com os itens.</param>
/// <param name="Resultados">Resultados por <c>ChecklistItemId</c>.</param>
/// <param name="Respondidos">Quantos itens já têm resposta.</param>
/// <param name="Total">Quantos itens o modelo tem.</param>
public sealed record ChecklistDaOs(
    ChecklistTemplate Template,
    IReadOnlyDictionary<Guid, ChecklistResult> Resultados,
    int Respondidos,
    int Total)
{
    /// <summary>Progresso em texto, como a tela mostra: <c>8/20</c>.</summary>
    public string Progresso => $"{Respondidos}/{Total}";

    public bool Completo => Total == 0 || Respondidos >= Total;
}

/// <summary>Modelo a salvar (Configurações › Checklists).</summary>
/// <param name="TenantId">Oficina.</param>
/// <param name="TemplateId">Nulo = criar.</param>
/// <param name="Nome">Nome único por oficina.</param>
/// <param name="Tipo">`CheckIn` ou `Inspection`.</param>
/// <param name="Padrao">Sugerido por padrão na OS.</param>
/// <param name="ExigidoNoPronto">Entra no gate de T23.</param>
/// <param name="Ativo">Modelo ativo.</param>
/// <param name="Ordem">Ordem de exibição.</param>
/// <param name="Itens">Lista final de itens.</param>
/// <param name="AtorId">Quem salvou.</param>
/// <param name="AtorNome">Nome de quem salvou.</param>
public sealed record TemplateParaSalvar(
    Guid TenantId,
    Guid? TemplateId,
    string Nome,
    ChecklistKind Tipo,
    bool Padrao,
    bool ExigidoNoPronto,
    bool Ativo,
    int Ordem,
    IReadOnlyList<ItemParaSalvar> Itens,
    Guid? AtorId = null,
    string? AtorNome = null);

/// <summary>Item de um modelo a salvar.</summary>
/// <param name="Id">Nulo = criar.</param>
/// <param name="Label">Rótulo.</param>
/// <param name="Grupo">Agrupador.</param>
/// <param name="Ordem">Ordem.</param>
/// <param name="MaintenanceTypeId">Tipo de manutenção vinculado.</param>
/// <param name="SuggestedCatalogItemId">Serviço do catálogo sugerido.</param>
/// <param name="PosicaoDePneu">`FL`, `FR`, `RL`, `RR`, `SPARE`.</param>
public sealed record ItemParaSalvar(
    Guid? Id,
    string Label,
    string? Grupo,
    int Ordem,
    Guid? MaintenanceTypeId = null,
    Guid? SuggestedCatalogItemId = null,
    string? PosicaoDePneu = null);

/// <summary>Resultado de uma operação de modelo.</summary>
public sealed record ResultadoDeTemplate(
    bool Ok,
    ChecklistTemplate? Template,
    IReadOnlyList<string> Avisos,
    ExecucaoErro? Erro = null)
{
    public static ResultadoDeTemplate Falha(ExecucaoErro erro) => new(false, null, [], erro);
}

/// <summary>Resposta de um item (API §9: <c>{estado, nota?, twiOk?, pressaoPsi?}</c>).</summary>
public sealed record RespostaDeChecklist(
    Guid TenantId,
    Guid OsId,
    Guid TemplateId,
    Guid ItemId,
    ChecklistState Estado,
    Guid? AtorId,
    string? AtorNome = null,
    string? Nota = null,
    bool? TwiOk = null,
    short? PressaoPsi = null);

/// <summary>"Adicionar ao orçamento" a partir de um resultado (RN-25).</summary>
public sealed record AdicionarAoOrcamento(
    Guid TenantId,
    Guid OsId,
    Guid ResultadoId,
    Guid? AtorId,
    string? AtorNome = null,
    Guid? ServicoDoCatalogoId = null,
    decimal? Quantidade = null);

/// <summary>
/// Resultado de uma resposta de checklist.
/// </summary>
/// <param name="Ok">Deu certo.</param>
/// <param name="Resultado">Resultado gravado.</param>
/// <param name="PodeAdicionarAoOrcamento">Achado com vínculo e ainda sem item criado (RN-25).</param>
/// <param name="QuoteItemId">Item de orçamento criado por <c>AdicionarAoOrcamentoAsync</c>.</param>
/// <param name="Erro">Erro de negócio.</param>
public sealed record ResultadoDeResposta(
    bool Ok,
    ChecklistResult? Resultado,
    bool PodeAdicionarAoOrcamento = false,
    Guid? QuoteItemId = null,
    ExecucaoErro? Erro = null)
{
    public static ResultadoDeResposta Falha(ExecucaoErro erro) => new(false, null, Erro: erro);
}
