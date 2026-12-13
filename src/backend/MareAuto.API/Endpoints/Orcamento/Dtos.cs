using MareAuto.Domain.Enums;

namespace MareAuto.API.Endpoints.Orcamento;

// ═══════════════════════════════ respostas ═══════════════════════════════

/// <summary>
/// Totais do orçamento (API §8). Nomes iguais aos da <c>TotalsBar</c> do front: o componente
/// recebe este objeto inteiro e não precisa recalcular nada na tela.
/// </summary>
/// <param name="LimiteDescontoPercent">O limite que VALE para quem está olhando (o maior entre o da oficina e o do nível).</param>
/// <param name="LimiteDescontoDaOficina">O limite geral de Configurações, para a tela poder comparar.</param>
/// <param name="LimiteDescontoDoNivel">O limite do nível de quem está olhando; <c>null</c> = o nível não amplia.</param>
/// <param name="LimiteDescontoFonte"><c>"oficina"</c> ou <c>"nivel"</c>: de onde veio o limite efetivo (NIVEIS §3.3).</param>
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
    bool DescontoAcimaDoLimite,
    decimal LimiteDescontoDaOficina = 0m,
    decimal? LimiteDescontoDoNivel = null,
    string LimiteDescontoFonte = "oficina");

/// <summary>
/// O desconto que o NÍVEL DO CLIENTE sugere (NIVEIS §1.4). Sempre presente na resposta; com o módulo
/// desligado vem com <c>percentual = 0</c> e a tela não desenha nada.
/// </summary>
/// <param name="Percentual">Percentual sugerido pelo nível (já resolvido pelo melhor-dos-dois).</param>
/// <param name="Fonte"><c>"degrau"</c> ou <c>"vip"</c>; <c>null</c> quando não há sugestão.</param>
/// <param name="FonteRotulo">Como a tela escreve a fonte ("nível do cliente", "Cliente+").</param>
/// <param name="PercentualAtual">Desconto efetivo já aplicado no orçamento.</param>
/// <param name="PercentualEfetivo">O que valeria ao aplicar: o MAIOR entre o do nível e o manual.</param>
/// <param name="JaAtendido">O desconto manual já é maior ou igual — aplicar não mudaria nada.</param>
public sealed record DescontoDoNivelDto(
    decimal Percentual,
    string? Fonte,
    string? FonteRotulo,
    decimal PercentualAtual,
    decimal PercentualEfetivo,
    bool JaAtendido);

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
    uint? OsRowVersion,
    // NIVEIS §1.4 — sugestão, nunca aplicação automática. Opcional no fim para a versão em leitura
    // (`/versoes/{n}`) não ter de inventar um valor: histórico não recebe desconto novo.
    DescontoDoNivelDto? DescontoDoNivel = null);

/// <summary>Resposta das rotas que inserem linha (API §8 devolve itens + totais + rowVersion da quote).</summary>
public sealed record ItensCriadosResposta(
    IReadOnlyList<ItemDoOrcamento> Itens,
    TotaisDoOrcamento Totais,
    uint? QuoteRowVersion,
    // Volta junto do desconto para a tela reavaliar o cartão "o nível sugere X %" sem outra chamada.
    DescontoDoNivelDto? DescontoDoNivel = null,
    // Mensagem de "o desconto manual já é maior que o do nível" (maior-vence): não é erro.
    string? Aviso = null);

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

// IA-02 vive em `/api/ia/os/{osId}/itens-de-orcamento` (API §14.1). A rota que existia aqui gravava
// `AiCallLog` uma segunda vez por cima do log do próprio cliente do KyLLM — dobrando a estatística
// de uso do painel — e não conferia o toggle do caso de uso antes de chamar.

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

/// <summary>
/// <c>PUT …/desconto/do-nivel</c> — não leva percentual: quem diz quanto é o nível do cliente
/// (NIVEIS §1.4). Corpo opcional, só para a conferência de concorrência.
/// </summary>
public sealed record DescontoDoNivelRequest(uint? RowVersion);

/// <param name="DocumentoDoCliente">
/// CPF (ou CNPJ, se for empresa) digitado na hora do envio. OPCIONAL — sem ele o orçamento sai do
/// mesmo jeito. Só é gravado quando o cliente ainda não tem documento: a gaveta só pergunta a quem
/// não tem, e um envio às pressas não deve sobrescrever cadastro existente.
/// </param>
public sealed record EnviarRequest(int? ValidadeDias, DestinatarioRequest? Destinatario, string? Mensagem,
    uint? RowVersion, string? DocumentoDoCliente = null);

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
