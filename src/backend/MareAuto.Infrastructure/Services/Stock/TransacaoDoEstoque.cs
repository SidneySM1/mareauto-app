using MareAuto.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace MareAuto.Infrastructure.Services.Stock;

/// <summary>
/// Abre a transação quando a operação de estoque mistura a escrita do estoque com a chamada ao
/// módulo <c>execucao</c> (<c>IPartRequestService.AtualizarAsync</c>, que tem o <c>CommitAsync</c>
/// dele dentro).
///
/// <b>Por que isto existe.</b> Entregar uma peça são DUAS escritas que não podem andar separadas: a
/// baixa de saldo (nossa) e o <c>PartRequest</c> → <c>Delivered</c> com a transição T25 da OS (do
/// pátio). O <c>IUnitOfWork.CommitAsync</c> abre transação quando não há nenhuma — mas aí a nossa
/// baixa e a mudança de status comitariam em momentos diferentes, e um erro no meio deixaria o pior
/// cenário possível: saldo baixado numa OS que continua "aguardando peças", ou a OS liberada com a
/// peça ainda na prateleira. Abrindo a transação aqui, os <c>CommitAsync</c> de dentro a
/// REAPROVEITAM (é o que o <c>UnitOfWork</c> documenta fazer) e tudo volta atrás junto.
///
/// Mesmo desenho do <c>TransacaoDoPatio</c> do módulo <c>execucao</c>, escrito no nosso namespace
/// para os dois módulos não dependerem do helper um do outro.
/// </summary>
internal static class TransacaoDoEstoque
{
    /// <summary>
    /// Roda <paramref name="corpo"/> numa transação própria (ou na que já estiver aberta, sem abrir a
    /// segunda) e confirma só quando <paramref name="sucesso"/> aprova o resultado. Erro de negócio
    /// DEVOLVIDO pelo serviço desfaz a transação do mesmo jeito que uma exceção — é o que garante
    /// que um "saldo insuficiente" no terceiro item do recebimento não deixe os dois primeiros
    /// gravados.
    /// </summary>
    public static async Task<T> NaTransacaoAsync<T>(AppDbContext db, Func<Task<T>> corpo, Func<T, bool> sucesso,
        CancellationToken ct)
    {
        var propria = db.Database.CurrentTransaction is null && db.Database.IsRelational();
        var tx = propria ? await db.Database.BeginTransactionAsync(ct) : null;
        try
        {
            var resultado = await corpo();
            if (tx is not null)
            {
                if (sucesso(resultado)) await tx.CommitAsync(ct);
                else await tx.RollbackAsync(CancellationToken.None);
            }
            return resultado;
        }
        catch
        {
            if (tx is not null) await tx.RollbackAsync(CancellationToken.None);
            throw;
        }
        finally
        {
            if (tx is not null) await tx.DisposeAsync();
        }
    }
}
