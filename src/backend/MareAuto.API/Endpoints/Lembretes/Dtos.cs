using MareAuto.Domain.Enums;

namespace MareAuto.API.Endpoints.Lembretes;

/// <summary>Cliente no card do lembrete (telefone completo só com <c>clientes.telefone_completo</c>).</summary>
public sealed record ClienteDoLembrete(Guid Id, string Nome, string? Telefone, string TelefoneMascarado, bool TemWhatsApp);

/// <summary>Veículo no card — a recepção reconhece o carro pela placa antes do nome.</summary>
public sealed record VeiculoDoLembrete(
    Guid Id,
    string? Placa,
    string PlacaFormatada,
    PlateFormat FormatoPlaca,
    string Marca,
    string Modelo,
    string Familia,
    int? AnoModelo,
    int KmAtual);

/// <summary>Responsável pelo contato.</summary>
public sealed record ResponsavelDoLembrete(Guid Id, string Nome);

/// <summary>
/// Um lembrete como a fila lê (TELAS §3.22; API §13). Os rótulos vêm prontos de
/// <c>Rotulos.Lembretes</c> para o front não reescrever a mesma frase.
/// </summary>
/// <param name="Id">Lembrete.</param>
/// <param name="Tipo">Motivo (<c>MaintenanceDue</c>, <c>Birthday</c>…).</param>
/// <param name="TipoRotulo">"Manutenção preventiva", "Aniversário"…</param>
/// <param name="Status">`Pending`, `Sent`, `Done`, `Cancelled`, `Snoozed`.</param>
/// <param name="StatusRotulo">"Na fila", "Enviado"…</param>
/// <param name="Canal">Intenção de canal registrada no lembrete.</param>
/// <param name="CanalRotulo">"WhatsApp do cliente", "Só tarefa interna"…</param>
/// <param name="Vencimento">Quando tratar (ISO-8601 UTC).</param>
/// <param name="DiasAteVencer">Dias até vencer no fuso da oficina; negativo quando atrasado.</param>
/// <param name="VencimentoRotulo">"hoje", "atrasado 3 dias"…</param>
/// <param name="Atrasado">Venceu e ainda está na fila.</param>
/// <param name="Motivo">
/// O que dizer ao cliente (automático: "Troca de óleo — vencida desde 150.000 km"; manual: o texto
/// escrito pela pessoa).
/// </param>
/// <param name="Cliente">Cliente.</param>
/// <param name="Veiculo">Veículo, quando o assunto é um carro.</param>
/// <param name="Responsavel">Quem vai fazer o contato.</param>
/// <param name="OsId">OS de origem, quando houver.</param>
/// <param name="OsNumero">Número dela.</param>
/// <param name="AgendamentoId">Agendamento de origem.</param>
/// <param name="PlanoId">Item do plano preventivo de origem.</param>
/// <param name="GarantiaId">Garantia de origem.</param>
/// <param name="EnviadoEm">Quando a mensagem foi gerada.</param>
/// <param name="MensagemId">`OutboxMessage` gerada — é dela que vêm os dois campos seguintes.</param>
/// <param name="AgendadaPara">Horário em que a mensagem vai sair (janela de envio do tenant).</param>
/// <param name="MotivoSupressao">Por que a mensagem NÃO vai sair (`OptOut`, `NoConsent`, `Limit`, `Dedupe`…).</param>
/// <param name="MotivoSupressaoRotulo">O mesmo em português.</param>
/// <param name="PodeEnviar">
/// Há o que enviar: o lembrete está na fila, fala com o cliente e o tipo gera mensagem. A tela só
/// mostra "Enviar agora" quando isto é verdadeiro.
/// </param>
/// <param name="CriadoEm">Quando o lembrete nasceu.</param>
public sealed record LembreteItem(
    Guid Id,
    ReminderType Tipo,
    string TipoRotulo,
    ReminderStatus Status,
    string StatusRotulo,
    ReminderChannel Canal,
    string CanalRotulo,
    DateTime Vencimento,
    int DiasAteVencer,
    string VencimentoRotulo,
    bool Atrasado,
    string? Motivo,
    ClienteDoLembrete? Cliente,
    VeiculoDoLembrete? Veiculo,
    ResponsavelDoLembrete? Responsavel,
    Guid? OsId,
    int? OsNumero,
    Guid? AgendamentoId,
    Guid? PlanoId,
    Guid? GarantiaId,
    DateTime? EnviadoEm,
    Guid? MensagemId,
    DateTime? AgendadaPara,
    SuppressedReason? MotivoSupressao,
    string? MotivoSupressaoRotulo,
    bool PodeEnviar,
    DateTime CriadoEm);

