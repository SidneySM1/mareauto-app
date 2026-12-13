using MareAuto.API.Endpoints.Os;
using MareAuto.Domain.Enums;

namespace MareAuto.API.Endpoints.Execucao;

// Nomes de campo e de rota vêm de API.md §9; os objetos resumidos (ClienteResumo, VeiculoResumo,
// UsuarioResumo, OsResumo) são os de API §0, reaproveitados do módulo `os` — o front tipa uma vez.

// ─────────────────────────────── Pátio ───────────────────────────────

/// <summary>Cronômetro do card (API §9).</summary>
/// <param name="Ativo">Há apontamento aberto DESTE usuário nesta OS.</param>
/// <param name="InicioEm">Quando começou (ISO UTC) — o front conta a partir daqui.</param>
/// <param name="MinutosAcumulados">Minutos já apontados na OS, por todos.</param>
public sealed record CronometroDto(bool Ativo, DateTime? InicioEm, int MinutosAcumulados);

/// <summary>Resumo dos itens aprovados do orçamento (API §9: <c>itensResumo</c>).</summary>
public sealed record ItensResumoDto(int Total, int Concluidos, int Bloqueados);

/// <summary>Pedidos de peça do card (API §9: <c>pedidosPeca</c>).</summary>
public sealed record PedidosPecaResumoDto(int Abertos, int Bloqueantes);

/// <summary>Card do pátio: <c>OsResumo</c> + o que o mecânico precisa ver de longe (API §9).</summary>
public sealed record PatioCardDto(
    OsResumo Os,
    string AcaoPrimaria,
    string AcaoPrimariaRotulo,
    CronometroDto Cronometro,
    ItensResumoDto ItensResumo,
    PedidosPecaResumoDto PedidosPeca,
    string? Queixa,
    int? KmAtual);

/// <summary>Carga de um mecânico, para os chips do gerente ("João 4 · Pedro 2").</summary>
public sealed record CargaDto(Guid MecanicoId, string Nome, string? Cor, int Abertas, int EmExecucao);

/// <summary>Resposta de <c>GET /api/execucao/patio</c>.</summary>
public sealed record PatioResposta(
    IReadOnlyList<PatioCardDto> Itens,
    IReadOnlyList<CargaDto> Cargas,
    string Filtro,
    bool PatioGeral);

// ─────────────────────────────── Visão do mecânico ───────────────────────────────

/// <summary>Item do orçamento como o pátio o vê (sem preço de custo — RN-10).</summary>
public sealed record ItemDeExecucaoDto(
    Guid Id,
    int Round,
    string Tipo,
    string Origem,
    string Descricao,
    string? Explicacao,
    string Urgencia,
    string Aprovacao,
    string Execucao,
    string ExecucaoRotulo,
    string? MotivoBloqueio,
    string? MotivoBloqueioRotulo,
    string? MotivoSkip,
    Guid? ExecutorId,
    int? MinutosEstimados,
    int MinutosApontados,
    decimal Quantidade);

/// <summary>Apontamento de tempo (API §9).</summary>
public sealed record ApontamentoDto(
    Guid Id,
    Guid? QuoteItemId,
    Guid UsuarioId,
    string? UsuarioNome,
    WorkLogType Tipo,
    string TipoRotulo,
    WorkLogSource Origem,
    string OrigemRotulo,
    DateTime InicioEm,
    DateTime? FimEm,
    int Minutos,
    bool Ativo,
    PauseReason? MotivoPausa,
    string? MotivoPausaRotulo,
    string? Nota);

/// <summary>Totais de tempo (<c>GET …/apontamentos</c>).</summary>
public sealed record ApontamentosResposta(
    IReadOnlyList<ApontamentoDto> Itens,
    int MinutosTotais,
    IReadOnlyList<TotalPorItemDto> PorItem,
    IReadOnlyList<TotalPorUsuarioDto> PorUsuario);

public sealed record TotalPorItemDto(Guid? QuoteItemId, string? Descricao, int Minutos);

public sealed record TotalPorUsuarioDto(Guid UsuarioId, string? Nome, int Minutos);

/// <summary>Pedido de peça (API §9).</summary>
public sealed record PedidoDePecaDto(
    Guid Id,
    Guid OsId,
    int? OsNumero,
    Guid? QuoteItemId,
    Guid? PecaId,
    string Descricao,
    decimal Quantidade,
    PartRequestUrgency Urgencia,
    string UrgenciaRotulo,
    PartRequestStatus Status,
    string StatusRotulo,
    DateOnly? Previsao,
    string? Nota,
    Guid SolicitanteId,
    string? SolicitanteNome,
    Guid? AtendidoPorId,
    string? AtendidoPorNome,
    DateTime? AtendidoEm,
    DateTime CriadoEm,
    VeiculoResumo? Veiculo,
    string? ClienteNome);

