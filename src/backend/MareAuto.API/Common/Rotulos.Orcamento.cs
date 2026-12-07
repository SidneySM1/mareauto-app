using MareAuto.Domain.Enums;

namespace MareAuto.API.Common;

/// <summary>
/// Rótulos pt-BR do módulo <c>orcamento</c> (DOMINIO §7) — partial de <see cref="Rotulos"/>,
/// espelhando <c>src/lib/labels/orcamento.ts</c>. O texto é o que a oficina e o CLIENTE leem no link
/// público, então aqui não há jargão de banco: <c>Optional</c> é "Pode esperar", não "Opcional";
/// <c>Deferred</c> é "Fica para depois", não "Adiado".
/// </summary>
public static partial class Rotulos
{
    public static string StatusDoOrcamento(QuoteStatus status) => status switch
    {
        QuoteStatus.Draft => "Rascunho",
        QuoteStatus.Sent => "Enviado",
        QuoteStatus.PartiallyApproved => "Aprovado em parte",
        QuoteStatus.Approved => "Aprovado",
        QuoteStatus.Rejected => "Recusado",
        QuoteStatus.Expired => "Vencido",
        QuoteStatus.Superseded => "Substituído",
        _ => status.ToString(),
    };

    public static string TipoDeItem(QuoteItemType tipo) => tipo switch
    {
        QuoteItemType.Labor => "Serviço",
        QuoteItemType.Part => "Peça",
        QuoteItemType.Fee => "Taxa",
        QuoteItemType.Discount => "Desconto",
        QuoteItemType.ThirdParty => "Serviço de terceiro",
        _ => tipo.ToString(),
    };

    public static string OrigemDoItem(QuoteItemSource origem) => origem switch
    {
        QuoteItemSource.Manual => "Manual",
        QuoteItemSource.Kit => "Kit",
        QuoteItemSource.Radar => "Radar",
        QuoteItemSource.Ai => "Sugerido pela IA",
        QuoteItemSource.Checklist => "Checklist",
        QuoteItemSource.Warranty => "Garantia",
        _ => origem.ToString(),
    };

    /// <summary>Urgência como o cliente lê (TELAS §3.32).</summary>
    public static string Urgencia(Urgency urgencia) => urgencia switch
    {
        Urgency.Safety => "Segurança",
        Urgency.Recommended => "Recomendado",
        Urgency.Optional => "Pode esperar",
        _ => urgencia.ToString(),
    };

    public static string SituacaoDeAprovacao(ApprovalStatus status) => status switch
    {
        ApprovalStatus.Pending => "Aguardando cliente",
        ApprovalStatus.Approved => "Aprovado",
        ApprovalStatus.Rejected => "Recusado",
        ApprovalStatus.Deferred => "Fica para depois",
        _ => status.ToString(),
    };

    public static string SituacaoDeExecucao(ExecutionStatus status) => status switch
    {
        ExecutionStatus.NotStarted => "A fazer",
        ExecutionStatus.InProgress => "Em execução",
        ExecutionStatus.Blocked => "Parado",
        ExecutionStatus.Done => "Feito",
        ExecutionStatus.Skipped => "Não executado",
        _ => status.ToString(),
    };

    public static string MotivoDeBloqueio(BlockReason motivo) => motivo switch
    {
        BlockReason.Part => "Aguardando peça",
        BlockReason.ThirdParty => "No terceiro",
        BlockReason.Approval => "Aguardando aprovação",
        _ => motivo.ToString(),
    };

    public static string OrigemDaPeca(PartSourcing origem) => origem switch
    {
        PartSourcing.Stock => "Do estoque",
        PartSourcing.Purchase => "Comprar",
        PartSourcing.CustomerSupplied => "Peça do cliente",
        _ => origem.ToString(),
    };

    /// <summary>Motivo da recusa nas palavras do cliente (chips de TELAS §3.32).</summary>
    public static string MotivoDeRecusa(QuoteRejectionReason motivo) => motivo switch
    {
        QuoteRejectionReason.TooExpensive => "Achei caro",
        QuoteRejectionReason.WillThink => "Vou pensar",
        QuoteRejectionReason.Elsewhere => "Vou fazer em outro lugar",
        QuoteRejectionReason.Other => "Outro",
        _ => motivo.ToString(),
    };

    /// <summary>Título do bloco do link público: "Recomendado agora" ou "Pode esperar".</summary>
    public static string GrupoDoLinkPublico(Urgency urgencia) =>
        urgencia == Urgency.Optional ? "Pode esperar" : "Recomendado agora";
}
