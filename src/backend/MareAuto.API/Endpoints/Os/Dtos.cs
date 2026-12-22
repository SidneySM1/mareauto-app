using MareAuto.API.Common;
using MareAuto.Domain.Enums;

namespace MareAuto.API.Endpoints.Os;

// ─────────────────────────────── objetos resumidos (API §0) ───────────────────────────────

/// <summary>
/// Cliente resumido de API §0 — telefone completo só para quem tem a permissão.
///
/// <c>Selo</c> é o nível do cliente EMBUTIDO (API §25): como este objeto é o mesmo na lista, no
/// Kanban, no detalhe da OS e nos três grupos da busca global, o selo entra uma vez e aparece nas
/// quatro telas. <c>null</c> com o módulo desligado, sem degrau e sem marca — a tela não precisa
/// saber da flag. Nenhuma rota de <c>/api/public/</c> devolve este objeto (NIVEIS §1.5).
/// </summary>
/// <param name="TemDocumento">
/// O cliente já tem CPF ou CNPJ no cadastro. É um SIM/NÃO, e não o documento: quem pergunta isto é
/// a gaveta de "Enviar orçamento", que só precisa saber se deve PEDIR. Mandar o número para uma
/// tela que não o mostra seria espalhar dado pessoal sem motivo (LGPD, e o bom senso).
/// </param>
public sealed record ClienteResumo(Guid Id, string Nome, string? Telefone, string TelefoneMascarado,
    bool TemWhatsApp, CustomerType Tipo, SeloDoClienteResponse? Selo = null, bool TemDocumento = false);

/// <summary>Veículo resumido de API §0 (<c>imagemUrl</c>/<c>logoUrl</c> são rotas do próprio backend).</summary>
public sealed record VeiculoResumo(Guid Id, string? Placa, string PlacaFormatada, PlateFormat FormatoPlaca,
    string Marca, string Modelo, string Familia, int? AnoModelo, string? Cor, int? KmAtual,
    string? ImagemUrl, string? LogoUrl);

/// <summary>Usuário resumido de API §0.</summary>
public sealed record UsuarioResumo(Guid Id, string Nome, UserRole Papel, string? AvatarUrl, string? Cor);

/// <summary>OS resumida de API §0 — é o que vai na lista, no Kanban e nas respostas de ação.</summary>
public sealed record OsResumo(
    Guid Id,
    int Numero,
    ServiceOrderStatus Status,
    string StatusRotulo,
    ServiceOrderOrigin Origem,
    ClienteResumo? Cliente,
    VeiculoResumo? Veiculo,
    UsuarioResumo? Mecanico,
    DateTime? Prazo,
    bool Atrasada,
    bool ClienteAguardando,
    decimal Total,
    bool TemOrcamentoPendente,
    DateTime AtualizadoEm,
    ServiceOrderPriority Prioridade,
    bool CheckInIncompleto,
    uint? RowVersion);

// ─────────────────────────────── lista e kanban ───────────────────────────────

/// <summary>Uma coluna do Kanban (<c>GET /api/os/kanban</c>).</summary>
public sealed record ColunaDoKanban(ServiceOrderStatus Status, string Rotulo, int Total, IReadOnlyList<OsResumo> Itens);

public sealed record KanbanResposta(IReadOnlyList<ColunaDoKanban> Colunas);

// ─────────────────────────────── detalhe ───────────────────────────────

public sealed record HistoricoItem(Guid Id, ServiceOrderStatus? De, ServiceOrderStatus Para, string? DeRotulo,
    string ParaRotulo, string Autor, string? Nota, DateTime Em);

public sealed record NotaDaOs(Guid Id, string Texto, NoteVisibility Visibilidade, string VisibilidadeRotulo,
    string? Autor, DateTime Em);

public sealed record AnexoDaOs(Guid Id, string Nome, string ContentType, long Tamanho, AttachmentKind Tipo,
    AttachmentStage? Etapa, PhotoSlot? Slot, string? Legenda, bool VisivelCliente, UploadStatus SituacaoUpload,
    string? Url, DateTime? TiradaEm);

