using MareAuto.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace MareAuto.Infrastructure.Services.Execution;

/// <summary>
/// Abre a transação quando o pátio mistura escrita do EF com escrita CRUA pela
/// <see cref="ExecucaoBridge"/> (os itens do orçamento).
///
/// <b>Por que isto existe.</b> O <c>IUnitOfWork.CommitAsync</c> abre a transação ele mesmo quando não
/// há nenhuma — mas aí já é tarde: os <c>UPDATE</c>s da ponte rodaram ANTES, em auto-commit, e
/// ficariam gravados mesmo se a transição da OS fosse recusada depois. O sintoma seria o pior
/// possível: itens marcados como feitos numa OS que continuou "Em execução". Abrindo a transação
/// aqui, o <c>CommitAsync</c> a REAPROVEITA (é o que ele documenta fazer) e tudo volta atrás junto.
/// </summary>
internal static class TransacaoDoPatio
{
    /// <summary>
    /// Roda <paramref name="corpo"/> numa transação própria (ou na que já estiver aberta, sem abrir a
    /// segunda) e confirma só quando <paramref name="sucesso"/> aprova o resultado. Erro de negócio
    /// devolvido pelo serviço desfaz a transação do mesmo jeito que uma exceção.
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
