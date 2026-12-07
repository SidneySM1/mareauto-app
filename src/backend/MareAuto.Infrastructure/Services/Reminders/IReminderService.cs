using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;
using MareAuto.Domain.Events;

namespace MareAuto.Infrastructure.Services.Reminders;

/// <summary>Erro de negócio do lembrete no formato que a API publica (<c>{error, code}</c> de API §0).</summary>
/// <param name="Code">Código snake_case de API §24.</param>
/// <param name="Mensagem">Texto em português dizendo o que fazer.</param>
public sealed record LembreteErro(string Code, string Mensagem);

/// <summary>
/// Códigos de erro deste módulo. São as MESMAS strings de <c>MareAuto.API.Common.Erros.Codigos</c>
/// (API §24); existem aqui porque a Infrastructure não referencia a API.
/// </summary>
public static class CodigosDeLembrete
{
    public const string Validacao = "validacao";
    public const string NaoEncontrado = "nao_encontrado";
    public const string OperacaoInvalida = "operacao_invalida";
    public const string TelefoneInvalido = "telefone_invalido";
}

/// <summary>
/// Pedido de um lembrete AUTOMÁTICO, montado por um job. <see cref="DedupeKey"/> vem de
/// <see cref="ChavesDeLembrete"/> e é o que decide se a linha nasce ou não.
/// </summary>
/// <param name="TenantId">Oficina.</param>
/// <param name="Tipo">Motivo (LEM-01).</param>
/// <param name="CustomerId">Cliente com quem se vai falar.</param>
/// <param name="DueAtUtc">Quando tratar, em UTC.</param>
/// <param name="DedupeKey">Identidade lógica — <c>UX(TenantId, DedupeKey)</c>.</param>
/// <param name="Canal">Intenção de canal; <c>InApp</c> marca tarefa interna (sem mensagem ao cliente).</param>
/// <param name="Mensagem">Motivo em português para a fila ler.</param>
/// <param name="Evento">
/// Evento a publicar na MESMA transação. <c>null</c> em lembrete que não fala com o cliente
/// (km não atualizado) — a linha nasce, nenhuma mensagem sai.
/// </param>
public sealed record NovoLembrete(
    Guid TenantId,
    ReminderType Tipo,
    Guid CustomerId,
    DateTime DueAtUtc,
    string DedupeKey,
    ReminderChannel Canal,
    string? Mensagem = null,
    IDomainEvent? Evento = null,
    Guid? VehicleId = null,
    Guid? MaintenancePlanId = null,
    Guid? ServiceOrderId = null,
    Guid? AppointmentId = null,
    Guid? QuoteId = null,
    Guid? ServiceWarrantyId = null,
    Guid? AssignedUserId = null);

/// <summary>Pedido de lembrete MANUAL (<c>POST /api/lembretes</c> — API §13; LEM-02).</summary>
/// <param name="TenantId">Oficina.</param>
/// <param name="CustomerId">Cliente (obrigatório).</param>
/// <param name="VencimentoUtc">Dia/hora do contato, em UTC.</param>
/// <param name="Canal">WhatsApp, InApp ou os dois.</param>
/// <param name="Mensagem">Texto que vai ao cliente (obrigatório quando o canal fala com ele).</param>
/// <param name="VehicleId">Veículo, quando o assunto é um carro.</param>
/// <param name="ResponsavelId">Quem vai fazer o contato.</param>
/// <param name="AtorId">Usuário que criou (ActivityLog).</param>
/// <param name="AtorNome">Nome para o ActivityLog.</param>
public sealed record PedidoDeLembreteManual(
    Guid TenantId,
    Guid CustomerId,
    DateTime VencimentoUtc,
    ReminderChannel Canal,
    string? Mensagem,
    Guid? VehicleId = null,
    Guid? ResponsavelId = null,
    Guid? AtorId = null,
    string? AtorNome = null);

/// <summary>
/// Resultado de um envio (API §13: por item <c>{id, status, agendadaPara|motivoSupressao}</c>).
/// <see cref="AgendadaPara"/> é o <c>ScheduledFor</c> que a janela de envio calculou; vem preenchido
/// quando a mensagem entrou na fila, e <see cref="MotivoSupressao"/> quando o despachante a
/// suprimiu (sem consentimento, opt-out, teto semanal de marketing, dedupe).
/// </summary>
public sealed record EnvioDeLembrete(
    Guid Id,
    ReminderStatus Status,
    DateTime? AgendadaPara = null,
    SuppressedReason? MotivoSupressao = null,
    string? Erro = null,
    string? Code = null);

/// <summary>
/// O coração do módulo <c>lembretes</c> (PLANO §3.12): nascimento com dedupe, despacho pelo
/// <c>INotificationDispatcher</c> e as ações da fila (adiar, concluir, cancelar).
///
/// <b>DEDUPE EM TRÊS CAMADAS</b>, porque um lembrete duplicado é uma mensagem duplicada no WhatsApp
/// do cliente — o pior defeito possível aqui:
/// <list type="number">
///   <item><b>memória do escopo</b> — <see cref="GarantirAsync"/> guarda as chaves já usadas nesta
///   transação: dois candidatos iguais no mesmo lote não viram duas linhas antes do SaveChanges;</item>
///   <item><b>consulta</b> — a chave existente no banco (e a janela de recorrência de
///   <see cref="ExisteNaJanelaAsync"/>) barra o segundo tick do mesmo dia;</item>
///   <item><b>índice único</b> — <c>UX(TenantId, DedupeKey)</c> barra o que escapou das duas
///   primeiras (dois processos da API, dois ticks simultâneos). É a única que não depende de código.</item>
/// </list>
/// Depois ainda há o dedupe do despachante (NOTIFICACOES §5), que é de MENSAGEM, não de lembrete.
///
/// <b>TRANSAÇÃO</b>: nenhum método aqui dá commit, com UMA exceção documentada
/// (<see cref="DespacharAsync"/>, que precisa do <c>OutboxMessage</c> já gravado para devolver
/// "agendada para" ou o motivo da supressão). Todos os outros só mexem no <c>AppDbContext</c> e
/// enfileiram eventos com <c>AddEvent</c>; quem chama persiste com <c>IUnitOfWork.CommitAsync</c>.
/// </summary>
public interface IReminderService
{
    /// <summary>
    /// Cria o lembrete e enfileira o evento, SE a chave ainda não existir e a janela de recorrência
    /// permitir. Devolve <c>null</c> quando o lembrete já existe — e nesse caso nada é publicado.
    /// NÃO COMMITA.
    /// </summary>
    Task<Reminder?> GarantirAsync(NovoLembrete pedido, CancellationToken ct);

