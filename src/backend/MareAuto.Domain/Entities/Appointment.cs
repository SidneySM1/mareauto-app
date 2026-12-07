using MareAuto.Domain.Common;
using MareAuto.Domain.Enums;

namespace MareAuto.Domain.Entities;

/// <summary>
/// Horário marcado (DOMINIO §2.9; AGE-02). Duas formas de nascer, e a diferença importa:
/// <list type="bullet">
/// <item>com <see cref="CustomerId"/> e <see cref="VehicleId"/>, o agendamento cria uma OS em
///   <c>Scheduled</c> na mesma transação (T02) e guarda o id em <see cref="ServiceOrderId"/>;</item>
/// <item>só com <see cref="ContactName"/> e <see cref="ContactPhone"/> ("o rapaz do Gol prata liga
///   amanhã"), NÃO existe OS até alguém dar entrada — o wizard cria tudo em <c>CheckedIn</c>.</item>
/// </list>
///
/// <see cref="ServiceOrderId"/> é Guid SOLTO de propósito: <c>ServiceOrder</c> é do módulo <c>os</c>
/// e este módulo não referencia a entidade dele (PLANO §3). Quem cria/vincula a OS é a porta
/// <c>IAgendaServiceOrderPort</c>.
///
/// <see cref="Status"/> não tem <c>Completed</c> (decisão 16 do PLANO): depois de
/// <see cref="AppointmentStatus.Arrived"/> quem conta a história é a OS.
/// Data e horas ficam no FUSO DA OFICINA (<see cref="DateOnly"/>/<see cref="TimeOnly"/>), que é como
/// a recepção fala; só os instantes de auditoria (<see cref="ConfirmedAt"/> etc.) são UTC.
/// </summary>
public class Appointment : TenantEntity
{
    /// <summary>Cliente cadastrado; nulo no agendamento só com nome e telefone.</summary>
    public Guid? CustomerId { get; set; }

    /// <summary>Veículo cadastrado; nulo no agendamento só com nome e telefone.</summary>
    public Guid? VehicleId { get; set; }

    /// <summary>OS vinculada (<c>service_orders.id</c>, módulo <c>os</c>); nulo enquanto não houver OS.</summary>
    public Guid? ServiceOrderId { get; set; }

    /// <summary>Nome informado quando o cliente ainda não está cadastrado (RN-01 mínimo).</summary>
    public string? ContactName { get; set; }

    /// <summary>E.164 sem <c>+</c>, normalizado por <see cref="Telefone"/>.</summary>
    public string? ContactPhone { get; set; }

    public Guid? BayId { get; set; }

    /// <summary>Mecânico reservado (<c>app_users.id</c>).</summary>
    public Guid? MechanicId { get; set; }

    public Guid? BranchId { get; set; }

    public DateOnly Date { get; set; }

    public TimeOnly StartTime { get; set; }

    public TimeOnly EndTime { get; set; }

    public AppointmentStatus Status { get; set; } = AppointmentStatus.Scheduled;

    /// <summary>Motivo nas palavras de quem atendeu ("revisão de 10 mil", "barulho na frente").</summary>
    public string Reason { get; set; } = string.Empty;

    /// <summary>Serviços do catálogo marcados; a soma de <c>StandardMinutes</c> sugere a duração.</summary>
    public Guid[] ServiceCatalogItemIds { get; set; } = [];

    /// <summary>Duração reservada em minutos (o que define <see cref="EndTime"/>).</summary>
    public int EstimatedMinutes { get; set; }

    public AppointmentSource Source { get; set; } = AppointmentSource.Phone;

    public string? Notes { get; set; }

    public DateTime? ConfirmedAt { get; set; }

    /// <summary>Marcado pelo <c>AppointmentReminderJob</c> do módulo <c>lembretes</c> (dedupe do 24 h).</summary>
    public DateTime? ReminderSentAt { get; set; }

    public DateTime? ArrivedAt { get; set; }

    public string? CancelReason { get; set; }

    // ── Pedido pelo link público de agendamento (AGE-06; PublicBookingSettings) ──
    // Não existe "pedido" como entidade separada: o que o cliente manda pelo link É um Appointment
    // com Source = Portal. Os campos abaixo só são preenchidos nesse caminho.

    /// <summary>
    /// Quando o pedido chegou pelo link público; nulo em tudo que a oficina marcou por dentro.
    /// Também é o que diz à <c>ConfirmarAsync</c> que o cliente ainda NÃO recebeu a confirmação:
    /// no modo manual, o <c>appointment.created</c> sai quando a recepção confirma.
    /// </summary>
    public DateTime? PublicRequestedAt { get; set; }

    /// <summary>
    /// Assento reservado na faixa de horário: <c>AAAAMMDD-HHMM-n</c>, com <c>n</c> em
    /// <c>0..SlotCapacity-1</c>. Único por oficina (índice <c>UX(tenant_id, public_booking_slot_key)</c>):
    /// é ELE que impede dois clientes de ficarem com o mesmo encaixe ao clicar no mesmo instante — o
    /// segundo bate no índice e recebe "esse horário acabou de ser preenchido".
    /// Nulo fora do link público e zerado ao cancelar/não comparecer, para o assento voltar à praça.
    /// </summary>
    public string? PublicBookingSlotKey { get; set; }

    /// <summary>IP de quem pediu (teto por IP e rastro de abuso; a rota é anônima).</summary>
    public string? PublicRequestIp { get; set; }

    /// <summary>Categoria que o cliente disse ter (carro, moto…), quando o veículo não é cadastrado.</summary>
    public VehicleCategory? ContactVehicleCategory { get; set; }

    /// <summary>Veículo nas palavras do cliente ("Honda Civic 2008"), quando não há cadastro.</summary>
    public string? ContactVehicleDescription { get; set; }

    /// <summary>Placa informada no link (opcional); a recepção confirma na entrada.</summary>
    public string? ContactVehiclePlate { get; set; }

    /// <summary>Veio do link público.</summary>
    public bool PedidoPublico => PublicRequestedAt is not null;

    /// <summary>Pedido do link que ainda espera a recepção confirmar (modo manual).</summary>
    public bool PedidoPublicoPendente => PedidoPublico && Status == AppointmentStatus.Scheduled;

    /// <summary>Assento da faixa: <c>AAAAMMDD-HHMM-n</c>. Fonte única — ninguém monta a string na mão.</summary>
    public static string ChaveDeAssento(DateOnly data, TimeOnly inicio, int assento) =>
        $"{data:yyyyMMdd}-{inicio:HHmm}-{assento}";

    /// <summary>Ocupa agenda (conta conflito e aparece como card cheio).</summary>
    public bool Ativo => Status is AppointmentStatus.Scheduled or AppointmentStatus.Confirmed or AppointmentStatus.Arrived;

    /// <summary>Nome a exibir: cliente cadastrado quando houver, senão o contato avulso.</summary>
    public string NomeExibicao(string? nomeDoCliente) =>
        !string.IsNullOrWhiteSpace(nomeDoCliente) ? nomeDoCliente!
        : !string.IsNullOrWhiteSpace(ContactName) ? ContactName!
        : "Sem nome";

    /// <summary>Início como instante UTC, para comparar com bloqueios e jobs.</summary>
    public DateTime InicioUtc(TimeZoneInfo fuso) =>
        TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(Date.ToDateTime(StartTime), DateTimeKind.Unspecified), fuso);
}
