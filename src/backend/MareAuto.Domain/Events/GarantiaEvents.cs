using MareAuto.Domain.Entities;

namespace MareAuto.Domain.Events;

/// <summary>
/// Eventos do módulo <c>garantia</c> (NOTIFICACOES §3). As chaves são EXATAMENTE
/// <c>warranty.expiring</c> e <c>warranty.claimed</c>: a seed de <c>mensagens</c>
/// (<c>MessagingSeedDefaults</c>) tem uma <c>NotificationRule</c> e um <c>MessageTemplate</c> com
/// esses nomes, e errar uma letra significa evento sem regra — o despachante loga e não manda nada.
///
/// Variáveis que os templates semeados citam (NOTIFICACOES §4):
/// <list type="bullet">
///   <item><c>warranty.expiring</c> → <c>garantia.descricao</c>, <c>garantia.fim</c>,
///   <c>veiculo.modelo</c> (+ <c>cliente.primeiroNome</c> e <c>link.optout</c>, que o despachante
///   acrescenta a partir de <c>CustomerId</c>);</item>
///   <item><c>warranty.claimed</c> → <c>os.numero</c>, <c>resumo.osOriginal</c>,
///   <c>veiculo.modelo</c>.</item>
/// </list>
///
/// DONOS DIFERENTES, MESMO RECORD: <c>warranty.claimed</c> é publicado por este módulo (quando o
/// retorno é aberto) e <c>warranty.expiring</c> pelo módulo <c>lembretes</c>
/// (<c>WarrantyExpiringJob</c>, NOTIFICACOES §7) — o record vive aqui porque o dado é desta entidade,
/// e a conta de "quais vencem" é de <c>IWarrantyService.AVencerAsync</c>.
/// </summary>
public static class GarantiaEventKeys
{
    /// <summary>Garantia vigente vencendo em ≤ 15 dias. Job em <c>lembretes</c>.</summary>
    public const string Expiring = "warranty.expiring";

    /// <summary>OS de retorno em garantia aberta (RN-28).</summary>
    public const string Claimed = "warranty.claimed";

    /// <summary>Tipo de entidade nos eventos e no <c>ActivityLog</c> da garantia.</summary>
    public const string EntidadeGarantia = nameof(ServiceWarranty);

    /// <summary>Deep link do sino: a tela de garantias.</summary>
    public const string LinkDaTela = "/garantias";
}

/// <summary>
/// Garantia vencendo (WC + IA, marketing — conta no teto semanal de NOTIFICACOES §5). Dedupe
/// 1×/garantia: a janela é infinita por entidade, e <c>ServiceWarranty.ExpiringNotifiedAt</c> é a
/// segunda guarda, para o job não reavaliar a mesma garantia todo dia.
/// </summary>
public sealed record WarrantyExpiringEvent : DomainEvent
{
    public const string Key = GarantiaEventKeys.Expiring;

    /// <param name="garantia">Garantia <c>Active</c> vencendo.</param>
    /// <param name="veiculo">Família do modelo ("Civic") — é o que o cliente chama de "meu carro".</param>
    public WarrantyExpiringEvent(ServiceWarranty garantia, string veiculo)
        : base(Key, garantia.TenantId, GarantiaEventKeys.EntidadeGarantia, garantia.Id)
    {
        CustomerId = garantia.CustomerId;
        Variables = new Dictionary<string, object?>
        {
            ["garantia.descricao"] = garantia.Description,
            // DateOnly: o TemplateRenderer formata como 06/12/2026 sozinho.
            ["garantia.fim"] = garantia.EndsAt,
            ["veiculo.modelo"] = veiculo,
            [DomainEventKeys.Link] = GarantiaEventKeys.LinkDaTela,
        };
    }
}

/// <summary>
/// Retorno em garantia aberto (só in-app, aviso): Gerente e Dono pela regra semeada, mais o
/// MECÂNICO DA OS ORIGINAL por <c>_destinatarios.usuarios</c> — quem fez o serviço precisa saber que
/// o carro voltou, e é esse número que vira "retrabalho" no relatório de mecânicos (API §22).
/// </summary>
public sealed record WarrantyClaimedEvent : DomainEvent
{
    public const string Key = GarantiaEventKeys.Claimed;

    /// <param name="garantia">Garantia acionada.</param>
    /// <param name="osDeRetornoNumero">Número da OS nova (<c>Origin=Warranty</c>).</param>
    /// <param name="osOriginalNumero">Número da OS que deu a garantia.</param>
    /// <param name="veiculo">Família do modelo.</param>
    /// <param name="mecanicoOriginalId">Mecânico da OS original, quando houver.</param>
    public WarrantyClaimedEvent(ServiceWarranty garantia, int osDeRetornoNumero, int osOriginalNumero,
        string veiculo, Guid? mecanicoOriginalId)
        : base(Key, garantia.TenantId, GarantiaEventKeys.EntidadeGarantia, garantia.Id)
    {
        CustomerId = garantia.CustomerId;
        var vars = new Dictionary<string, object?>
        {
            ["os.numero"] = osDeRetornoNumero,
            ["resumo.osOriginal"] = osOriginalNumero,
            ["veiculo.modelo"] = veiculo,
            ["garantia.descricao"] = garantia.Description,
            [DomainEventKeys.Link] = $"/os/{garantia.ClaimedInServiceOrderId}",
        };

        if (mecanicoOriginalId is { } mecanico)
            vars[DomainEventKeys.DestinatariosUsuarios] = mecanico;

        Variables = vars;
    }
}
