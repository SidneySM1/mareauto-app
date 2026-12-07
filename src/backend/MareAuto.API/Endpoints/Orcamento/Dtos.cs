using MareAuto.Domain.Enums;

namespace MareAuto.API.Endpoints.Orcamento;

// ═══════════════════════════════ respostas ═══════════════════════════════

/// <summary>
/// Totais do orçamento (API §8). Nomes iguais aos da <c>TotalsBar</c> do front: o componente
/// recebe este objeto inteiro e não precisa recalcular nada na tela.
/// </summary>
public sealed record TotaisDoOrcamento(
    decimal MaoDeObra,
    decimal Pecas,
    decimal Taxas,
    decimal Terceiros,
    decimal Descontos,
    decimal Total,
    decimal Aprovado,
    decimal Bruto,
    decimal PercentualDesconto,
    decimal LimiteDescontoPercent,
    bool DescontoAcimaDoLimite);

/// <summary>Uma linha do orçamento como a tela interna a vê (API §8).</summary>
public sealed record ItemDoOrcamento(
    Guid Id,
    int Round,
    QuoteItemType Tipo,
    string TipoRotulo,
    QuoteItemSource Origem,
    string OrigemRotulo,
    string Descricao,
    string? Explicacao,
    decimal Quantidade,
    decimal PrecoUnitario,
    decimal Desconto,
    decimal Total,
    int? Minutos,
    Urgency Urgencia,
    string UrgenciaRotulo,
    ApprovalStatus Aprovacao,
    string AprovacaoRotulo,
    DateTime? AprovadoEm,
    bool SegurancaConfirmada,
    ExecutionStatus Execucao,
    string ExecucaoRotulo,
    BlockReason? MotivoBloqueio,
    string? MotivoBloqueioRotulo,
    string? MotivoNaoExecutado,
    DateTime? ConcluidoEm,
    PartSourcing? OrigemPeca,
    string? OrigemPecaRotulo,
    Guid? ServicoId,
    Guid? PecaId,
    Guid? KitId,
    Guid? FornecedorId,
    string? FornecedorNome,
    decimal? Custo,
    DateTime? PrevisaoRetorno,
    Guid? ExecutorId,
    int? GarantiaDias,
    int? GarantiaKm,
    bool CobertoPorGarantia,
    int Fotos,
    uint? RowVersion);

/// <summary>Orçamento (uma versão) com o que a tela mostra no cabeçalho.</summary>
public sealed record OrcamentoDaOs(
    Guid Id,
    int Versao,
    QuoteStatus Status,
    string StatusRotulo,
    bool Estimativa,
    int Round,
    decimal Total,
    decimal TotalAprovado,
    DateTime? ValidoAte,
    DateTime? EnviadoEm,
    DateTime? DecididoEm,
    DecisionChannel? CanalDecisao,
    string? CanalDecisaoRotulo,
    QuoteRejectionReason? MotivoRecusa,
    string? MotivoRecusaRotulo,
    string? ObservacaoRecusa,
    DateTime? LembreteEnviadoEm,
    bool RoundPendente,
    bool Vencido,
    string? Observacoes,
    string? LinkAprovacao,
    DateTime CriadoEm,
    uint? RowVersion);

/// <summary>
/// <c>GET /api/os/{osId}/orcamento</c>. Os nomes <c>orcamento</c>, <c>versoesOrcamento</c> e
/// <c>itens</c> são os MESMOS que o detalhe da OS usa no front (<c>aninharDetalhe</c> em
/// <c>lib/api/os.ts</c>): a aba Orçamento e o resumo da OS leem a mesma forma.
/// </summary>
public sealed record OrcamentoResposta(
    OrcamentoDaOs? Orcamento,
    IReadOnlyList<OrcamentoDaOs> VersoesOrcamento,
    IReadOnlyList<ItemDoOrcamento> Itens,
    TotaisDoOrcamento Totais,
    ServiceOrderStatus StatusOs,
    string StatusOsRotulo,
    bool PodeEditar,
    bool PodeEnviar,
    bool TemRoundPendente,
    int ValidadePadraoDias,
    IReadOnlyList<int> ValidadesSugeridas,
    decimal SinalPercentual,
    uint? OsRowVersion);