public sealed record AvariaDaOs(Guid Id, string Zona, string ZonaRotulo, DamageType Tipo, string TipoRotulo,
    DamageSeverity Severidade, string SeveridadeRotulo, string? Descricao, bool PreExistente, Guid? AnexoId);

public sealed record CheckInDaOs(Guid? Id, int? Km, short? Combustivel, string? ItensDeixados, string? Observacoes,
    bool ClientePresente, bool Concluido, DateTime? ConcluidoEm, IReadOnlyList<AvariaDaOs> Avarias);

public sealed record AceiteDaOs(Guid Id, AcceptanceKind Tipo, string TipoRotulo, AcceptanceMethod Metodo,
    string MetodoRotulo, string Assinante, string? Documento, string? Vinculo, DateTime AceitoEm,
    string DocumentHash, bool TemAssinatura);

public sealed record ContatoDaOs(Guid Id, ContactChannel Canal, string CanalRotulo, ContactResult Resultado,
    string ResultadoRotulo, string? Nota, DateTime? ProximaTentativa, string? Autor, DateTime Em);

public sealed record GarantiaDaOs(Guid Id, string Descricao, DateTime? Ate, int? AteKm, string Status);

public sealed record FiscalDaOs(FiscalDocumentType Tipo, string TipoRotulo, string? Numero, DateTime? EmitidaEm, string? Url);

/// <summary>Detalhe completo da OS (<c>GET /api/os/{id}</c>, API §7).</summary>
public sealed record OsDetalhe(
    Guid Id,
    int Numero,
    ServiceOrderStatus Status,
    string StatusRotulo,
    ServiceOrderOrigin Origem,
    string OrigemRotulo,
    ServiceOrderPriority Prioridade,
    string PrioridadeRotulo,
    bool ClienteAguardando,
    ClienteResumo? Cliente,
    VeiculoResumo? Veiculo,
    UsuarioResumo? Mecanico,
    Guid? BaiaId,
    Guid? AgendamentoId,
    Guid? SugestaoRadarId,
    UserRole? FilaPapel,
    Guid? ResponsavelId,
    Guid? GarantiaDeOsId,
    string Queixa,
    string? Diagnostico,
    string[]? Dtc,
    string? NotasInternas,
    int? KmEntrada,
    int? KmSaida,
    short? CombustivelEntrada,
    string? ItensDeixados,
    bool CheckInIncompleto,
    DateTime? RecebidaEm,
    DateTime? Prazo,
    DateTime? ProntaEm,
    DateTime? EntregueEm,
    DateTime? CanceladaEm,
    string? MotivoCancelamento,
    bool TemOrcamentoPendente,
    DateTime? ClienteRespondeuEm,
    decimal Total,
    decimal MaoDeObra,
    decimal Pecas,
    decimal Taxas,
    decimal Terceiros,
    decimal Descontos,
    decimal Pago,
    decimal Saldo,
    PaymentStatus SituacaoPagamento,
    string SituacaoPagamentoRotulo,
    FiscalDaOs Fiscal,
    CheckInDaOs? CheckIn,
    IReadOnlyList<AnexoDaOs> Anexos,
    IReadOnlyList<AceiteDaOs> Aceites,
    IReadOnlyList<ContatoDaOs> Contatos,
    IReadOnlyList<NotaDaOs> Notas,
    IReadOnlyList<HistoricoItem> Historico,
    IReadOnlyList<GarantiaDaOs> Garantias,
    IReadOnlyList<string> AcoesPermitidas,
    IReadOnlyList<ServiceOrderStatus> TransicoesPermitidas,
    IReadOnlyList<string> MotivosDePendencia,
    string LinkPublico,
    DateTime AtualizadoEm,
    uint? RowVersion);

// ─────────────────────────────── nova entrada ───────────────────────────────

/// <summary>Dados FIPE do veículo, quando a cascata foi usada (API §7).</summary>
public sealed record FipeDaEntrada(string? Codigo, decimal? Valor, string? MesReferencia,
    string? MarcaCodigo = null, string? ModeloCodigo = null, string? AnoCodigo = null);

