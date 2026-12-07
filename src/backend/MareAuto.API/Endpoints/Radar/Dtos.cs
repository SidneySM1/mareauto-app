using MareAuto.API.Common;
using MareAuto.Domain.Enums;

namespace MareAuto.API.Endpoints.Radar;

// Contrato de API §14. Os nomes de campo seguem os objetos resumidos de API §0 (`VeiculoResumo`,
// `UsuarioResumo`), mas os records são DECLARADOS AQUI, no namespace do módulo: é a convenção do
// repositório (clientes, os e veiculos declaram os seus), e evita que o Radar compile contra o
// arquivo de outro módulo.

/// <summary>Veículo do cartão (mesma forma de <c>VeiculoResumo</c> de API §0).</summary>
public sealed record VeiculoDoRadar(
    Guid Id,
    string? Placa,
    string PlacaFormatada,
    PlateFormat FormatoPlaca,
    string Marca,
    string Modelo,
    string Familia,
    int? AnoModelo,
    string? Cor,
    int KmAtual,
    string? ImagemUrl,
    string? LogoUrl,
    VehicleCategory Categoria);

/// <summary>
/// Cliente do cartão: só o que o deck mostra (API §14). O telefone fica para a prévia.
///
/// <c>Selo</c> é o nível EMBUTIDO (API §25). No Radar ele vale mais do que em qualquer outra lista,
/// porque o cartão é exatamente a decisão de ligar ou não para este cliente — e a fila inteira sai de
/// UMA consulta à porta <c>ITierReader</c>, nunca uma por cartão.
/// </summary>
public sealed record ClienteDoRadar(
    Guid Id,
    string PrimeiroNome,
    string Nome,
    bool TemWhatsApp,
    bool ConsentimentoMarketing,
    DateOnly? UltimaVisitaEm,
    int TotalOs,
    SeloDoClienteResponse? Selo = null);

/// <summary>Um sinal com a origem que o chip de evidência abre (DOMINIO §5.2).</summary>
public sealed record SinalDoRadar(
    string Code,
    RadarPriority Priority,
    string PriorityRotulo,
    string Label,
    string? Detail,
    string? SourceEntityType,
    Guid? SourceEntityId,
    DateOnly? SourceDate,
    string? SourceLabel,
    string OrigemRotulo,
    Guid? MaintenanceTypeId,
    string SinalRotulo);

public sealed record ServicoDoRadar(Guid Id, string Nome, decimal Preco);

/// <summary>Cartão do deck (item de <c>GET /api/radar/fila</c>).</summary>
public sealed record CartaoDoRadar(
    Guid Id,
    RadarPriority Prioridade,
    string PrioridadeRotulo,
    int Score,
    VeiculoDoRadar? Veiculo,
    ClienteDoRadar? Cliente,
    string Headline,
    string Body,
    string MessagePreview,
    IReadOnlyList<SinalDoRadar> Sinais,
    IReadOnlyList<ServicoDoRadar> ServicosSugeridos,
    int? KmEstimado,
    bool KmEhEstimado,
    bool Enviavel,
    /// <summary>
    /// POR QUE não dá para mandar: <c>"sem_contato"</c> (cliente sem telefone),
    /// <c>"sem_whatsapp"</c> (telefone que não é WhatsApp) ou <c>"sem_autorizacao"</c> (o cliente
    /// PEDIU para não receber). <c>null</c> quando não falta nada.
    ///
    /// Existe porque a tela não tem como adivinhar: <c>Customer.PhoneIsWhatsApp</c> nasce
    /// <c>true</c>, então cliente SEM TELEFONE nenhum chegava no front com "tem WhatsApp" e a badge
    /// dizia "Não quer mensagens" — acusando o cliente de uma recusa que nunca houve. Quem tem os
    /// três dados é o servidor; então é o servidor que diz qual deles falta.
    /// </summary>
    string? MotivoNaoEnviavel,
    bool IaFallback,
    DateTime ExpiraEm,
    bool PuladaPorMim,
    int Exibicoes);

