using MareAuto.Domain.Common;
using MareAuto.Domain.Enums;

namespace MareAuto.Domain.Entities;

/// <summary>
/// Ordem de serviço — o agregado central do sistema (DOMINIO §2.6; OS-01). Tem <c>xmin</c> como token
/// de concorrência: toda ação de edição e toda transição exigem o <c>rowVersion</c> que o cliente leu
/// (API §0), senão 409 <c>conflito_edicao</c>.
///
/// Os vínculos para fora do módulo são Guid solto, sem navegação (<see cref="CustomerId"/>,
/// <see cref="VehicleId"/>, <see cref="LeadMechanicId"/>, <see cref="BayId"/>,
/// <see cref="AppointmentId"/>, <see cref="RadarSuggestionId"/>): é o que deixa cada módulo compilar
/// isolado (PLANO §3). As FKs entram na migration única do integrador.
///
/// Quem muda <see cref="Status"/> é SEMPRE a máquina de estados
/// (<c>MareAuto.Domain.ServiceOrders.ServiceOrderStateMachine</c> + <c>ServiceOrderService</c>):
/// nenhum endpoint escreve o status na mão.
/// </summary>
public class ServiceOrder : TenantEntity
{
    /// <summary>Número sequencial por oficina (<c>INumberSequence</c>, chave <c>OS</c>); exibido como <c>#1234</c>.</summary>
    public int Number { get; set; }

    public Guid CustomerId { get; set; }
    public Guid VehicleId { get; set; }
    public Guid? BranchId { get; set; }

    public ServiceOrderStatus Status { get; set; } = ServiceOrderStatus.CheckedIn;
    public ServiceOrderOrigin Origin { get; set; } = ServiceOrderOrigin.WalkIn;
    public ServiceOrderPriority Priority { get; set; } = ServiceOrderPriority.Normal;

    /// <summary>Cliente espera no salão: ordena o pátio e tira a tolerância do alerta de prazo (OS-10).</summary>
    public bool CustomerWaiting { get; set; }

    /// <summary>Mecânico responsável (<c>app_users.id</c>).</summary>
    public Guid? LeadMechanicId { get; set; }

    /// <summary>Baia do módulo <c>agenda</c> (<c>bays.id</c>).</summary>
    public Guid? BayId { get; set; }

    /// <summary>Agendamento que originou ou foi criado para esta OS (T02/T04/T07).</summary>
    public Guid? AppointmentId { get; set; }

    /// <summary>Sugestão do Radar que virou esta OS (T01).</summary>
    public Guid? RadarSuggestionId { get; set; }

    /// <summary>Fila da OS em <c>Contact</c>: Recepção ou Comercial (<c>RadarDefaultQueueRole</c>).</summary>
    public UserRole? QueueRole { get; set; }

    /// <summary>Pessoa da Recepção/Comercial responsável pelo atendimento em <c>Contact</c>.</summary>
    public Guid? AssignedAgentId { get; set; }

    /// <summary>OS original quando esta é um retorno em garantia (RN-28).</summary>
    public Guid? WarrantyOfServiceOrderId { get; set; }

    /// <summary>A queixa NAS PALAVRAS DO CLIENTE (nunca reescrita pela equipe).</summary>
    public string CustomerComplaint { get; set; } = string.Empty;

    /// <summary>Diagnóstico técnico interno (OS-05).</summary>
    public string? Diagnosis { get; set; }

    /// <summary>Estruturação da queixa pela IA (IA-01), jsonb.</summary>
    public string? DiagnosisJson { get; set; }

    /// <summary>Códigos de falha lidos no scanner (<c>["P0301"]</c>); <c>text[]</c> no PostgreSQL.</summary>
    public string[]? DtcCodes { get; set; }

    public string? InternalNotes { get; set; }

    public int? MileageIn { get; set; }
    public int? MileageOut { get; set; }

    /// <summary>Nível de combustível na entrada, 0 a 8 (oitavos do marcador).</summary>
    public short? FuelLevelIn { get; set; }

    public string? ItemsLeftInVehicle { get; set; }

    /// <summary>Check-in iniciado mas não concluído (OS-03/OS-04): tarefa in-app e gate de orçamento.</summary>
    public bool CheckInIncomplete { get; set; }

    public DateTime? CheckedInAt { get; set; }

    /// <summary>Prazo prometido ao cliente; alterá-lo exige motivo e dispara <c>service_order.eta_changed</c>.</summary>
    public DateTime? PromisedAt { get; set; }