/// <summary>Veículo do passo 1: <c>id</c> preenchido reaproveita; nulo cria.</summary>
public sealed record VeiculoDaEntrada(
    Guid? Id,
    string? Placa,
    VehicleCategory? Categoria,
    string? Marca,
    string? Modelo,
    string? Familia,
    int? AnoModelo,
    string? Cor,
    FuelType? Combustivel,
    bool? TemCorreiaDentada,
    FipeDaEntrada? Fipe);

/// <summary>Cliente do passo 2: mínimo nome + telefone (RN-01).</summary>
public sealed record ClienteDaEntrada(Guid? Id, string? Nome, string? Telefone, bool? TemWhatsApp, string? Email,
    CustomerType? Tipo, string? Documento);

/// <summary>Arquivo já enviado por <c>POST /api/arquivos</c> e que entra como anexo da OS.</summary>
/// <remarks>
/// <c>ArquivoId</c> é a CHAVE devolvida por <c>POST /api/arquivos</c> no campo <c>id</c>
/// (<c>tenants/{tenant}/uploads/{ano}/{mês}/{id}.jpg</c>), e não um <c>Guid</c>.
///
/// Era <c>Guid</c> até 13/12/2026, e isso fazia a Nova entrada COM FOTO falhar sempre: o binding
/// recusava o corpo antes de qualquer código rodar, e o 400 saía sem mensagem — a tela mostrava
/// "Erro na requisição." no último passo, depois de a pessoa ter preenchido tudo.
///
/// Eram duas metades escritas contra contratos diferentes: o upload guarda o arquivo e devolve a
/// chave; a entrada esperava o id de um <c>Attachment</c> que já existisse. Mesmo com os tipos
/// casando, a foto apontaria para lugar nenhum — o <c>Attachment</c> nascia com
/// <c>StorageKey</c> vazio.
/// </remarks>
public sealed record ArquivoDaEntrada(string ArquivoId, PhotoSlot? Slot, string? Legenda);

/// <summary>Corpo de <c>POST /api/os/entrada</c> (API §7).</summary>
public sealed record NovaEntradaRequest(
    VeiculoDaEntrada Veiculo,
    ClienteDaEntrada Cliente,
    string Queixa,
    int? Km,
    short? Combustivel,
    bool ClienteAguardando = false,
    DateTime? Prazo = null,
    Guid? MecanicoId = null,
    Guid? BaiaId = null,
    ServiceOrderPriority Prioridade = ServiceOrderPriority.Normal,
    IReadOnlyList<ArquivoDaEntrada>? Arquivos = null,
    int FotosPendentes = 0,
    IReadOnlyList<PhotoSlot>? SlotsPendentes = null,
    bool EnviarWhatsApp = true,
    string? MensagemWhatsApp = null,
    Guid? AgendamentoId = null,
    Guid? OsContatoId = null,
    Guid? OsAgendadaId = null,
    Guid? GarantiaOsId = null,
    IReadOnlyList<Guid>? GarantiaItemIds = null,
    bool CriarMesmoAssim = false,
    bool CorrigirKm = false,
    string? ItensDeixados = null,
    bool ClientePresente = true);

/// <summary>Mensagem enfileirada na criação (a fila é do módulo <c>mensagens</c>).</summary>
public sealed record MensagemDaEntrada(Guid? OutboxId, string Status, DateTime? AgendadaPara);

/// <summary>Resposta 201 de <c>POST /api/os/entrada</c>.</summary>
public sealed record NovaEntradaResposta(
    OsResumo Os,
    bool ClienteCriado,
    bool VeiculoCriado,
    IReadOnlyList<Guid> Anexos,
    IReadOnlyList<Guid> AnexosPendentes,
    string LinkPublico,
    MensagemDaEntrada? Mensagem,
    bool CheckInIncompleto,
    IReadOnlyList<string> Avisos);

