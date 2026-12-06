using MareAuto.API.Common;
using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;
using MareAuto.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace MareAuto.API.Endpoints.Catalogo;

/// <summary>
/// Regras de acesso e de contexto que todas as rotas do catálogo repetem (REQUISITOS §3):
/// quem pode editar o quê, quem vê custo de peça, qual é o valor-hora da oficina e se o módulo
/// Estoque está ligado. Fica num lugar só para a resposta nunca discordar entre as abas.
/// </summary>
internal static class CatalogoAcesso
{
    /// <summary>Contexto da oficina para montar as respostas (uma consulta por requisição).</summary>
    internal sealed record Contexto(decimal ValorHoraPadrao, bool EstoqueLigado);

    internal static async Task<Contexto> ContextoAsync(AppDbContext db, CancellationToken ct)
    {
        var s = await db.TenantSettings
            .Select(x => new { x.DefaultHourlyRate, x.StockEnabled })
            .FirstOrDefaultAsync(ct);
        return new Contexto(s?.DefaultHourlyRate ?? 120.00m, s?.StockEnabled ?? false);
    }

    /// <summary>
    /// Edição do catálogo. A matriz dá <c>catalogo.editar</c> ao Estoquista SÓ para peças
    /// (REQUISITOS §3): serviços, kits e fornecedores ficam com Dono, Gerente e Recepção.
    /// </summary>
    internal static IResult? ExigirEdicao(HttpContext ctx, bool pecas)
    {
        if (Permissoes.Exigir(ctx, Permissoes.Catalogo.Editar) is { } erro) return erro;

        if (!pecas && Usuario.Papel(ctx) == UserRole.Stock)
            return Erros.Forbidden("O estoquista pode editar apenas as peças do catálogo. Peça ao gerente para alterar serviços, kits e fornecedores.");

        return null;
    }

    internal static bool PodeEditar(HttpContext ctx, bool pecas) => ExigirEdicao(ctx, pecas) is null;

    /// <summary>Custo, custo médio e markup da peça só para quem tem <c>catalogo.ver_custo_peca</c>.</summary>
    internal static bool PodeVerCusto(HttpContext ctx) => Permissoes.Pode(ctx, Permissoes.Catalogo.VerCustoPeca);

    /// <summary>
    /// <c>xmin</c> da peça (API §0, <c>rowVersion</c>). Nulo fora do PostgreSQL — nos testes em
    /// SQLite a coluna de sistema não existe e a rota segue sem checagem de concorrência.
    /// </summary>
    internal static uint? RowVersion(AppDbContext db, Part peca)
    {
        var entry = db.Entry(peca);
        return entry.Metadata.FindProperty("xmin") is null ? null : entry.Property<uint>("xmin").CurrentValue;
    }

    /// <summary>Compara o <c>rowVersion</c> recebido com o atual; <c>true</c> = alguém editou antes.</summary>
    internal static bool ConflitoDeEdicao(AppDbContext db, Part peca, uint? recebido)
    {
        if (recebido is null) return false;
        var atual = RowVersion(db, peca);
        return atual is not null && atual != recebido;
    }
}