/// <summary>Resposta de <c>GET /api/radar/fila</c>.</summary>
public sealed record FilaDoRadar(
    IReadOnlyList<CartaoDoRadar> Items,
    string? ProximoCursor,
    int TotalHoje,
    int VistosHoje,
    int MatchesHoje,
    int PuladasHoje,
    bool WhatsappConectado,
    bool IaDisponivel);

/// <summary>Uma OS do histórico do veículo (painel lateral do desktop).</summary>
public sealed record OsDoHistorico(
    Guid Id,
    int Numero,
    ServiceOrderStatus Status,
    string StatusRotulo,
    DateTime? EntregueEm,
    int? Km,
    decimal Total,
    string? Resumo);

/// <summary>Um item do plano preventivo no painel lateral.</summary>
public sealed record PlanoDoHistorico(
    Guid Id,
    string Tipo,
    PlanStatus Status,
    string StatusRotulo,
    DateOnly? UltimaEm,
    int? UltimoKm,
    DateOnly? ProximaEm,
    int? ProximoKm);

/// <summary>Uma mensagem já enviada ao cliente (painel lateral).</summary>
public sealed record MensagemDoHistorico(Guid Id, string Evento, string Corpo, OutboxStatus Status, DateTime? EnviadaEm);

/// <summary>Uma sugestão anterior do mesmo veículo (painel lateral).</summary>
public sealed record SugestaoAnterior(
    Guid Id,
    RadarPriority Prioridade,
    RadarSuggestionStatus Status,
    string StatusRotulo,
    string Headline,
    DateTime GeradaEm,
    DateTime? DecididaEm,
    NotApplicableReason? Motivo);

/// <summary>Resposta de <c>GET /api/radar/sugestoes/{id}</c>: cartão + painel lateral.</summary>
public sealed record DetalheDoRadar(
    CartaoDoRadar Cartao,
    IReadOnlyList<OsDoHistorico> UltimasOs,
    IReadOnlyList<PlanoDoHistorico> Plano,
    IReadOnlyList<MensagemDoHistorico> Mensagens,
    IReadOnlyList<SugestaoAnterior> SugestoesAnteriores);

/// <summary>Destinatário da prévia do Match.</summary>
public sealed record DestinatarioDaPrevia(
    Guid Id,
    string Nome,
    string PrimeiroNome,
    string? Telefone,
    string TelefoneMascarado,
    bool TemWhatsApp,
    bool ConsentimentoMarketing);

public sealed record ResponsavelDaPrevia(Guid Id, string Nome, UserRole Papel, string PapelRotulo);

public sealed record ModeloDaPrevia(Guid Id, string Nome, string Corpo);

/// <summary>Resposta de <c>GET /api/radar/sugestoes/{id}/previa</c>.</summary>
public sealed record PreviaDoRadar(
    string Mensagem,
    string RodapeOptOut,
    DestinatarioDaPrevia? Destinatario,
    DateTime? AgendadaPara,
    IReadOnlyList<ServicoDoRadar> ItensSugeridos,
    IReadOnlyList<string> Filas,
    UserRole FilaPadrao,
    IReadOnlyList<ResponsavelDaPrevia> Responsaveis,
    IReadOnlyList<ModeloDaPrevia> Modelos,
    IReadOnlyList<string> Bloqueios,
    bool Enviavel,
    int LimiteDeCaracteres,
    Guid? OsAbertaId,
    int? OsAbertaNumero);

/// <summary>Corpo de <c>POST /api/radar/sugestoes/{id}/regenerar</c> (IA-R2).</summary>
public sealed record RegenerarRequest(string? Tom, string? MensagemAtual);

public sealed record RegenerarResponse(bool Ok, string MessagePreview, string? Aviso);

/// <summary>"Agendar já" dentro do Match.</summary>
public sealed record AgendamentoDoMatchRequest(DateOnly Data, TimeOnly Hora, int? Minutos, Guid? BaiaId, Guid? MecanicoId);