/// <summary>Corpo de <c>POST /api/os/contato</c>.</summary>
public sealed record NovoContatoRequest(Guid ClienteId, Guid VeiculoId, string Queixa, UserRole? FilaPapel = null,
    Guid? ResponsavelId = null, Guid? SugestaoRadarId = null, bool CriarMesmoAssim = false);

// ─────────────────────────────── edição e ações ───────────────────────────────

/// <summary>Corpo de <c>PUT /api/os/{id}</c> — campos ausentes não mudam.</summary>
public sealed record AtualizarOsRequest(
    string? Queixa = null,
    ServiceOrderPriority? Prioridade = null,
    bool? ClienteAguardando = null,
    Guid? BaiaId = null,
    string? NotasInternas = null,
    string? ItensDeixados = null,
    FiscalRequest? Fiscal = null,
    uint? RowVersion = null);

public sealed record FiscalRequest(FiscalDocumentType Tipo, string? Numero = null, DateTime? EmitidaEm = null, string? Url = null);

/// <summary>Corpo de <c>POST /api/os/{id}/transicao</c>.</summary>
public sealed record TransicaoRequest(
    ServiceOrderStatus Para,
    string? Motivo = null,
    string? Justificativa = null,
    Guid? AgendamentoId = null,
    string? PecaNome = null,
    int? KmSaida = null,
    bool CorrigirKm = false,
    uint? RowVersion = null);

public sealed record TransicaoResposta(OsResumo Os, Guid? HistoricoId, IReadOnlyList<string> Eventos, string? Transicao);

public sealed record AtribuirRequest(Guid? MecanicoId, Guid? BaiaId = null, uint? RowVersion = null);

public sealed record PrazoRequest(DateTime Prazo, string Motivo, uint? RowVersion = null);

public sealed record LiberarSemServicoRequest(string? Justificativa = null, uint? RowVersion = null);

// ─────────────────────────────── check-in ───────────────────────────────

public sealed record AvariaRequest(string Zona, DamageType Tipo, DamageSeverity Severidade,
    string? Descricao = null, bool PreExistente = true, Guid? AnexoId = null);

/// <summary>Corpo de <c>PUT /api/os/{id}/checkin</c>.</summary>
public sealed record CheckInRequest(
    int? Km = null,
    short? Combustivel = null,
    string? ItensDeixados = null,
    string? Observacoes = null,
    bool? ClientePresente = null,
    IReadOnlyList<AvariaRequest>? Avarias = null,
    bool Concluir = false,
    bool CorrigirKm = false);

/// <summary>Resposta de <c>GET /api/os/{id}/checkin</c>.</summary>
public sealed record CheckInResposta(
    CheckInDaOs CheckIn,
    IReadOnlyList<AnexoDaOs> Fotos,
    AceiteDaOs? Aceite,
    string Termo,
    int FotosMinimas,
    bool ExigeFotos,
    bool ExigeCheckInCompleto,
    IReadOnlyList<string> Zonas,
    IReadOnlyList<string> Avisos);

/// <summary>Corpo de <c>POST /api/os/{id}/checkin/aceite</c>.</summary>
public sealed record CheckInAceiteRequest(
    string NomeAssinante,
    string? AssinaturaBase64 = null,
    bool ConsentimentoMarketing = false,
    AcceptanceMethod Metodo = AcceptanceMethod.ScreenSignature,
    string? Documento = null,
    string? Vinculo = null);

// ─────────────────────────────── diagnóstico, notas e contatos ───────────────────────────────

public sealed record DiagnosticoRequest(string Texto, string[]? Dtc = null, string? DiagnosticoJson = null, uint? RowVersion = null);

// IA-01 vive em `/api/ia/os/{osId}/diagnostico` (API §14.1). Havia aqui um `POST
// /diagnostico/estruturar` com prompt inventado e contrato divergente do IA.md — removido na
// integração: duas implementações do mesmo uso de IA são duas verdades, e a desta não tinha nem
// teste de LGPD nem as listas fechadas de §4.

public sealed record NotaRequest(string Texto, NoteVisibility Visibilidade = NoteVisibility.Internal);