/// <summary>Resposta das rotas que inserem linha (API §8 devolve itens + totais + rowVersion da quote).</summary>
public sealed record ItensCriadosResposta(
    IReadOnlyList<ItemDoOrcamento> Itens,
    TotaisDoOrcamento Totais,
    uint? QuoteRowVersion);

/// <summary>Resposta de <c>POST …/enviar</c> e <c>POST …/round/enviar</c>.</summary>
public sealed record EnvioResposta(OrcamentoDaOs Quote, string LinkAprovacao, MensagemEnfileirada? Mensagem,
    string? Transicao, ServiceOrderStatus StatusOs, string StatusOsRotulo);

public sealed record MensagemEnfileirada(Guid? OutboxId, string Status);

/// <summary>Resposta das decisões (manual, balcão e estimativa confirmada).</summary>
public sealed record DecisaoResposta(
    QuoteStatus Resultado,
    string ResultadoRotulo,
    decimal TotalAprovado,
    OrcamentoDaOs Quote,
    IReadOnlyList<ItemDoOrcamento> Itens,
    TotaisDoOrcamento Totais,
    ServiceOrderStatus StatusOs,
    string StatusOsRotulo,
    string? Transicao,
    Guid? AceiteId,
    string? Hash,
    IReadOnlyList<string> Eventos);

/// <summary>Sugestão da IA (IA-02). <c>fallback</c> avisa que a lista veio do catálogo, não da IA.</summary>
public sealed record SugestaoResposta(IReadOnlyList<ItemSugeridoResposta> Itens, string? Observacoes,
    bool Fallback, string? Motivo);

public sealed record ItemSugeridoResposta(string Tipo, string Descricao, Guid? CatalogoId, string? Codigo,
    decimal Quantidade, decimal? PrecoUnitario, int? Minutos, Urgency Urgencia, string UrgenciaRotulo,
    string? Justificativa);

// ═══════════════════════════════ requisições ═══════════════════════════════

public sealed record CriarOrcamentoRequest(bool? Estimativa, uint? RowVersion);

/// <summary>
/// <c>POST …/itens</c> (API §8): catálogo (<c>servicoId</c>/<c>pecaId</c>), kit (<c>kitId</c>),
/// avulso (<c>descricao</c> + <c>precoUnitario</c>) ou terceiro (<c>tipo: "ThirdParty"</c>).
/// </summary>
public sealed record NovoItemRequest(
    QuoteItemType? Tipo,
    Guid? ServicoId,
    Guid? PecaId,
    Guid? KitId,
    string? Descricao,
    decimal? Quantidade,
    decimal? PrecoUnitario,
    int? Minutos,
    Urgency? Urgencia,
    string? Explicacao,
    PartSourcing? OrigemPeca,
    Guid? FornecedorId,
    decimal? Custo,
    DateTime? PrevisaoRetorno,
    bool? SalvarNoCatalogo,
    QuoteItemSource? Origem,
    bool? CobertoPorGarantia,
    uint? RowVersion);

public sealed record EditarItemRequest(
    decimal? Quantidade,
    decimal? PrecoUnitario,
    decimal? Desconto,
    Urgency? Urgencia,
    string? Explicacao,
    string? Descricao,
    int? Minutos,
    PartSourcing? OrigemPeca,
    Guid? FornecedorId,
    decimal? Custo,
    DateTime? PrevisaoRetorno,
    Guid? ExecutorId,
    int? GarantiaDias,
    int? GarantiaKm,
    uint? RowVersion);

/// <summary><c>PUT …/desconto</c>: <c>tipo</c> é <c>"percentual"</c> ou <c>"valor"</c>.</summary>
public sealed record DescontoRequest(string? Tipo, decimal Valor, uint? RowVersion);

public sealed record EnviarRequest(int? ValidadeDias, DestinatarioRequest? Destinatario, string? Mensagem, uint? RowVersion);

public sealed record DestinatarioRequest(string? Telefone, Guid? ContatoId);

public sealed record RenovarValidadeRequest(int? Dias, uint? RowVersion);

public sealed record NovaVersaoRequest(uint? RowVersion);

public sealed record DecisaoItemRequest(Guid ItemId, ApprovalStatus Status, bool? ConfirmacaoSeguranca);