    /// <summary>
    /// Escopos (veículo, OS, garantia, agendamento ou cliente — conforme o tipo) que JÁ receberam um
    /// lembrete deste tipo dentro da janela. É a regra de RECORRÊNCIA: a preventiva volta a avisar
    /// depois de 30 dias (NOTIFICACOES §3: <c>43200/veículo</c>), o km não atualizado depois de 6
    /// meses (LEM-01).
    ///
    /// Devolve o CONJUNTO, e não um sim/não por item, de propósito: os jobs precisam descartar os
    /// repetidos ANTES de aplicar o teto do lote. Com uma consulta por item, um lote de 30 formado só
    /// por veículos já avisados sairia vazio — e os veículos seguintes, que mereciam o aviso, nunca
    /// chegariam à vez. Também evita N idas ao banco numa varredura de milhares de carros.
    /// </summary>
    Task<IReadOnlyCollection<Guid>> EscoposNaJanelaAsync(Guid tenantId, ReminderType tipo, TimeSpan janela,
        DateTime agoraUtc, CancellationToken ct);

    /// <summary>
    /// O lote diário deste tipo já rodou hoje neste tenant? Guarda de DIA, feita no banco e não em
    /// memória: o <c>SchedulerWorker</c> esquece tudo ao reiniciar, e "lembretes saem em lote pequeno
    /// diário" (NOTIFICACOES §0 item 4) tem de continuar valendo depois de um deploy às 9h05.
    /// </summary>
    Task<bool> LoteDoDiaJaRodouAsync(Guid tenantId, ReminderType tipo, DateTime inicioDoDiaUtc, CancellationToken ct);

    /// <summary>
    /// Liga cada lembrete à <c>OutboxMessage</c> que o despachante gerou e fecha o estado:
    /// mensagem na fila → <c>Sent</c>; mensagem SUPRIMIDA → continua <c>Pending</c> (a recepção
    /// precisa ver que aquele cliente ficou sem aviso), com o <c>OutboxMessageId</c> apontando para a
    /// linha que explica o motivo. Idempotente: só preenche o que está nulo. NÃO COMMITA.
    /// </summary>
    Task<IReadOnlyList<EnvioDeLembrete>> VincularMensagensAsync(Guid tenantId,
        IReadOnlyCollection<Guid> lembreteIds, CancellationToken ct);

    /// <summary>
    /// <c>POST /api/lembretes/{id}/enviar</c> e <c>/enviar-lote</c> (API §13): reconstrói o evento do
    /// lembrete, publica, COMMITA e devolve por item o horário agendado ou o motivo da supressão.
    ///
    /// É o único método que commita, e por um motivo concreto: o <c>OutboxMessage</c> só existe
    /// depois do <c>CommitAsync</c> (o despachante roda DENTRO dele — NOTIFICACOES §7), e sem ler
    /// essa linha não há o que devolver ao front. Pedido humano IGNORA dedupe e coalescência
    /// (NOTIFICACOES §5 item 6); nunca ignora opt-out, que é decisão do despachante.
    /// </summary>
    Task<IReadOnlyList<EnvioDeLembrete>> DespacharAsync(Guid tenantId, IReadOnlyCollection<Guid> lembreteIds,
        Guid? atorId, string? atorNome, CancellationToken ct);

    /// <summary><c>POST /api/lembretes</c> — lembrete livre (LEM-02). NÃO COMMITA.</summary>
    Task<(Reminder? Lembrete, LembreteErro? Erro)> CriarManualAsync(PedidoDeLembreteManual pedido, CancellationToken ct);

    /// <summary>
    /// <c>POST /api/lembretes/{id}/adiar</c> — empurra <c>DueAt</c> em <paramref name="dias"/> e põe
    /// o lembrete em <c>Snoozed</c> (volta à fila no novo dia). NÃO COMMITA.
    /// </summary>
    Task<(Reminder? Lembrete, LembreteErro? Erro)> AdiarAsync(Guid tenantId, Guid id, int dias,
        Guid? atorId, string? atorNome, CancellationToken ct);

    /// <summary><c>POST /api/lembretes/{id}/concluir</c> — resolvido por uma pessoa. NÃO COMMITA.</summary>
    Task<(Reminder? Lembrete, LembreteErro? Erro)> ConcluirAsync(Guid tenantId, Guid id,
        Guid? atorId, string? atorNome, CancellationToken ct);

    /// <summary><c>POST /api/lembretes/{id}/cancelar</c> — descartado por uma pessoa. NÃO COMMITA.</summary>
    Task<(Reminder? Lembrete, LembreteErro? Erro)> CancelarAsync(Guid tenantId, Guid id, string? motivo,
        Guid? atorId, string? atorNome, CancellationToken ct);
}