public sealed record ContatoRequest(ContactChannel Canal, ContactResult Resultado, string? Nota = null,
    DateTime? ProximaTentativa = null);

public sealed record ContatoResposta(ContatoDaOs Contato, string? Sugestao);

// ─────────────────────────────── anexos ───────────────────────────────

public sealed record AnexosPendentesRequest(int Quantidade, AttachmentStage Stage = AttachmentStage.CheckIn,
    IReadOnlyList<PhotoSlot>? Slots = null);

public sealed record AnexoEditarRequest(string? Legenda = null, bool? VisivelCliente = null);

// ─────────────────────────────── entrega ───────────────────────────────

public sealed record ItemDeEntregaRequest(Guid QuoteItemId, bool Executado, string? Justificativa = null);

public sealed record PagamentoDaEntrega(PaymentMethodDto Metodo, decimal Valor, string? Referencia = null);

/// <summary>
/// Formas de pagamento aceitas no corpo da entrega. É um enum PRÓPRIO do contrato da OS porque
/// <c>PaymentMethod</c> pertence ao módulo <c>financeiro</c> (DOMINIO §7) e ainda não existe como
/// enum no domínio — os valores são os mesmos, então o JSON do front não muda quando ele chegar.
/// </summary>
public enum PaymentMethodDto
{
    Pix,
    Cash,
    Debit,
    Credit,
    Transfer,
    Boleto,
    Check,
    Other,
}

public sealed record AceiteDaEntregaRequest(
    AcceptanceMethod Metodo,
    string? NomeAssinante = null,
    string? AssinaturaBase64 = null,
    string? Documento = null,
    string? Vinculo = null,
    Guid? AceiteId = null);

/// <summary>Corpo de <c>POST /api/os/{id}/entrega</c> (API §7).</summary>
public sealed record EntregaRequest(
    int? KmSaida,
    IReadOnlyList<ItemDeEntregaRequest>? Itens,
    bool PertencesConferidos,
    AceiteDaEntregaRequest Aceite,
    IReadOnlyList<PagamentoDaEntrega>? Pagamentos = null,
    bool? PagarDepois = null,
    FiscalRequest? Fiscal = null,
    bool CorrigirKm = false,
    string? MensagemDoLink = null,
    uint? RowVersion = null);

/// <param name="Quantidade">
/// Quantas unidades. Faltava, e o front já a esperava: a conferência da entrega mostrava
/// <c>undefined× · —</c> debaixo de cada item (15/12/2026). O campo de valor também não batia —
/// o DTO manda <c>Total</c> e o tipo do front dizia <c>valorTotal</c>.
/// </param>
public sealed record ItemDaPreConferencia(Guid QuoteItemId, string Descricao, string Tipo, string Urgencia,
    string Execucao, bool Executado, decimal Total, string? MotivoDeNaoFeito, decimal Quantidade);

/// <summary>
/// Garantia que a entrega vai gerar (API §7 chama o campo de <c>id</c>). Até o módulo <c>garantia</c>
/// criar a <c>ServiceWarranty</c>, o id é o do ITEM do orçamento que a originou — mesmo formato,
/// mesmo nome de campo para o front.
/// </summary>
public sealed record GarantiaPrevistaDto(Guid Id, string Descricao, DateOnly? Ate, int? AteKm);

public sealed record AguardandoAssinaturaDto(DateTime SolicitadoEm, string LinkPublico, AceiteResumoDto? Aceite);

public sealed record AceiteResumoDto(Guid Id, string Nome, DateTime AceitoEm, string Metodo);

/// <summary>Resposta de <c>GET /api/os/{id}/entrega</c> (pré-conferência).</summary>
public sealed record EntregaResposta(
    Guid OsId,
    int Numero,
    int? KmEntrada,
    int? KmSaidaSugerido,
    string? Pertences,
    decimal Total,
    decimal Saldo,
    bool FinanceiroLigado,
    string Termo,
    IReadOnlyList<ItemDaPreConferencia> Itens,
    IReadOnlyList<GarantiaPrevistaDto> Garantias,
    object? Rascunho,
    AguardandoAssinaturaDto? AguardandoAssinatura,
    string? NomeSugerido,
    string LinkPublico);