/// <summary>
/// Contadores da fila (TELAS §3.22: "fila do dia por tipo (chips)"). Calculados sobre o RECORTE
/// inteiro, não sobre a página — um chip cujo número muda ao virar a página não serve para nada.
/// </summary>
/// <param name="PorTipo">Quantos lembretes na fila por tipo (chave = nome do <c>ReminderType</c>).</param>
/// <param name="NaFila">`Pending` + `Snoozed`.</param>
/// <param name="Atrasados">Na fila com vencimento passado.</param>
/// <param name="Hoje">Na fila com vencimento hoje.</param>
/// <param name="Enviados">`Sent`.</param>
/// <param name="Concluidos">`Done`.</param>
/// <param name="Cancelados">`Cancelled`.</param>
/// <param name="Suprimidos">Na fila cuja mensagem foi suprimida — rendem um telefonema.</param>
public sealed record ContadoresDeLembrete(
    IReadOnlyDictionary<string, int> PorTipo,
    int NaFila,
    int Atrasados,
    int Hoje,
    int Enviados,
    int Concluidos,
    int Cancelados,
    int Suprimidos);

/// <summary>Resposta de <c>GET /api/lembretes</c>: página + contadores dos chips.</summary>
public sealed record LembretesResposta(
    IReadOnlyList<LembreteItem> Items,
    int Total,
    int Page,
    int PageSize,
    ContadoresDeLembrete Contadores);

/// <summary>
/// <c>POST /api/lembretes</c> (API §13; LEM-02):
/// <c>{clienteId, veiculoId?, tipo:"Custom", vencimento, canal, mensagem, responsavelId?}</c>.
/// </summary>
/// <param name="ClienteId">Cliente (obrigatório).</param>
/// <param name="Vencimento">
/// Dia do contato. Aceita <c>"2026-12-20"</c> (dia na oficina, tratado às 09:00 locais) ou um
/// instante ISO-8601 completo. Data no passado é recusada.
/// </param>
/// <param name="Canal">`WhatsApp`, `InApp` ou `Both`. Padrão `WhatsApp`.</param>
/// <param name="Mensagem">Texto ao cliente; obrigatório quando o canal fala com ele.</param>
/// <param name="VeiculoId">Veículo, quando o assunto é um carro.</param>
/// <param name="ResponsavelId">Quem vai fazer o contato.</param>
/// <param name="Tipo">
/// Aceito para espelhar API §13, mas só <c>"Custom"</c> é permitido: os outros tipos são gerados
/// pelos jobs e criar um na mão furaria o dedupe que impede mensagem repetida.
/// </param>
public sealed record NovoLembreteRequest(
    Guid ClienteId,
    string? Vencimento = null,
    string? Canal = null,
    string? Mensagem = null,
    Guid? VeiculoId = null,
    Guid? ResponsavelId = null,
    string? Tipo = null);

/// <summary><c>POST /api/lembretes/{id}/adiar</c> — <c>{dias}</c> (1 a 365).</summary>
public sealed record AdiarLembreteRequest(int Dias = 1);

/// <summary><c>POST /api/lembretes/{id}/cancelar</c> — motivo opcional, só para o ActivityLog.</summary>
public sealed record CancelarLembreteRequest(string? Motivo = null);

/// <summary><c>POST /api/lembretes/enviar-lote</c> — <c>{ids[]}</c>.</summary>
public sealed record EnviarLoteRequest(IReadOnlyList<Guid> Ids);

/// <summary>
/// Resultado de um envio, por item (API §13: <c>{id, status, agendadaPara|motivoSupressao}</c>).
/// </summary>
/// <param name="Id">Lembrete.</param>
/// <param name="Status">Situação depois do envio.</param>
/// <param name="StatusRotulo">O mesmo em português.</param>
/// <param name="AgendadaPara">Quando a mensagem sai (janela de envio); nulo se não saiu.</param>
/// <param name="MotivoSupressao">Por que não saiu (`OptOut`, `NoConsent`, `Limit`…).</param>
/// <param name="MotivoSupressaoRotulo">O mesmo em português.</param>
/// <param name="Erro">Mensagem de erro deste item (lote parcial), quando houve.</param>
/// <param name="Code">Código snake_case do erro (API §24).</param>
public sealed record EnvioDeLembreteResposta(
    Guid Id,
    ReminderStatus Status,
    string StatusRotulo,
    DateTime? AgendadaPara,
    SuppressedReason? MotivoSupressao,
    string? MotivoSupressaoRotulo,
    string? Erro,
    string? Code);

/// <summary>Resposta de <c>POST /api/lembretes/enviar-lote</c>.</summary>
/// <param name="Itens">Um resultado por id pedido.</param>
/// <param name="Enviados">Quantos geraram mensagem na fila.</param>
/// <param name="Suprimidos">Quantos foram barrados por consentimento, opt-out ou teto semanal.</param>
/// <param name="Falhas">Quantos nem chegaram ao despachante (não encontrado, já encerrado…).</param>
public sealed record EnvioEmLoteResposta(
    IReadOnlyList<EnvioDeLembreteResposta> Itens,
    int Enviados,
    int Suprimidos,
    int Falhas);