/// <summary>Item de checklist com o resultado da OS (API §9).</summary>
public sealed record ItemDeChecklistDto(
    Guid Id,
    string Rotulo,
    string? Grupo,
    int Ordem,
    Guid? MaintenanceTypeId,
    Guid? ServicoSugeridoId,
    string? PosicaoPneu,
    string? PosicaoPneuRotulo,
    Guid? ResultadoId,
    ChecklistState Estado,
    string EstadoRotulo,
    string? Nota,
    bool? TwiOk,
    short? PressaoPsi,
    DateTime? VerificadoEm,
    Guid? VerificadoPorId,
    Guid? QuoteItemId,
    bool PodeAdicionarAoOrcamento);

/// <summary>Checklist aplicável à OS, com progresso <c>8/20</c> (API §9).</summary>
public sealed record ChecklistDaOsDto(
    Guid TemplateId,
    string Nome,
    ChecklistKind Tipo,
    string TipoRotulo,
    bool Padrao,
    bool ExigidoNoPronto,
    int Respondidos,
    int Total,
    string Progresso,
    IReadOnlyList<ItemDeChecklistDto> Itens);

/// <summary>Resposta de <c>GET /api/execucao/os/{osId}</c> — a visão do mecânico.</summary>
public sealed record ExecucaoDaOsResposta(
    OsResumo Os,
    string? Queixa,
    string? Diagnostico,
    CronometroDto Cronometro,
    IReadOnlyList<ItemDeExecucaoDto> Itens,
    IReadOnlyList<ApontamentoDto> Apontamentos,
    int MinutosTotais,
    IReadOnlyList<PedidoDePecaDto> PedidosPeca,
    IReadOnlyList<ChecklistDaOsDto> Checklists,
    IReadOnlyList<FotoDaEtapaDto> Fotos,
    PreProntoDto Pronto,
    IReadOnlyList<string> AcoesPermitidas,
    uint? RowVersion);

/// <summary>Foto por etapa (a aba Execução mostra as de entrada e de execução).</summary>
public sealed record FotoDaEtapaDto(
    Guid Id,
    AttachmentStage? Etapa,
    PhotoSlot? Slot,
    string? Url,
    string? Legenda,
    bool VisivelCliente,
    DateTime? Em);

/// <summary>Pré-conferência de "marcar pronto" (EXE-06).</summary>
/// <param name="AutonomiaDoNivel">
/// O nível desta pessoa dispensa a conferência de outra (NIVEIS §3.3): ela pode fechar uma OS que não
/// é dela. <c>false</c> com o módulo desligado. A tela usa isto para EXPLICAR o botão habilitado numa
/// OS de outro mecânico — botão que aparece sem motivo é botão em que ninguém confia.
/// </param>
/// <param name="NivelNome">Nível que concedeu a autonomia; nulo quando não há.</param>
public sealed record PreProntoDto(
    bool PodeMarcar,
    IReadOnlyList<string> Motivos,
    int ItensAprovados,
    IReadOnlyList<string> ItensEmAberto,
    int PedidosPecaAbertos,
    IReadOnlyList<string> ChecklistPendente,
    int CronometrosAbertos,
    bool ExigeFotoDepois,
    bool TemFotoDepois,
    bool AutonomiaDoNivel = false,
    string? NivelNome = null);

// ─────────────────────────────── Corpos de requisição ───────────────────────────────

/// <summary><c>POST …/cronometro/iniciar</c> e <c>…/retomar</c>: <c>{tipo, quoteItemId?}</c>.</summary>
/// <param name="Assumir">
/// Confirma que quem está começando passa a ser o RESPONSÁVEL pela OS, tomando o lugar de quem era.
/// Sem isto, começar o serviço de um carro que já é de outra pessoa é recusado — o servidor não
/// adivinha se foi troca combinada ou clique errado, e a tela pergunta antes de mandar.
/// </param>
public sealed record IniciarCronometroBody(string? Tipo, Guid? QuoteItemId, bool? Assumir = null);

/// <summary><c>POST …/cronometro/pausar</c>: <c>{motivo, nota?}</c>.</summary>
public sealed record PausarCronometroBody(string? Motivo, string? Nota);

/// <summary><c>POST …/apontamento-manual</c>: <c>{tipo, quoteItemId?, inicio, fim, nota}</c>.</summary>
public sealed record ApontamentoManualBody(
    string? Tipo,
    Guid? QuoteItemId,
    DateTime? Inicio,
    DateTime? Fim,
    string? Nota,
    Guid? UsuarioId);

/// <summary>Resposta das ações de cronômetro (API §9).</summary>
public sealed record CronometroResposta(
    Guid WorkLogId,
    DateTime? InicioEm,
    int Minutos,
    FechouAnteriorDto? FechouAnterior,
    string? Transicao,
    string? Sugestao,
    OsResumo? Os);

