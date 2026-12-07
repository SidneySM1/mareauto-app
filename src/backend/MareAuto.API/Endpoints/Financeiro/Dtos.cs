using MareAuto.Domain.Enums;

namespace MareAuto.API.Endpoints.Financeiro;

// ─────────────────────────────── pagamentos ───────────────────────────────

/// <summary>
/// Corpo de <c>POST /api/financeiro/os/{osId}/pagamentos</c> (API §18).
/// <c>tipo</c> aceita <c>"Advance"</c> (sinal) e <c>"Settlement"</c> (saldo); <c>Refund</c> só pela
/// rota de estorno.
/// </summary>
public sealed record PagamentoRequest(
    PaymentKind Tipo,
    PaymentMethod Metodo,
    decimal Valor,
    int? Parcelas = null,
    decimal? TaxaPercent = null,
    string? Referencia = null,
    decimal? Troco = null,
    string? Observacao = null,
    /// <summary>
    /// Chave do comprovante já enviado por <c>POST /api/arquivos</c> — o "pagamento externo com
    /// comprovante opcional". Opcional de propósito: exigir o papel travaria a fila do balcão.
    /// </summary>
    string? ComprovanteChave = null);

public sealed record EstornoRequest(string Motivo);

/// <summary>
/// Uma linha de pagamento como a tela mostra. <c>Conta</c> é verdadeiro quando a linha ainda soma no
/// total pago (não estornada nem cancelada); <c>PodeEstornar</c>, quando a linha pode ser estornada
/// agora — sem ele a tela esconde o botão.
/// </summary>
public sealed record PagamentoDto(
    Guid Id,
    Guid OsId,
    PaymentKind Tipo,
    string TipoRotulo,
    PaymentMethod Metodo,
    string MetodoRotulo,
    decimal Valor,
    int Parcelas,
    decimal? TaxaPercent,
    decimal? Taxa,
    decimal Liquido,
    decimal? Troco,
    DateTime PagoEm,
    string? Referencia,
    PaymentRecordStatus Status,
    string StatusRotulo,
    Guid? RecebidoPorId,
    string? RecebidoPor,
    string? Observacao,
    Guid? ParcelaId,
    bool Conta,
    bool PodeEstornar,
    /// <summary>Comprovante anexado (URL do arquivo), quando houve.</summary>
    string? ComprovanteUrl = null,
    /// <summary>Cobrança PIX que gerou a baixa automática; nulo no balcão.</summary>
    Guid? CobrancaId = null);

// ─────────────────────────────── parcelas ───────────────────────────────

/// <summary>
/// Corpo de <c>POST /api/financeiro/os/{osId}/pagar-depois</c> (API §18). As duas formas são aceitas:
/// <c>parcelas</c> explícitas, ou <c>quantidade</c> + <c>primeiroVencimento</c> para o servidor
/// dividir o saldo (é o que o passo Pagamento manda).
/// </summary>
public sealed record PagarDepoisRequest(
    IReadOnlyList<ParcelaRequest>? Parcelas = null,
    int? Quantidade = null,
    DateOnly? PrimeiroVencimento = null,
    string? Observacao = null);

public sealed record ParcelaRequest(DateOnly Vencimento, decimal Valor);

public sealed record QuitarRequest(PaymentMethod Metodo, decimal? Valor = null, string? Referencia = null, uint? RowVersion = null);

public sealed record CancelarParcelaRequest(string Motivo, uint? RowVersion = null);

/// <summary>
/// Uma parcela a receber como a tela mostra. <c>DiasDeAtraso</c> é negativo enquanto não vence e
/// positivo depois; <c>RowVersion</c> é o <c>xmin</c> da API §0 (nulo fora do PostgreSQL).
/// </summary>
public sealed record ParcelaDto(
    Guid Id,
    Guid OsId,
    int OsNumero,
    Guid ClienteId,
    string Cliente,
    string? Telefone,
    string TelefoneMascarado,
    int Numero,
    int Total,
    string Rotulo,
    DateOnly Vencimento,
    decimal Valor,
    decimal Pago,
    decimal Saldo,
    ReceivableStatus Status,
    string StatusRotulo,
    int DiasDeAtraso,
    string VencimentoRotulo,
    int AvisosEnviados,
    DateTime? UltimoAvisoEm,
    bool PodeCobrar,
    Guid? AutorizadoPorId,
    string? AutorizadoPor,
    string? Observacao,
    uint? RowVersion);

/// <summary>Resposta de <c>GET /api/financeiro/receber</c> — página + totais do recorte.</summary>
public sealed record ReceberResposta(
    IReadOnlyList<ParcelaDto> Items,
    int Total,
    int Page,
    int PageSize,
    decimal TotalEmAberto,
    decimal TotalVencido,
    int Vencidas);

// ─────────────────────────────── OS ───────────────────────────────

