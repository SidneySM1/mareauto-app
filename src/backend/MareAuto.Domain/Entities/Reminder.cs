using MareAuto.Domain.Common;
using MareAuto.Domain.Enums;

namespace MareAuto.Domain.Entities;

/// <summary>
/// Um lembrete: "falar com este cliente sobre isto, neste dia" (DOMINIO §2.12; LEM-01/LEM-02).
///
/// A tabela existe por dois motivos que sozinhos não se resolvem:
/// <list type="number">
///   <item><b>memória</b> — <see cref="DedupeKey"/> com <c>UX(TenantId, DedupeKey)</c> é a garantia
///   DO BANCO de que o mesmo lembrete não nasce duas vezes. Os jobs rodam a cada tick e o
///   <c>SchedulerWorker</c> guarda a última execução em MEMÓRIA (reiniciar o processo roda tudo de
///   novo); sem esta linha, reiniciar a API de manhã mandaria a mesma mensagem ao cliente outra vez.
///   O dedupe do despachante (NOTIFICACOES §5) é a segunda rede, não a primeira;</item>
///   <item><b>fila de trabalho</b> — a tela <c>/lembretes</c> (TELAS §3.22) precisa de uma lista
///   acionável: enviar, adiar, concluir, cancelar. Evento publicado não dá para adiar.</item>
/// </list>
///
/// Todos os <c>*Id</c> são Guid SOLTO: cliente, veículo, plano, OS, agendamento, orçamento e garantia
/// são de outros módulos e este não referencia as entidades deles (PLANO §3). As FKs entram na
/// migration única do integrador.
///
/// <see cref="OutboxMessageId"/> aponta para a mensagem que o despachante gerou (NOTIFICACOES §7
/// item f). É por ela que a fila mostra "agendada para 08:00" ou "suprimida: sem consentimento" sem
/// uma coluna a mais aqui.
/// </summary>
public class Reminder : TenantEntity
{
    public Guid CustomerId { get; set; }

    /// <summary>Veículo quando o lembrete fala de um carro (preventiva, garantia, km); nulo no aniversário.</summary>
    public Guid? VehicleId { get; set; }

    public ReminderType Type { get; set; }

    /// <summary>
    /// Quando o lembrete deve ser tratado, em UTC como todo instante do sistema (API §0). Os jobs
    /// convertem o dia local da oficina para UTC ao gravar, e a fila converte de volta ao consultar —
    /// guardar hora local numa coluna que a API publica como UTC seria um dia de diferença esperando
    /// para acontecer em Manaus.
    /// </summary>
    public DateTime DueAt { get; set; }

    public ReminderChannel Channel { get; set; } = ReminderChannel.WhatsApp;

    public ReminderStatus Status { get; set; } = ReminderStatus.Pending;

    // ── Origem (um destes, conforme o tipo) ──

    /// <summary><c>maintenance_plans.id</c> (módulo manutencao) — <see cref="ReminderType.MaintenanceDue"/>.</summary>
    public Guid? MaintenancePlanId { get; set; }

    /// <summary><c>service_orders.id</c> (módulo os) — pós-entrega e pronto não retirado.</summary>
    public Guid? ServiceOrderId { get; set; }

    /// <summary><c>appointments.id</c> (módulo agenda) — lembrete de 24 h.</summary>
    public Guid? AppointmentId { get; set; }

    /// <summary><c>quotes.id</c> (módulo orcamento) — orçamento sem resposta.</summary>
    public Guid? QuoteId { get; set; }

    /// <summary><c>service_warranties.id</c> (módulo garantia) — garantia vencendo.</summary>
    public Guid? ServiceWarrantyId { get; set; }

    /// <summary>
    /// Texto do lembrete. Nos automáticos é o MOTIVO em português para a fila ler
    /// ("Troca de óleo vencida — 152.000 km"); no <see cref="ReminderType.Custom"/> é a mensagem que
    /// vai ao cliente, escrita por uma pessoa.
    /// </summary>
    public string? Message { get; set; }

    /// <summary>Quando a mensagem foi gerada (UTC). Nulo enquanto <see cref="Status"/> é <c>Pending</c>.</summary>
    public DateTime? SentAt { get; set; }

    /// <summary><c>outbox_messages.id</c> da mensagem gerada (módulo mensagens); nulo quando nada saiu.</summary>
    public Guid? OutboxMessageId { get; set; }

    /// <summary>Responsável pelo contato (<c>app_users.id</c>); nulo = qualquer um da Recepção.</summary>
    public Guid? AssignedUserId { get; set; }

    /// <summary>
    /// Identidade LÓGICA do lembrete, única por tenant (<c>UX(TenantId, DedupeKey)</c>).
    /// Formato <c>{tipo}|{escopo}|{selo}</c>, montado em <c>ChavesDeLembrete</c>: o escopo é a
    /// entidade que o lembrete persegue (veículo, OS, garantia, agendamento, cliente) e o selo é a
    /// ocorrência (data do dia, ano do aniversário, ou <c>-</c> quando é 1× por entidade para sempre).
    /// </summary>
    public string DedupeKey { get; set; } = string.Empty;

    /// <summary>Está na fila de hoje (ou atrasado) e esperando alguém.</summary>
    public bool NaFila => Status is ReminderStatus.Pending or ReminderStatus.Snoozed;

    /// <summary>Foi encerrado — por envio, por decisão humana ou por cancelamento.</summary>
    public bool Encerrado => Status is ReminderStatus.Sent or ReminderStatus.Done or ReminderStatus.Cancelled;

    /// <summary>
    /// O lembrete tem mensagem ao cliente? <see cref="ReminderChannel.InApp"/> é tarefa interna
    /// (km não atualizado) e nunca dispara evento de WhatsApp.
    /// </summary>
    public bool FalaComOCliente => Channel is ReminderChannel.WhatsApp or ReminderChannel.Both;

    /// <summary>Tamanho máximo do <see cref="Message"/> (igual ao do template de WhatsApp).</summary>
    public const int TamanhoMaximoDaMensagem = 1000;

    /// <summary>Tamanho da coluna <see cref="DedupeKey"/> (DOMINIO §2.12).</summary>
    public const int TamanhoDaChave = 200;
}