/// <summary>O apontamento que foi encerrado para este começar (RN-21).</summary>
public sealed record FechouAnteriorDto(Guid WorkLogId, int? OsNumero, Guid OsId, string Motivo, int Minutos);

/// <summary><c>PATCH …/itens/{itemId}/execucao</c>: <c>{status, motivoSkip?, bloqueio?, executorId?}</c>.</summary>
public sealed record ExecucaoDeItemBody(string? Status, string? MotivoSkip, string? Bloqueio, Guid? ExecutorId);

/// <summary><c>POST …/pedidos-peca</c>.</summary>
public sealed record NovoPedidoDePecaBody(
    Guid? PecaId,
    string? Descricao,
    decimal? Quantidade,
    string? Urgencia,
    Guid? QuoteItemId,
    DateOnly? Previsao,
    string? Nota);

/// <summary><c>PATCH /api/execucao/pedidos-peca/{id}</c>: <c>{status, nota?}</c>.</summary>
public sealed record AtualizarPedidoDePecaBody(string? Status, string? Nota, DateOnly? Previsao);

/// <summary>Resposta das ações de pedido de peça.</summary>
public sealed record PedidoDePecaResposta(
    PedidoDePecaDto Pedido,
    string? Transicao,
    bool ApontamentoPausado,
    OsResumo? Os);

/// <summary><c>PUT …/checklists/{templateId}/itens/{itemId}</c>: <c>{estado, nota?, twiOk?, pressaoPsi?}</c>.</summary>
public sealed record RespostaDeChecklistBody(string? Estado, string? Nota, bool? TwiOk, short? PressaoPsi);

/// <summary>Resposta do PUT de item de checklist (API §9).</summary>
public sealed record RespostaDeChecklistResposta(
    ItemDeChecklistDto Item,
    bool PodeAdicionarAoOrcamento,
    string Progresso);

/// <summary><c>POST …/checklists/resultados/{resultadoId}/adicionar-ao-orcamento</c>.</summary>
public sealed record AdicionarAoOrcamentoBody(Guid? ServicoDoCatalogoId, decimal? Quantidade);

/// <summary><c>POST …/marcar-pronto</c>: <c>{marcarTodosComoExecutados?}</c>.</summary>
public sealed record MarcarProntoBody(bool? MarcarTodosComoExecutados, uint? RowVersion);

/// <summary>Resposta de <c>POST …/marcar-pronto</c>.</summary>
public sealed record MarcarProntoResposta(
    OsResumo Os,
    int ItensConcluidos,
    int CronometrosFechados);

/// <summary><c>POST /api/equipe/{id}/reatribuir-os</c>: <c>{paraUsuarioId, data?}</c> (API §2).</summary>
public sealed record ReatribuirOsBody(Guid? ParaUsuarioId, DateOnly? Data);

/// <summary>Resposta da reatribuição em lote: <c>{reatribuidas: 4}</c> (API §2).</summary>
public sealed record ReatribuirOsResposta(int Reatribuidas);

// ─────────────────────────────── Checklists (Configurações) ───────────────────────────────

/// <summary>Modelo de checklist para a aba Checklists das Configurações.</summary>
public sealed record ChecklistTemplateDto(
    Guid Id,
    string Nome,
    ChecklistKind Tipo,
    string TipoRotulo,
    bool Padrao,
    bool ExigidoNoPronto,
    bool Ativo,
    bool PadraoDoSistema,
    int Ordem,
    IReadOnlyList<ChecklistTemplateItemDto> Itens);

public sealed record ChecklistTemplateItemDto(
    Guid Id,
    string Rotulo,
    string? Grupo,
    int Ordem,
    Guid? MaintenanceTypeId,
    Guid? ServicoSugeridoId,
    string? PosicaoPneu);

/// <summary>Corpo de criação/edição de modelo (usado pelas Configurações).</summary>
public sealed record ChecklistTemplateBody(
    string? Nome,
    string? Tipo,
    bool? Padrao,
    bool? ExigidoNoPronto,
    bool? Ativo,
    int? Ordem,
    IReadOnlyList<ChecklistTemplateItemBody>? Itens);

public sealed record ChecklistTemplateItemBody(
    Guid? Id,
    string? Rotulo,
    string? Grupo,
    int? Ordem,
    Guid? MaintenanceTypeId,
    Guid? ServicoSugeridoId,
    string? PosicaoPneu);

/// <summary>Resposta das rotas de modelo, com os avisos não bloqueantes do serviço.</summary>
public sealed record ChecklistTemplateResposta(ChecklistTemplateDto? Template, IReadOnlyList<string> Avisos);