/// <summary>Corpo de <c>POST /api/radar/sugestoes/{id}/match</c> (API §14).</summary>
public sealed record MatchRequest(
    string? Mensagem,
    IReadOnlyList<Guid>? ServicoIds,
    UserRole? FilaPapel,
    Guid? ResponsavelId,
    bool EnviarMensagem = true,
    AgendamentoDoMatchRequest? Agendamento = null);

/// <summary>OS criada pelo Match (forma de <c>OsResumo</c> de API §0, campos usados pela tela).</summary>
public sealed record OsDoMatch(
    Guid Id,
    int Numero,
    ServiceOrderStatus Status,
    string StatusRotulo,
    ServiceOrderOrigin Origem,
    UserRole? FilaPapel,
    Guid? ResponsavelId,
    VeiculoDoRadar? Veiculo,
    ClienteDoRadar? Cliente,
    DateTime AtualizadoEm);

public sealed record MensagemDoMatch(Guid Id, OutboxStatus Status, DateTime AgendadaPara);

public sealed record SugestaoDoMatch(Guid Id, RadarSuggestionStatus Status);

/// <summary>Resposta 201 de <c>POST /match</c>.</summary>
public sealed record MatchResponse(
    OsDoMatch Os,
    MensagemDoMatch? Outbox,
    SugestaoDoMatch Sugestao,
    IReadOnlyList<string> Notificados,
    Guid? AgendamentoId,
    IReadOnlyList<string> Avisos);

/// <summary>Corpo de <c>POST /adiar</c>.</summary>
public sealed record AdiarRequest(int Dias);

/// <summary>Registro declarado do "já fiz em outro lugar" (um por sinal).</summary>
public sealed record RegistroDeclaradoRequest(Guid TipoId, DateOnly? Data, int? Km);

/// <summary>Corpo de <c>POST /nao-se-aplica</c>.</summary>
public sealed record NaoSeAplicaRequest(
    NotApplicableReason Motivo,
    string? Detalhe,
    IReadOnlyList<RegistroDeclaradoRequest>? Registros);

/// <summary>Resposta das decisões (pular/adiar/não se aplica/desfazer).</summary>
public sealed record DecisaoResponse(
    Guid Id,
    RadarSuggestionStatus Status,
    string StatusRotulo,
    DateTime? DesfazerAte,
    IReadOnlyList<string>? SinaisParaRevisar);

/// <summary>Corpo de <c>POST /exibida</c> (lote vindo do deck).</summary>
public sealed record ExibidaRequest(int? Vezes);

/// <summary>Resposta de <c>POST /api/radar/gerar</c>.</summary>
public sealed record GerarResponse(int Geradas, int Criticas, int LimiteRestanteHoje);

/// <summary>Uma linha do funil por usuário (RAD-07).</summary>
public sealed record FunilPorUsuario(Guid? UsuarioId, string Usuario, int Matches, int Respondidas, int Entregues, decimal Receita);

/// <summary>Resposta de <c>GET /api/radar/metricas</c> (DOMINIO §5.6; RAD-07).</summary>
public sealed record MetricasDoRadar(
    DateOnly De,
    DateOnly Ate,
    int Geradas,
    int Exibidas,
    int Puladas,
    int Adiadas,
    int NaoSeAplica,
    int Expiradas,
    int Matches,
    int Respondidas,
    int Agendadas,
    int Entregues,
    decimal Receita,
    decimal TaxaDeMatch,
    decimal TaxaDeResposta,
    decimal TaxaDeConversao,
    IReadOnlyList<FunilPorUsuario> PorUsuario,
    IReadOnlyList<FunilPorSinal> PorSinal);

/// <summary>Desempenho por tipo de sinal — mostra qual regra vende e qual só incomoda.</summary>
public sealed record FunilPorSinal(string Sinal, string SinalRotulo, int Geradas, int Matches, int Entregues, decimal Receita);

/// <summary>Resposta de <c>GET /api/radar/regras/alertas</c>.</summary>
public sealed record AlertaDeRegraResponse(
    string Sinal,
    string SinalRotulo,
    int Vezes,
    DateTime? UltimaEm,
    IReadOnlyList<string> Motivos,
    IReadOnlyList<string> MotivosRotulos,
    Guid? TipoManutencaoId);
