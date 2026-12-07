using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;

namespace MareAuto.Infrastructure.Services.Finance;

/// <summary>Contas a receber (FIN-02/FIN-03): o acordo de "pagar depois", a quitação e a cobrança.</summary>
public interface IReceivableService
{
    /// <summary>
    /// Cria o acordo de "pagar depois" do saldo da OS e deixa a OS em <c>PaymentStatus=Later</c>,
    /// que é o que libera a entrega em RN-26. Publica <c>payment.pending</c>. Commita.
    ///
    /// IDEMPOTENTE: se a OS já tem parcelas em aberto, devolve as existentes sem criar outras — o
    /// botão da entrega pode ser clicado duas vezes e o POST pode ser repetido pelo cliente HTTP.
    /// </summary>
    Task<(IReadOnlyList<Receivable> Parcelas, FinanceErro? Erro)> PagarDepoisAsync(PedidoDePagarDepois pedido, CancellationToken ct);

    /// <summary>Quita (total ou parcialmente) uma parcela registrando o <c>Payment</c> correspondente. Commita.</summary>
    Task<(Receivable? Parcela, Payment? Pagamento, FinanceErro? Erro)> QuitarAsync(PedidoDeQuitacao pedido, CancellationToken ct);

    /// <summary>
    /// Cobrança amigável na mão (<c>POST /receber/{id}/cobrar</c>): publica <c>receivable.overdue</c>
    /// ignorando dedupe e conta o aviso. Commita.
    /// </summary>
    Task<(Receivable? Parcela, FinanceErro? Erro)> CobrarAsync(Guid tenantId, Guid parcelaId, Guid? atorId,
        string? atorNome, CancellationToken ct);

    /// <summary>Cancela uma parcela com motivo (acordo refeito, erro de lançamento). Commita.</summary>
    Task<(Receivable? Parcela, FinanceErro? Erro)> CancelarAsync(Guid tenantId, Guid parcelaId, string motivo,
        Guid? atorId, string? atorNome, CancellationToken ct);

    /// <summary>
    /// Vira <c>Pending</c> → <c>Overdue</c> no que passou do vencimento. Devolve quantas mudaram.
    /// NÃO commita: o job compõe com os avisos na mesma transação.
    /// </summary>
    Task<int> MarcarVencidasAsync(Guid tenantId, DateOnly hoje, CancellationToken ct);

    /// <summary>
    /// Parcelas que devem receber aviso hoje: vencidas há exatamente 3 ou 10 dias (FIN-03), com menos
    /// de 2 avisos enviados e nenhum aviso hoje. É o recorte do <c>ReceivableOverdueJob</c>.
    /// </summary>
    Task<IReadOnlyList<Receivable>> ParaAvisarAsync(Guid tenantId, DateOnly hoje, CancellationToken ct);

    /// <summary>
    /// Publica <c>receivable.overdue</c> da parcela e conta o aviso, SEM commitar (o job commita o
    /// lote). Devolve falso quando não deu para montar o aviso (OS inexistente).
    /// </summary>
    Task<bool> PrepararAvisoAsync(Receivable parcela, bool manual, CancellationToken ct);
}

/// <summary>Pedido de "pagar depois" (<c>POST /api/financeiro/os/{osId}/pagar-depois</c>).</summary>
/// <param name="TenantId">Oficina.</param>
/// <param name="OsId">OS que vai sair sem pagamento.</param>
/// <param name="Parcelas">
/// Parcelas explícitas <c>{vencimento, valor}</c> (API §18). Vazio usa <paramref name="Quantidade"/>
/// e <paramref name="PrimeiroVencimento"/> para dividir o saldo — é o que o passo Pagamento manda.
/// </param>
/// <param name="Quantidade">Quantas parcelas gerar quando não vêm explícitas (1–24).</param>
/// <param name="PrimeiroVencimento">Vencimento da 1ª parcela; nulo = 30 dias a partir de hoje.</param>
/// <param name="Observacao">Combinado em texto livre ("leva o cheque na sexta").</param>
/// <param name="AtorId">Quem autorizou (G/O/F — RN-26).</param>
/// <param name="AtorNome">Nome de quem autorizou.</param>
public sealed record PedidoDePagarDepois(
    Guid TenantId,
    Guid OsId,
    IReadOnlyList<ParcelaPedida>? Parcelas = null,
    int? Quantidade = null,
    DateOnly? PrimeiroVencimento = null,
    string? Observacao = null,
    Guid? AtorId = null,
    string? AtorNome = null);

/// <summary>Uma parcela informada pela tela.</summary>
public sealed record ParcelaPedida(DateOnly Vencimento, decimal Valor);

/// <summary>Pedido de quitação de parcela (<c>POST /api/financeiro/receber/{id}/quitar</c>).</summary>
public sealed record PedidoDeQuitacao(
    Guid TenantId,
    Guid ParcelaId,
    PaymentMethod Metodo,
    decimal? Valor = null,
    string? Referencia = null,
    Guid? AtorId = null,
    string? AtorNome = null,
    uint? RowVersion = null);
