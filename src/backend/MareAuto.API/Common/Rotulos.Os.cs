using MareAuto.Domain.Enums;

namespace MareAuto.API.Common;

/// <summary>
/// Rótulos pt-BR do módulo <c>os</c> (DOMINIO §7) — partial de <see cref="Rotulos"/>, espelhando
/// <c>src/lib/labels/os.ts</c>. O status da OS já está no arquivo da fundação
/// (<see cref="Rotulos.Status"/>): aqui ficam origem, prioridade, avarias, anexos, aceites, contatos
/// e os textos padrão que a OS envia ao cliente.
/// </summary>
public static partial class Rotulos
{
    public static string OrigemDaOs(ServiceOrderOrigin origem) => origem switch
    {
        ServiceOrderOrigin.WalkIn => "Chegou na oficina",
        ServiceOrderOrigin.Appointment => "Agendamento",
        ServiceOrderOrigin.Radar => "Radar",
        ServiceOrderOrigin.Portal => "Pedido do cliente",
        ServiceOrderOrigin.Warranty => "Retorno em garantia",
        _ => origem.ToString(),
    };

    public static string PrioridadeDaOs(ServiceOrderPriority prioridade) => prioridade switch
    {
        ServiceOrderPriority.Normal => "Normal",
        ServiceOrderPriority.High => "Alta",
        ServiceOrderPriority.Urgent => "Urgente",
        _ => prioridade.ToString(),
    };

    public static string SituacaoDePagamento(PaymentStatus status) => status switch
    {
        PaymentStatus.Pending => "A pagar",
        PaymentStatus.Partial => "Pago em parte",
        PaymentStatus.Paid => "Pago",
        PaymentStatus.Later => "Pagar depois",
        PaymentStatus.NotApplicable => "Não se aplica",
        _ => status.ToString(),
    };

    public static string DocumentoFiscal(FiscalDocumentType tipo) => tipo switch
    {
        FiscalDocumentType.None => "Sem documento",
        FiscalDocumentType.NFSe => "NFS-e",
        FiscalDocumentType.NFe => "NF-e",
        FiscalDocumentType.Cupom => "Cupom fiscal",
        _ => tipo.ToString(),
    };

    public static string VisibilidadeDaNota(NoteVisibility v) => v switch
    {
        NoteVisibility.Internal => "Interna",
        NoteVisibility.Customer => "Visível ao cliente",
        _ => v.ToString(),
    };

    public static string TipoDeAvaria(DamageType tipo) => tipo switch
    {
        DamageType.Scratch => "Risco",
        DamageType.Dent => "Amassado",
        DamageType.Crack => "Trincado",
        DamageType.Paint => "Pintura",
        DamageType.Missing => "Faltando",
        DamageType.Wear => "Desgaste",
        _ => tipo.ToString(),
    };

    public static string GravidadeDaAvaria(DamageSeverity s) => s switch
    {
        DamageSeverity.Light => "Leve",
        DamageSeverity.Medium => "Média",
        DamageSeverity.Severe => "Grave",
        _ => s.ToString(),
    };

    /// <summary>Nome em português de uma das 18 zonas do mapa de avarias (DOMINIO §2.6).</summary>
    public static string ZonaDoVeiculo(string zona) => zona switch
    {
        "front_bumper" => "Para-choque dianteiro",
        "hood" => "Capô",
        "windshield" => "Para-brisa",
        "roof" => "Teto",
        "door_fl" => "Porta diant. esquerda",
        "door_fr" => "Porta diant. direita",
        "door_rl" => "Porta tras. esquerda",
        "door_rr" => "Porta tras. direita",
        "fender_fl" => "Para-lama diant. esquerdo",
        "fender_fr" => "Para-lama diant. direito",
        "quarter_rl" => "Lateral tras. esquerda",
        "quarter_rr" => "Lateral tras. direita",
        "trunk" => "Tampa do porta-malas",
        "rear_bumper" => "Para-choque traseiro",
        "glass_left" => "Vidros lado esquerdo",
        "glass_right" => "Vidros lado direito",
        "mirrors" => "Retrovisores",
        "wheels" => "Rodas e calotas",
        _ => zona,
    };

    public static string TipoDeAnexo(AttachmentKind kind) => kind switch
    {
        AttachmentKind.Photo => "Foto",
        AttachmentKind.Video => "Vídeo",
        AttachmentKind.Document => "Documento",
        AttachmentKind.Signature => "Assinatura",
        AttachmentKind.ApprovalEvidence => "Evidência de aprovação",
        AttachmentKind.Invoice => "Nota fiscal",
        AttachmentKind.Other => "Outro",
        _ => kind.ToString(),
    };

    public static string EtapaDoAnexo(AttachmentStage stage) => stage switch
    {
        AttachmentStage.CheckIn => "Entrada",
        AttachmentStage.Diagnosis => "Diagnóstico",
        AttachmentStage.Execution => "Execução",
        AttachmentStage.Delivery => "Entrega",
        AttachmentStage.Other => "Outros",
        _ => stage.ToString(),
    };

    public static string PosicaoDaFoto(PhotoSlot slot) => slot switch
    {
        // Os quatro cantos, no jeito que a recepção fala ("tira a dianteira direita").
        PhotoSlot.FrontLeft => "Dianteira esquerda",
        PhotoSlot.FrontRight => "Dianteira direita",
        PhotoSlot.RearRight => "Traseira direita",
        PhotoSlot.RearLeft => "Traseira esquerda",
        PhotoSlot.Dashboard => "Painel",
        PhotoSlot.Front => "Frente",
        PhotoSlot.Rear => "Traseira",
        PhotoSlot.Left => "Lateral esquerda",
        PhotoSlot.Right => "Lateral direita",
        PhotoSlot.Damage => "Avaria",
        PhotoSlot.Other => "Outra",
        _ => slot.ToString(),
    };

