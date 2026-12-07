using MareAuto.Domain.Enums;

namespace MareAuto.Infrastructure.Services.Payments;

/// <summary>
/// Um intermediário de PIX (INTEGRACOES §7): cria a cobrança, consulta a situação e lê o webhook.
/// Implementado por Asaas e Stripe; o PIX estático NÃO implementa isto, porque não há cobrança
/// nenhuma para criar — lá o BR Code sai do <c>FinancePix</c> e a baixa é manual.
///
/// Três regras valem para as duas implementações:
/// <list type="number">
///   <item><b>Nada lança.</b> Provedor fora do ar devolve <see cref="ResultadoDaCobranca"/> com erro,
///     e a tela oferece registrar o pagamento à mão. Pagamento no balcão não pode travar por isso.</item>
///   <item><b>Idempotência pela OS.</b> Quem chama manda uma <c>referencia</c> estável
///     (<c>OS{numero}</c>), e o serviço reaproveita a cobrança viva em vez de criar outra — duas
///     cobranças para o mesmo saldo é um cliente pagando duas vezes.</item>
///   <item><b>O webhook é hostil até provar o contrário.</b> <see cref="LerWebhook"/> recebe corpo e
///     headers crus e só devolve evento quando a assinatura/token confere.</item>
/// </list>
/// </summary>
public interface IPixChargeProvider
{
    PixProvider Provider { get; }

    /// <summary>Há chave de API configurada e habilitada para este tenant.</summary>
    bool IsConfigured(Guid tenantId);

    /// <summary>Cria a cobrança PIX e devolve o BR Code. Nunca lança: erro vem no resultado.</summary>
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
/// <param name="Descricao">Texto que o cliente vê no app do banco.</param>
/// <param name="ExpiraEm">Validade do QR; nulo deixa o padrão do provedor.</param>
/// <param name="NomeDoCliente">Nome do pagador, quando o provedor exige cadastro (Asaas).</param>
/// <param name="DocumentoDoCliente">CPF/CNPJ do pagador, só dígitos (Asaas exige).</param>
/// <param name="EmailDoCliente">E-mail do pagador, quando houver.</param>
public sealed record PedidoDeCobranca(
    decimal Valor,
    string Referencia,
    string Descricao,
    DateTime? ExpiraEm = null,
    string? NomeDoCliente = null,
    string? DocumentoDoCliente = null,
    string? EmailDoCliente = null);

/// <summary>
/// Resposta da criação. <see cref="Erro"/> preenchido = nada foi criado, e a mensagem é para a
/// recepção ler ("a chave do Asaas foi recusada"), não um stack trace.
/// </summary>
/// <param name="ProviderChargeId">Id no provedor.</param>
/// <param name="CopiaECola">BR Code para colar no app do banco.</param>
/// <param name="QrImageBase64">PNG do QR em base64, quando o provedor manda imagem.</param>
/// <param name="TxId">Identificador no extrato.</param>
/// <param name="ExpiraEm">Validade devolvida pelo provedor.</param>
/// <param name="StatusCru">Status do provedor, como veio.</param>
/// <param name="Erro">Mensagem em pt-BR quando falhou; <c>null</c> em caso de sucesso.</param>
public sealed record ResultadoDaCobranca(
    string? ProviderChargeId = null,
    string? CopiaECola = null,
    string? QrImageBase64 = null,
    string? TxId = null,
    DateTime? ExpiraEm = null,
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
public sealed record SituacaoDaCobranca(
    PaymentChargeStatus Status,
    string? StatusCru = null,
    DateTime? PagoEm = null,
    decimal? ValorPago = null);

/// <summary>Um webhook já validado e traduzido.</summary>
/// <param name="ProviderChargeId">Cobrança a que o evento se refere.</param>
/// <param name="Situacao">Situação depois do evento.</param>
public sealed record EventoDeCobranca(string ProviderChargeId, SituacaoDaCobranca Situacao);
