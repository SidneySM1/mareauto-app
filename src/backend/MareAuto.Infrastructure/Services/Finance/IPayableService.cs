using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;

namespace MareAuto.Infrastructure.Services.Finance;

/// <summary>
/// Contas a pagar (FIN-05). O espelho de <see cref="IReceivableService"/> do outro lado do caixa.
///
/// <para>
/// Como lá, nenhum método aqui decide situação por conta própria: quem decide é
/// <c>Payable.RecalcularStatus</c>, e é por isso que painel, job e baixa nunca discordam.
/// </para>
/// </summary>
public interface IPayableService
{
    /// <summary>Lança uma conta na mão. Devolve o erro de validação quando o pedido não fecha.</summary>
    Task<(Payable? Conta, FinanceErro? Erro)> CriarAsync(PedidoDeConta pedido, CancellationToken ct);

    /// <summary>
    /// Edita a conta. Exige o <c>rowVersion</c> lido (API §0) — duas pessoas mexendo na mesma conta
    /// dão <c>conflito_edicao</c> em vez de uma sobrescrever a outra em silêncio.
    /// </summary>
    Task<(Payable? Conta, FinanceErro? Erro)> AtualizarAsync(PedidoDeConta pedido, CancellationToken ct);

    /// <summary>Dá baixa (total ou parcial) e devolve a linha de pagamento criada.</summary>
    Task<(Payable? Conta, PayablePayment? Baixa, FinanceErro? Erro)> PagarAsync(
        PedidoDeBaixa pedido, CancellationToken ct);

    /// <summary>
    /// Estorna uma baixa. Linha nova com <c>ReversalOfId</c>, nunca exclusão — o histórico de
    /// pagamento é o que a conciliação lê.
    /// </summary>
    Task<(Payable? Conta, PayablePayment? Estorno, FinanceErro? Erro)> EstornarBaixaAsync(
        Guid tenantId, Guid baixaId, string motivo, Guid? atorId, CancellationToken ct);

    /// <summary>Cancela a conta (lançamento errado, nota devolvida). Conta PAGA não cancela: estorna-se.</summary>
    Task<(Payable? Conta, FinanceErro? Erro)> CancelarAsync(Guid tenantId, Guid contaId, string motivo,
        Guid? atorId, uint? rowVersion, CancellationToken ct);

    /// <summary>Muda só o vencimento (o "adiar" da lista). Não mexe em valor nem em categoria.</summary>
    Task<(Payable? Conta, FinanceErro? Erro)> AdiarAsync(Guid tenantId, Guid contaId, DateOnly novoVencimento,
        Guid? atorId, uint? rowVersion, CancellationToken ct);

    /// <summary><c>Pending → Overdue</c> no dia local da oficina. NÃO commita: quem commita é o job.</summary>
    Task<int> MarcarVencidasAsync(Guid tenantId, DateOnly hoje, CancellationToken ct);

    /// <summary>Contas vencidas que ainda cabem aviso (máx. 2, respeitando a janela de 20 h).</summary>
    Task<IReadOnlyList<Payable>> ParaAvisarAsync(Guid tenantId, DateOnly hoje, CancellationToken ct);

    /// <summary>Carimba o aviso e publica o evento. NÃO commita.</summary>
    Task PrepararAvisoAsync(Payable conta, CancellationToken ct);

    uint? RowVersionDe(Payable conta);
}

/// <summary>
/// Lançamento ou edição de conta. <c>Id</c> nulo = criação.
///
/// <para>
/// <see cref="Favorecido"/> é texto livre de propósito: a oficina paga a Enel, o contador e o
/// seguro, e exigir cadastro de fornecedor para lançar a conta de luz é a fricção que faz a tela
/// ser abandonada. <see cref="FornecedorId"/> só vem preenchido nas contas automáticas.
/// </para>
/// </summary>
public sealed record PedidoDeConta(
    Guid TenantId,
    Guid CategoriaId,
    string Descricao,
    DateOnly Vencimento,
    decimal Valor,
    Guid? Id = null,
    Guid? FornecedorId = null,
    string? Favorecido = null,
    DateOnly? Emissao = null,
    string? Competencia = null,
    string? LinhaDigitavel = null,
    string? DocumentoChave = null,
    string? Observacao = null,
    Guid? AtorId = null,
    uint? RowVersion = null);

/// <summary>
/// Baixa de uma conta.
///
/// <para>
/// <see cref="Juros"/> e <see cref="Desconto"/> NÃO mexem no principal: entram só no desembolso.
/// Se mexessem, <c>Saldo = Amount − PaidAmount</c> deixaria de valer e apareceria um terceiro
/// valor para discordar dos outros dois.
/// </para>
/// </summary>
public sealed record PedidoDeBaixa(
    Guid TenantId,
    Guid ContaId,
    PaymentMethod Metodo,
    decimal? Valor = null,
    DateOnly? PagoEm = null,
    decimal? Juros = null,
    decimal? Desconto = null,
    string? Referencia = null,
    string? ComprovanteChave = null,
    string? Observacao = null,
    Guid? AtorId = null,
    uint? RowVersion = null);