    public static string SituacaoDoUpload(UploadStatus status) => status switch
    {
        UploadStatus.Pending => "Enviando",
        UploadStatus.Uploaded => "Enviado",
        UploadStatus.Failed => "Falhou",
        _ => status.ToString(),
    };

    public static string TipoDeAceite(AcceptanceKind kind) => kind switch
    {
        AcceptanceKind.CheckIn => "Termo de entrada",
        AcceptanceKind.QuoteApproval => "Aprovação do orçamento",
        AcceptanceKind.Delivery => "Termo de entrega",
        _ => kind.ToString(),
    };

    public static string MetodoDeAceite(AcceptanceMethod metodo) => metodo switch
    {
        AcceptanceMethod.ScreenSignature => "Assinou na tela",
        AcceptanceMethod.PublicLink => "Assinou pelo link no celular",
        AcceptanceMethod.ManualEvidence => "Evidência anexada",
        AcceptanceMethod.ThirdParty => "Retirado por terceiro",
        AcceptanceMethod.Refused => "Recusou assinar (com testemunha)",
        _ => metodo.ToString(),
    };

    public static string CanalDaDecisao(DecisionChannel canal) => canal switch
    {
        DecisionChannel.PublicLink => "Link público",
        DecisionChannel.Counter => "Balcão",
        DecisionChannel.WhatsApp => "WhatsApp",
        DecisionChannel.Phone => "Telefone",
        DecisionChannel.InPerson => "Pessoalmente",
        _ => canal.ToString(),
    };

    public static string CanalDeContato(ContactChannel canal) => canal switch
    {
        ContactChannel.Phone => "Telefone",
        ContactChannel.WhatsApp => "WhatsApp",
        ContactChannel.InPerson => "Pessoalmente",
        _ => canal.ToString(),
    };

    public static string ResultadoDeContato(ContactResult r) => r switch
    {
        ContactResult.NoAnswer => "Não atendeu",
        ContactResult.WillThink => "Vai pensar",
        ContactResult.WantsSchedule => "Quer agendar",
        ContactResult.NotInterested => "Não quer",
        ContactResult.Other => "Outro",
        _ => r.ToString(),
    };

    /// <summary>
    /// Motivos de cancelamento aceitos pela API (chave em snake_case → texto). Os códigos são os de
    /// DOMINIO §3 (T06, T08, T18); qualquer outro vira o próprio texto digitado.
    /// </summary>
    public static string MotivoDeCancelamento(string? codigo) => (codigo ?? string.Empty) switch
    {
        "sem_retorno" => "Cliente não deu retorno",
        "nao_quer" => "Cliente não quer o serviço",
        "no_show" => "Não compareceu ao horário",
        "cliente_desistiu" => "Cliente desistiu",
        "recusa_total" => "Orçamento recusado por completo",
        "desistencia" => "Desistência do cliente",
        "peca_indisponivel" => "Peça indisponível",
        "duplicada" => "OS duplicada",
        "outro" => "Outro motivo",
        var outro => outro,
    };

    /// <summary>Rótulo curto de cada etapa do acompanhamento público (OS-13).</summary>
    public static string EtapaPublica(ServiceOrderStatus status) => status switch
    {
        ServiceOrderStatus.Contact => "Em contato",
        ServiceOrderStatus.Scheduled => "Agendado",
        ServiceOrderStatus.CheckedIn => "Recebemos seu veículo",
        ServiceOrderStatus.Diagnosing => "Avaliando",
        ServiceOrderStatus.QuoteSent => "Orçamento enviado",
        ServiceOrderStatus.Approved => "Aprovado",
        ServiceOrderStatus.InProgress => "Em serviço",
        ServiceOrderStatus.WaitingParts => "Aguardando peças",
        ServiceOrderStatus.Ready => "Pronto para retirada",
        ServiceOrderStatus.Delivered => "Entregue",
        ServiceOrderStatus.Cancelled => "Cancelado",
        _ => Status(status),
    };

    /// <summary>
    /// Texto padrão (EDITÁVEL pela recepção antes de enviar) do WhatsApp que leva o cliente a assinar
    /// o termo de entrega no celular — API §7, <c>POST /api/os/{id}/entrega</c> com
    /// <c>aceite.metodo="PublicLink"</c>. Fica em <c>Rotulos</c> porque é texto de interface, não regra.
    /// </summary>
    public static string ConviteParaAssinarEntrega(string primeiroNome, string veiculo, int numero, string link) =>
        $"{primeiroNome}, o serviço do seu {veiculo} (OS {numero}) está concluído. " +
        $"Para agilizar a retirada, confira e assine o termo de entrega por aqui: {link}";

    /// <summary>Mensagem do WhatsApp de recebimento sugerida no passo 5 da Nova entrada (OS-03).</summary>
    public static string AvisoDeRecebimento(string primeiroNome, string veiculo, string? placa, string oficina, string link) =>
        $"Olá {primeiroNome}! Recebemos seu {veiculo}{(string.IsNullOrWhiteSpace(placa) ? string.Empty : $" ({placa})")} " +
        $"na {oficina}. Acompanhe tudo por aqui: {link}";
}