/// <summary>Resposta 200 da entrega concluída.</summary>
public sealed record EntregaConcluida(OsResumo Os, IReadOnlyList<GarantiaPrevistaDto> Garantias, int Comissoes,
    IReadOnlyList<string> Mensagens, string LinkPublico, int RegistrosDeManutencao);

/// <summary>Resposta 202 quando o termo foi enviado para o celular do cliente.</summary>
public sealed record EntregaAguardando(bool AguardandoAssinatura, AguardandoAssinaturaDto Estado);

// ─────────────────────────────── garantia e mensagem ───────────────────────────────

public sealed record AbrirGarantiaRequest(IReadOnlyList<Guid> GarantiaIds);

public sealed record AbrirGarantiaResposta(string WizardUrl, IReadOnlyList<Guid> ItemIds);

public sealed record MensagemRequest(string Texto, string? Destinatario = null, Guid? MidiaAnexoId = null);

public sealed record MensagemResposta(Guid? OutboxId, string Status);

public sealed record LinkRotacionadoResposta(string LinkPublico, int Versao);

// ─────────────────────────────── timeline ───────────────────────────────

public sealed record TimelineItemDto(string Tipo, DateTime Quando, string Titulo, string? Detalhe,
    string? Autor, string? Estado, Guid? ReferenciaId, string? Url);

// ─────────────────────────────── público (API §7.1) ───────────────────────────────

public sealed record OficinaPublica(string Nome, string? Telefone, string? LogoUrl, string? Endereco, string? Horario);

public sealed record EtapaPublica(ServiceOrderStatus Status, string Rotulo, bool Concluida, bool Atual);

public sealed record OsPublica(int Numero, ServiceOrderStatus Status, string StatusRotulo,
    IReadOnlyList<EtapaPublica> Etapas, DateTime? Previsao, string Queixa, int? KmEntrada);

public sealed record FotoPublica(string Url, string? Legenda, AttachmentStage? Stage);

public sealed record ItemAprovadoPublico(string Descricao, string? Explicacao, decimal Total);

public sealed record OrcamentoPublico(string Status, int Versao, string? LinkAprovacao);

public sealed record TermoPublico(DateTime? AceitoEm, string? Url);

public sealed record EntregaPublica(bool AguardandoAssinatura, DateTime? AssinadoEm);

/// <summary>Resposta de <c>GET /api/public/os/{token}</c> (API §7.1).</summary>
public sealed record AcompanhamentoPublico(
    OficinaPublica Oficina,
    OsPublica Os,
    VeiculoResumo? Veiculo,
    IReadOnlyList<FotoPublica> Fotos,
    IReadOnlyList<ItemAprovadoPublico> ItensAprovados,
    OrcamentoPublico? Orcamento,
    TermoPublico? Termo,
    EntregaPublica? Entrega,
    IReadOnlyList<GarantiaDaOs> Garantias,
    string? Pesquisa,
    bool PodeAtualizarKm,
    string OptoutLink);

public sealed record KmPublicoRequest(int Km);

public sealed record KmPublicoResposta(bool Gravado, string? Aviso, int KmAtual);

/// <summary>Resposta de <c>GET /api/public/os/{token}/entrega</c> — o termo para o cliente assinar.</summary>
public sealed record TermoDeEntregaPublico(
    int Numero,
    string Termo,
    int? KmSaida,
    string? NomeSugerido,
    IReadOnlyList<ItemAprovadoPublico> ItensExecutados,
    IReadOnlyList<string> Ressalvas,
    IReadOnlyList<GarantiaPrevistaDto> Garantias,
    OficinaPublica Oficina);

public sealed record AceitePublicoRequest(string Nome, string? AssinaturaBase64 = null, bool AceiteTermo = false);

public sealed record AceitePublicoResposta(Guid AceiteId, DateTime AceitoEm);
