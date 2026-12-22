using MareAuto.Infrastructure.Services.Finance;
using Microsoft.EntityFrameworkCore;

namespace MareAuto.Infrastructure.Data.Seed;

/// <summary>
/// Seed de contas a pagar (FIN-05). O hook <c>PorTenant</c> semeia as categorias de despesa em
/// TODO provisionamento — demo ou não —, porque categoria de despesa é conteúdo inicial que
/// qualquer oficina quer ter, do mesmo jeito que os tipos de manutenção e o catálogo de serviços.
///
/// <para>
/// Idempotente: compara por <c>Code</c> e só cria o que falta, então rodar a cada arranque não
/// duplica nem sobrescreve o nome que a oficina editou.
/// </para>
/// </summary>
public static partial class SeedData
{
    private static bool _hooksContasAPagarRegistrados;

    public static void RegistrarHooksContasAPagar()
    {
        if (_hooksContasAPagarRegistrados) return;
        _hooksContasAPagarRegistrados = true;
        PorTenant.Add(SeedCategoriasDeDespesaAsync);

        // ── NÃO HÁ HOOK `Demo` AQUI, e isso é decisão, não esquecimento ──────────────────────
        //
        // O plano previa semear contas de demonstração (um aluguel recorrente, uma vencida, uma
        // paga, uma vinda de pedido de compra). Foi recusado em 22/12/2026, no mesmo dia em que o
        // seed de demonstração criou 91 OS fantasmas na oficina do Rubens.
        //
        // O que aconteceu lá: a limpeza dos dados de demonstração apagou TODA OS, e o seed decide
        // se já rodou perguntando `if (jaTemOs) return;`. Sem OS nenhuma, a resposta virou "ainda
        // não rodei", e no arranque seguinte ele semeou tudo de novo — em cima do único carro que
        // sobrara, que era órfão.
        //
        // Guarda por AUSÊNCIA DE DADO é frágil por natureza: ela confunde "nunca rodou" com
        // "rodou e alguém limpou". Enquanto não houver um marcador de "este tenant já foi
        // semeado" em disco, cada hook `Demo` novo é mais uma chance de a mesma coisa acontecer —
        // e numa oficina em operação o estrago é dívida inventada em nome dela.
        //
        // O custo de não ter: a demonstração abre A pagar vazia. O estado vazio da tela convida a
        // lançar e explica o que entra sozinho, então ele se defende. É barato perto do outro lado.
    }

    /// <summary>
    /// Mesma rotina do <c>POST /api/financeiro/categorias/restaurar-padrao</c>.
    ///
    /// <para>
    /// <c>IgnoreQueryFilters()</c> é obrigatório: o seed roda com o tenant atual LIMPO, então sem
    /// isto a consulta acharia zero categorias e recriaria tudo a cada arranque — e o índice único
    /// transformaria o provisionamento em erro.
    /// </para>
    /// </summary>
    public static async Task SeedCategoriasDeDespesaAsync(AppDbContext db, Guid tenantId, CancellationToken ct)
    {
        var existentes = await db.ExpenseCategories.IgnoreQueryFilters()
            .Where(c => c.TenantId == tenantId)
            .Select(c => c.Code)
            .ToListAsync(ct);

        var novas = ExpenseCategorySeedDefaults.Faltantes(tenantId, existentes);
        if (novas.Count == 0) return;

        db.ExpenseCategories.AddRange(novas);
        await db.SaveChangesAsync(ct);
    }
}
