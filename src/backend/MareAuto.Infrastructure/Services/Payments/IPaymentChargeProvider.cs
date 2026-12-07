using MareAuto.Domain.Enums;

namespace MareAuto.Infrastructure.Services.Payments;

/// <summary>
/// Um intermediário de pagamento (INTEGRACOES §7): cria a cobrança, consulta a situação e lê o
/// webhook. Implementado por Asaas e Stripe; o PIX estático NÃO implementa isto, porque não há
/// cobrança nenhuma para criar — lá o BR Code sai do <c>FinancePix</c> e a baixa é manual.
///
/// <b>Não é só PIX.</b> A mesma cobrança pode ser PIX, cartão de crédito (com parcelas), boleto ou
/// "o cliente escolhe" — e é o provedor que diz, na confirmação, por qual meio o dinheiro entrou.
/// Quem cobra escolhe o meio; quem paga às vezes escolhe outro, e o <c>Payment</c> gravado é o do
/// meio REAL, senão o resumo do dia mentiria sobre a taxa da maquininha.
///
/// <b>Cartão nunca passa por aqui.</b> Número, CVV e validade são digitados na PÁGINA DO PROVEDOR
/// (<c>CheckoutUrl</c>): nem o nosso backend nem o nosso front tocam em dado de cartão. Isso não é
/// zelo exagerado — é o que mantém a oficina fora do escopo de PCI-DSS.
///
/// Quatro regras valem para as duas implementações:
/// <list type="number">
///   <item><b>Nada lança.</b> Provedor fora do ar devolve <see cref="ResultadoDaCobranca"/> com erro,
///     e a tela oferece registrar o pagamento à mão. Pagamento no balcão não pode travar por isso.</item>
///   <item><b>Idempotência pela OS.</b> Quem chama manda uma <c>Referencia</c> estável
///     (<c>OS{numero}</c>), e o serviço reaproveita a cobrança viva em vez de criar outra — duas
///     cobranças para o mesmo saldo é um cliente pagando duas vezes.</item>
///   <item><b>O webhook é hostil até provar o contrário.</b> <see cref="LerWebhook"/> recebe corpo e
///     headers crus e só devolve evento quando a assinatura/token confere.</item>
///   <item><b>Meio não suportado é recusa explícita.</b> <see cref="Suporta"/> responde antes de
///     qualquer chamada: nenhum provedor aceita dinheiro ou cheque, e a tela não deve oferecer.</item>
/// </list>
/// </summary>
public interface IPaymentChargeProvider
{
    PaymentProvider Provider { get; }

    /// <summary>Há chave de API configurada e habilitada para este tenant.</summary>
    bool IsConfigured(Guid tenantId);

    /// <summary>
    /// O provedor cobra por este meio. <c>null</c> significa "o cliente escolhe na página do
    /// provedor" e é sempre suportado por quem tem página hospedada.
    /// </summary>
    bool Suporta(PaymentMethod? metodo);

    /// <summary>Cria a cobrança e devolve o que o cliente precisa para pagar. Nunca lança.</summary>
    Task<ResultadoDaCobranca> CriarAsync(Guid tenantId, PedidoDeCobranca pedido, CancellationToken ct);

    /// <summary>
    /// Situação atual no provedor — usado quando o webhook não chegou (URL errada, provedor atrasado)
    /// e alguém abre a tela de novo. <c>null</c> quando não deu para consultar.
    /// </summary>
    Task<SituacaoDaCobranca?> ConsultarAsync(Guid tenantId, string providerChargeId, CancellationToken ct);

    /// <summary>
    /// Interpreta o webhook. Devolve <c>null</c> quando a assinatura não confere, o corpo não é JSON
    /// ou o evento não interessa (o provedor manda dezenas de tipos; só pagamento nos importa).
    /// </summary>
    Task<EventoDeCobranca?> LerWebhook(Guid tenantId, string corpo, IReadOnlyDictionary<string, string> headers,
        CancellationToken ct);
}