/// <summary><c>POST …/aprovacao-manual</c> (API §8).</summary>
public sealed record AprovacaoManualRequest(
    IReadOnlyList<DecisaoItemRequest>? Decisoes,
    DecisionChannel? Canal,
    string? NomeAprovador,
    Guid? EvidenciaAnexoId,
    QuoteRejectionReason? MotivoRecusa,
    string? ObservacaoRecusa,
    uint? RowVersion);

/// <summary><c>POST …/aprovar-no-balcao</c>: o corpo do público mais a assinatura na tela.</summary>
public sealed record AprovacaoNoBalcaoRequest(
    IReadOnlyList<DecisaoItemRequest>? Decisoes,
    IReadOnlyList<Guid>? ConfirmacaoSegurancaItens,
    string? Nome,
    bool? AceiteTermo,
    string? AssinaturaBase64,
    QuoteRejectionReason? MotivoRecusaTotal,
    string? ObservacaoRecusa,
    uint? RowVersion);

public sealed record ConfirmarEstimativaRequest(uint? RowVersion);

// ═══════════════════════════════ público (API §8.1) ═══════════════════════════════

public sealed record OficinaPublicaOrcamento(string Nome, string? Telefone, string? LogoUrl, string? Endereco);

public sealed record VeiculoPublicoOrcamento(string Marca, string Modelo, string? Versao, int? Ano,
    string? PlacaFormatada, string? ImagemUrl, string? LogoUrl);

public sealed record ItemPublico(
    Guid Id,
    string Descricao,
    string? Explicacao,
    decimal Quantidade,
    decimal PrecoUnitario,
    decimal Total,
    Urgency Urgencia,
    string UrgenciaRotulo,
    ApprovalStatus Aprovacao,
    string AprovacaoRotulo,
    int Round,
    bool BloqueadoParaDecisao,
    IReadOnlyList<string> Fotos);

public sealed record GruposPublicos(IReadOnlyList<ItemPublico> RecomendadoAgora, IReadOnlyList<ItemPublico> PodeEsperar);

public sealed record QuotePublica(
    int Versao,
    QuoteStatus Status,
    string StatusRotulo,
    DateTime? ValidaAte,
    bool Estimativa,
    int Round,
    GruposPublicos Grupos,
    TotaisPublicos Totais);

public sealed record TotaisPublicos(decimal Total, decimal Aprovado, decimal Selecionavel, decimal Descontos);

public sealed record SinalPublico(decimal Percentual, decimal Valor, string? PixCopiaECola, string? PixQrSvg);

public sealed record FotoPublicaOrcamento(string Url, string? Legenda);

/// <summary><c>GET /api/public/os/{token}/orcamento</c> (API §8.1).</summary>
public sealed record OrcamentoPublicoResposta(
    string Estado,
    OficinaPublicaOrcamento Oficina,
    VeiculoPublicoOrcamento? Veiculo,
    int OsNumero,
    QuotePublica? Quote,
    IReadOnlyList<FotoPublicaOrcamento> Fotos,
    SinalPublico? Sinal,
    string? NomeSugerido,
    string ConsentimentoTexto,
    string TextoConfirmacaoSeguranca,
    IReadOnlyList<MotivoRecusaOpcao> MotivosDeRecusa,
    bool PodePedirAtualizacao,
    string? TelefoneOficina,
    DateTime? RespondidoEm);

public sealed record MotivoRecusaOpcao(QuoteRejectionReason Id, string Rotulo);

/// <summary><c>POST /api/public/os/{token}/orcamento/decidir</c> (API §8.1).</summary>
public sealed record DecidirPublicoRequest(
    IReadOnlyList<DecisaoItemRequest>? Decisoes,
    IReadOnlyList<Guid>? ConfirmacaoSegurancaItens,
    string? Nome,
    bool? AceiteTermo,
    QuoteRejectionReason? MotivoRecusaTotal,
    string? ObservacaoRecusa);

public sealed record DecidirPublicoResposta(
    string Resultado,
    string ResultadoRotulo,
    decimal TotalAprovado,
    string? Previsao,
    string Redirect);

public sealed record PedirAtualizacaoResposta(bool Ok, string Mensagem);