    public DateTime? ReadyAt { get; set; }
    public DateTime? DeliveredAt { get; set; }
    public DateTime? CancelledAt { get; set; }

    public string? CancelReason { get; set; }

    /// <summary>Existe round (<c>Round+1</c>) esperando decisão do cliente (RN-14). Mantido por <c>orcamento</c>.</summary>
    public bool HasPendingQuote { get; set; }

    /// <summary>Última resposta do cliente (webhook de entrada ou marcação manual).</summary>
    public DateTime? CustomerRepliedAt { get; set; }

    // Totais dos itens Approved da Quote vigente (RN-12) — recalculados pelo módulo `orcamento`.
    public decimal LaborTotal { get; set; }
    public decimal PartsTotal { get; set; }
    public decimal FeesTotal { get; set; }
    public decimal ThirdPartyTotal { get; set; }
    public decimal DiscountTotal { get; set; }
    public decimal Total { get; set; }

    public decimal PaidTotal { get; set; }

    /// <summary>Derivado (RN-26). Sem o módulo Financeiro fica <c>NotApplicable</c>.</summary>
    public PaymentStatus PaymentStatus { get; set; } = PaymentStatus.NotApplicable;

    /// <summary>Versão do token do link público (FUN-11): incrementar derruba os links já enviados.</summary>
    public int PublicTokenVersion { get; set; } = 1;

    /// <summary>Snapshot do termo de entrega aceito (o texto do tenant pode mudar depois).</summary>
    public string? DeliveryTermText { get; set; }

    public FiscalDocumentType FiscalDocumentType { get; set; } = FiscalDocumentType.None;
    public string? FiscalDocumentNumber { get; set; }
    public DateTime? FiscalDocumentIssuedAt { get; set; }
    public string? FiscalDocumentUrl { get; set; }

    /// <summary>
    /// Rascunho da entrega (km de saída, itens conferidos, pagamentos, NF) enquanto espera a
    /// assinatura pelo link público; apagado ao concluir T26. jsonb.
    /// </summary>
    public string? DeliveryDraftJson { get; set; }

    /// <summary>Quando o link de assinatura do termo foi enviado ao cliente (<c>AcceptanceMethod.PublicLink</c>).</summary>
    public DateTime? DeliverySignatureRequestedAt { get; set; }

    /// <summary>Última mudança de status — base do alerta de OS parada (OS-16).</summary>
    public DateTime LastStatusChangeAt { get; set; } = DateTime.UtcNow;

    /// <summary>
    /// Número + placa + nome do cliente, sem acento e em minúsculas (DOMINIO §1). Mantida em código
    /// por <see cref="AtualizarSearchText"/> — <c>unaccent()</c> não é imutável e o PostgreSQL recusa
    /// a coluna gerada (a mesma decisão de <c>Customer</c> e <c>Vehicle</c>).
    /// </summary>
    public string SearchText { get; set; } = string.Empty;

    public ICollection<ServiceOrderStatusHistory> StatusHistory { get; set; } = new List<ServiceOrderStatusHistory>();
    public ICollection<ServiceOrderNote> Notes { get; set; } = new List<ServiceOrderNote>();
    public ICollection<Attachment> Attachments { get; set; } = new List<Attachment>();
    public ICollection<AcceptanceRecord> Acceptances { get; set; } = new List<AcceptanceRecord>();
    public ICollection<ContactAttempt> ContactAttempts { get; set; } = new List<ContactAttempt>();

    /// <summary>Status aberto: nem entregue nem cancelado ("carros no pátio" é um subconjunto disto).</summary>
    public bool EstaAberta => Status is not (ServiceOrderStatus.Delivered or ServiceOrderStatus.Cancelled);

    /// <summary>Passou do prazo prometido e ainda não ficou pronta (OS-10).</summary>
    public bool EstaAtrasada(DateTime agoraUtc) =>
        PromisedAt is { } prazo && ReadyAt is null && EstaAberta && agoraUtc > prazo;

    /// <summary>Saldo em aberto (RN-26). Nunca negativo.</summary>
    public decimal Saldo => Math.Max(0m, Total - PaidTotal);

    /// <summary>Recalcula <see cref="SearchText"/>; chame sempre que número, placa ou cliente mudarem.</summary>
    public void AtualizarSearchText(string? placa = null, string? nomeCliente = null, string? modelo = null)
    {
        var partes = new[] { Number.ToString(), "#" + Number, placa, nomeCliente, modelo }
            .Where(p => !string.IsNullOrWhiteSpace(p));
        SearchText = Vehicle.NormalizarBusca(string.Join(' ', partes));
    }
}
