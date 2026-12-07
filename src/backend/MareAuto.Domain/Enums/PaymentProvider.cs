namespace MareAuto.Domain.Enums;

/// <summary>
/// Quem gera o PIX da oficina (INTEGRACOES §7). São três mundos diferentes, não três marcas:
///
/// <list type="bullet">
///   <item><see cref="Static"/> — BR Code montado aqui a partir da chave PIX. Custa zero, funciona
///     sem cadastro em ninguém e o dinheiro cai direto na conta da oficina. O preço disso é que
///     <b>o sistema nunca sabe se o cliente pagou</b>: alguém confere o extrato e dá baixa à mão.</item>
///   <item><see cref="Asaas"/> — cobrança registrada no Asaas, que avisa por webhook quando o PIX
///     cai. A baixa é automática, o dinheiro passa pela conta Asaas e há tarifa por cobrança.</item>
///   <item><see cref="Stripe"/> — mesma ideia pelo Stripe (PaymentIntent com <c>pix</c>).</item>
/// </list>
///
/// A escolha é por oficina e fica em <c>IntegrationSetting(provider="pix").ConfigJson</c>. Mudar de
/// provedor não mexe em cobrança já criada: ela continua sendo consultada e confirmada por quem a
/// emitiu, senão um PIX pago depois da troca ficaria sem baixa.
/// </summary>
public enum PaymentProvider
{
    /// <summary>BR Code estático gerado pelo próprio sistema; conciliação manual.</summary>
    Static,

    /// <summary>Asaas: cobrança PIX com confirmação por webhook.</summary>
    Asaas,

    /// <summary>Stripe: PaymentIntent com PIX e confirmação por webhook.</summary>
    Stripe,
}