/// <summary>
/// Resposta de <c>GET /api/financeiro/os/{osId}</c> (API §18) — o corpo que a aba Financeiro e o
/// passo Pagamento da entrega consomem. <c>pixQrSvg</c> e <c>pixCopiaECola</c> são <c>null</c>
/// quando a oficina não tem PIX configurado (a forma PIX então não aparece).
///
/// <c>sinalPercent</c> é o <c>DepositPercentForParts</c> do tenant (0 = a oficina não pede sinal) e
/// <c>sinalValor</c>, quanto falta receber de sinal. <c>podePagarDepois</c>/<c>podeReceber</c> dizem
/// o que o PAPEL de quem pediu alcança, para a tela não oferecer botão que o servidor vai negar.
/// <c>comissoes</c> é só a soma lançada na OS, e vem 0 sem <c>financeiro.comissoes</c>.
/// </summary>
public sealed record FinanceiroDaOsResposta(
    Guid OsId,
    int Numero,
    ServiceOrderStatus StatusDaOs,
    decimal Total,
    decimal Pago,
    decimal Saldo,
    PaymentStatus Situacao,
    string SituacaoRotulo,
    IReadOnlyList<PagamentoDto> Pagamentos,
    IReadOnlyList<ParcelaDto> Parcelas,
    decimal SinalPercent,
    decimal SinalValor,
    string? PixCopiaECola,
    string? PixQrSvg,
    bool PodePagarDepois,
    bool PodeReceber,
    int MaxParcelasCartao,
    decimal Comissoes,
    /// <summary><c>Static</c>, <c>Asaas</c> ou <c>Stripe</c> — o que a oficina configurou.</summary>
    PixProvider PixProvedor = PixProvider.Static,
    /// <summary>
    /// Há intermediário configurado: é o que faz a tela mostrar "Gerar cobrança PIX" com baixa
    /// automática em vez de só o QR estático com baixa manual.
    /// </summary>
    bool PixAutomatico = false,
    /// <summary>Cobrança aberta desta OS, quando existe — a tela reabre o QR em vez de emitir outro.</summary>
    CobrancaDto? Cobranca = null);

// ─────────────────────────────── cobrança PIX ───────────────────────────────

/// <summary>Corpo de <c>POST /api/financeiro/os/{osId}/cobranca</c>.</summary>
public sealed record CobrancaRequest(decimal Valor);

/// <summary>
/// Uma cobrança PIX como a tela mostra. Sem <c>providerChargeId</c>: id de provedor é dado de
/// conciliação da oficina, não da tela do cliente.
/// </summary>
public sealed record CobrancaDto(
    Guid Id,
    PixProvider Provedor,
    string ProvedorRotulo,
    PaymentChargeStatus Situacao,
    string SituacaoRotulo,
    decimal Valor,
    string? CopiaECola,
    string? QrImagemBase64,
    string? TxId,
    DateTime? ExpiraEm,
    DateTime? PagoEm,
    Guid? PagamentoId);

// ─────────────────────────────── resumo ───────────────────────────────

public sealed record RecebidoPorFormaDto(PaymentMethod Metodo, string MetodoRotulo, decimal Bruto, decimal Liquido, int Quantidade);

public sealed record OsProntaSemPagamentoDto(Guid OsId, int Numero, string Cliente, decimal Total, decimal Saldo, DateTime? ProntaEm);

/// <summary>Resposta de <c>GET /api/financeiro/resumo?data=</c> (API §18; TELAS §3.20).</summary>
public sealed record ResumoResposta(
    DateOnly Data,
    decimal RecebidoBruto,
    decimal RecebidoLiquido,
    decimal Estornado,
    IReadOnlyList<RecebidoPorFormaDto> PorForma,
    decimal AReceber,
    decimal Vencido,
    int ParcelasVencidas,
    IReadOnlyList<OsProntaSemPagamentoDto> ProntasSemPagamento,
    decimal ComissoesPendentes);

// ─────────────────────────────── comissões ───────────────────────────────

public sealed record FecharComissoesRequest(string Periodo, Guid? UsuarioId = null, CommissionStatus Status = CommissionStatus.Approved);

public sealed record ComissaoDto(
    Guid Id,
    Guid UsuarioId,
    string Mecanico,
    Guid OsId,
    int OsNumero,
    Guid? ItemId,
    string Descricao,
    decimal Base,
    decimal Percent,
    decimal Valor,
    string Periodo,
    CommissionStatus Status,
    string StatusRotulo,
    DateTime? EntregueEm,
    DateTime? PagoEm);

public sealed record ComissaoPorMecanicoDto(
    Guid UsuarioId,
    string Nome,
    int Itens,
    decimal Base,
    decimal Total,
    decimal Pendente,
    decimal Aprovado,
    decimal Pago);

/// <summary>
/// Resposta de <c>GET /api/financeiro/comissoes?periodo=&amp;usuarioId=</c>. <c>comissaoLigada</c> é a
/// flag <c>CommissionEnabled</c> (que exige Financeiro) — desligada, a tela explica em vez de mostrar
/// zero; <c>somenteProprias</c> é verdadeiro para o mecânico, que vê só as suas (REQUISITOS §3);
/// <c>podeFechar</c> diz se o papel fecha o período (G/O/F).
/// </summary>
public sealed record ComissoesResposta(
    string Periodo,
    string PeriodoRotulo,
    IReadOnlyList<ComissaoDto> Items,
    IReadOnlyList<ComissaoPorMecanicoDto> PorMecanico,
    decimal Total,
    decimal Pendente,
    decimal Aprovado,
    decimal Pago,
    bool ComissaoLigada,
    bool SomenteProprias,
    bool PodeFechar);

public sealed record FechamentoResposta(string Periodo, CommissionStatus Status, string StatusRotulo, int Afetadas);
