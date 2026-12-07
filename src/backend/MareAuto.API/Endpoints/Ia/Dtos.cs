using MareAuto.Domain.Enums;

namespace MareAuto.API.Endpoints.Ia;

// ───────────────────────── Estado ─────────────────────────

/// <summary>
/// <c>GET /api/ia/estado</c> — o que a tela precisa saber ANTES de oferecer o botão. Sem isto, a
/// única forma de descobrir que a IA está desligada seria clicar e receber um fallback.
/// </summary>
/// <param name="Disponivel">Chave gravada, card ligado e fora da janela de indisponibilidade.</param>
/// <param name="Diagnostico">Uso IA-01 ligado.</param>
/// <param name="Orcamento">Uso IA-02 ligado.</param>
/// <param name="Mensagens">Uso IA-03 ligado.</param>
/// <param name="Modelo">Modelo configurado (ex.: <c>kyllm-rapido</c>).</param>
/// <param name="Motivo">Por que não está disponível, em português.</param>
public sealed record EstadoDaIa(
    bool Disponivel,
    bool Diagnostico,
    bool Orcamento,
    bool Mensagens,
    string? Modelo,
    string? Motivo);

// ───────────────────────── IA-01 ─────────────────────────

/// <summary><c>texto</c> permite estruturar um relato ainda não salvo na OS; vazio usa a queixa gravada.</summary>
public sealed record DiagnosticoIaRequest(string? Texto = null);

public sealed record HipoteseDaIa(string Descricao, string Probabilidade);

/// <summary>
/// Resposta de IA-01 (IA.md §4). <c>fallback=true</c> diz à tela para mostrar "sugestão automática"
/// em vez de "escrito pela IA" — e, nos dois casos, que isto é APOIO: nada daqui é salvo sem a pessoa.
/// </summary>
public sealed record DiagnosticoIaResponse(
    IReadOnlyList<string> Sintomas,
    IReadOnlyList<string> SistemasProvaveis,
    IReadOnlyList<HipoteseDaIa> Hipoteses,
    IReadOnlyList<string> VerificacoesRecomendadas,
    string Urgencia,
    IReadOnlyList<string> PerguntasAoCliente,
    ServiceOrderPriority? PrioridadeSugerida,
    bool Fallback,
    string? Motivo);

// ───────────────────────── IA-02 ─────────────────────────

/// <summary>
/// Uma linha sugerida. <c>precoUnitario</c> vem do CATÁLOGO (nunca da IA) e é nulo em item livre;
/// <c>catalogoId</c> é sempre um id que existe no catálogo do tenant — id inventado pela IA é
/// descartado no servidor.
/// </summary>
public sealed record ItemSugeridoPelaIa(
    string Tipo,
    string Descricao,
    Guid? CatalogoId,
    string? Codigo,
    decimal Quantidade,
    decimal? PrecoUnitario,
    int? Minutos,
    Urgency Urgencia,
    string UrgenciaRotulo,
    string? Justificativa);

public sealed record SugestaoDeItensResponse(
    IReadOnlyList<ItemSugeridoPelaIa> Itens,
    string? Observacoes,
    bool Fallback,
    string? Motivo);

// ───────────────────────── IA-03 ─────────────────────────

/// <summary>
/// <c>objetivo</c> é um de IA.md §6 (<c>avisar_atraso</c>, <c>explicar_orcamento</c>,
/// <c>pedir_autorizacao_item</c>, <c>cobrar_com_delicadeza</c>, <c>agradecer</c>,
/// <c>confirmar_agendamento</c>, <c>livre</c>); valor desconhecido cai em <c>livre</c>.
/// </summary>
public sealed record MensagemIaRequest(string? Objetivo = null, string? Instrucao = null);

/// <summary>
/// Resposta de IA-03: TEXTO para a prévia editável. Nada é enviado por esta rota — o envio é do
/// módulo da OS/mensagens, depois de alguém clicar.
/// </summary>
public sealed record MensagemIaResponse(
    string Mensagem,
    string Tom,
    bool Fallback,
    string? Motivo,
    int LimiteDeCaracteres);