/// <summary>O que a oficina quer cobrar.</summary>
/// <param name="Valor">Valor em reais.</param>
/// <param name="Referencia">Identificação no extrato do provedor (<c>OS123</c>).</param>
/// <param name="Descricao">Texto que o cliente vê na página de pagamento.</param>
/// <param name="Metodo">
/// Meio pedido: <see cref="PaymentMethod.Pix"/>, <see cref="PaymentMethod.Credit"/>,
/// <see cref="PaymentMethod.Boleto"/> — ou <c>null</c> para o cliente escolher na página do provedor.
/// </param>
/// <param name="Parcelas">Parcelas do cartão (1–12); ignorado nos outros meios.</param>
/// <param name="ExpiraEm">Validade; nulo deixa o padrão do provedor.</param>
/// <param name="NomeDoCliente">Nome do pagador, quando o provedor exige cadastro (Asaas).</param>
/// <param name="DocumentoDoCliente">CPF/CNPJ do pagador, só dígitos (Asaas exige).</param>
/// <param name="EmailDoCliente">E-mail do pagador, quando houver.</param>
/// <param name="UrlDeRetorno">
/// Para onde o provedor manda o cliente depois de pagar (o acompanhamento público da OS). Sem ela, o
/// Stripe recusa criar a sessão de checkout.
/// </param>
public sealed record PedidoDeCobranca(
    decimal Valor,
    string Referencia,
    string Descricao,
    PaymentMethod? Metodo = PaymentMethod.Pix,
    int Parcelas = 1,
    DateTime? ExpiraEm = null,
    string? NomeDoCliente = null,
    string? DocumentoDoCliente = null,
    string? EmailDoCliente = null,
    string? UrlDeRetorno = null);

/// <summary>
/// Resposta da criação. <see cref="Erro"/> preenchido = nada foi criado, e a mensagem é para a
/// recepção ler ("a chave do Asaas foi recusada"), não um stack trace.
/// </summary>
/// <param name="ProviderChargeId">Id no provedor.</param>
/// <param name="CopiaECola">BR Code do PIX ou linha digitável do boleto — o que se cola no banco.</param>
/// <param name="QrImageBase64">PNG do QR em base64, quando o provedor manda imagem.</param>
/// <param name="CheckoutUrl">
/// Página do PROVEDOR onde o cliente paga. É o que se manda por WhatsApp e o único lugar onde dado
/// de cartão é digitado.
/// </param>
/// <param name="TxId">Identificador no extrato.</param>
/// <param name="ExpiraEm">Validade devolvida pelo provedor.</param>
/// <param name="ValorLiquido">O que o provedor diz que vai cair na conta (bruto − tarifa), quando informa.</param>
/// <param name="StatusCru">Status do provedor, como veio.</param>
/// <param name="Erro">Mensagem em pt-BR quando falhou; <c>null</c> em caso de sucesso.</param>
public sealed record ResultadoDaCobranca(
    string? ProviderChargeId = null,
    string? CopiaECola = null,
    string? QrImageBase64 = null,
    string? CheckoutUrl = null,
    string? TxId = null,
    DateTime? ExpiraEm = null,
    decimal? ValorLiquido = null,
    string? StatusCru = null,
    string? Erro = null)
{
    public bool Ok => Erro is null && !string.IsNullOrWhiteSpace(ProviderChargeId);

    public static ResultadoDaCobranca Falha(string erro) => new(Erro: erro);
}

/// <summary>Situação de uma cobrança no provedor.</summary>
/// <param name="Status">Traduzido para o nosso enum.</param>
/// <param name="StatusCru">Como o provedor chamou.</param>
/// <param name="PagoEm">Quando caiu, se caiu.</param>
/// <param name="ValorPago">Valor creditado (pode diferir do cobrado em pagamento parcial).</param>
/// <param name="ValorLiquido">O que sobra depois da tarifa do provedor, quando ele informa.</param>
/// <param name="Metodo">
/// Meio pelo qual o cliente de fato pagou. Importa quando a cobrança foi aberta ("cliente escolhe")
/// ou quando ele trocou de ideia na página do provedor: o <c>Payment</c> gravado é deste meio.
/// </param>
/// <param name="Parcelas">Parcelas usadas no cartão, quando o provedor informa.</param>
public sealed record SituacaoDaCobranca(
    PaymentChargeStatus Status,
    string? StatusCru = null,
    DateTime? PagoEm = null,
    decimal? ValorPago = null,
    decimal? ValorLiquido = null,
    PaymentMethod? Metodo = null,
    int? Parcelas = null);

/// <summary>Um webhook já validado e traduzido.</summary>
/// <param name="ProviderChargeId">Cobrança a que o evento se refere.</param>
/// <param name="Situacao">Situação depois do evento.</param>
public sealed record EventoDeCobranca(string ProviderChargeId, SituacaoDaCobranca Situacao);

/// <summary>
/// Meios que um intermediário pode cobrar. Fora desta lista é pagamento de balcão (dinheiro, débito
/// na maquininha da oficina, transferência, cheque): registrado à mão, com comprovante opcional.
/// </summary>
public static class MeiosDeCobranca
{
    public static readonly IReadOnlyList<PaymentMethod> Todos =
        [PaymentMethod.Pix, PaymentMethod.Credit, PaymentMethod.Boleto];

    public static bool EhCobravel(PaymentMethod? metodo) => metodo is null || Todos.Contains(metodo.Value);
}
