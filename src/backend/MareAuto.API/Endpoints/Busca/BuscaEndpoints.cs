using MareAuto.API.Common;
using MareAuto.API.Hospedagem;
using MareAuto.Infrastructure.Data;
using MareAuto.Infrastructure.Services.Niveis;
using MareAuto.Infrastructure.Services.Search;
using Microsoft.EntityFrameworkCore;

namespace MareAuto.API.Endpoints.Busca;

/// <summary>
/// <c>GET /api/busca?q=</c> (API §22; BUS-01) — o Ctrl+K do sistema. Uma chamada devolve ordens de
/// serviço, veículos e clientes, mais o <c>tipoDetectado</c> para a paleta destacar o grupo certo.
///
/// Três regras valem aqui:
/// <list type="number">
/// <item><b>Tenant</b>: nada de SQL cru nem <c>IgnoreQueryFilters</c> — tudo passa pelo filtro global
/// do <c>AppDbContext</c>, que recorta por <c>tenant_id</c>. A busca de uma oficina não enxerga dado
/// de outra, e isso tem teste (<c>BuscaGlobalTests</c>).</item>
/// <item><b>Permissão por grupo</b>: cada grupo só é consultado se o papel alcança a chave
/// correspondente (<c>os.ver</c>, <c>veiculos.ver</c>, <c>clientes.ver</c>). Sem nenhuma das três, 403.
/// Mecânico/auxiliar veem só as OS deles; estoquista, só as que esperam peça.</item>
/// <item><b>Telefone</b>: completo só com <c>clientes.telefone_completo</c> RESOLVIDO (a flag
/// <c>MechanicSeesCustomerPhone</c> inclusa); os outros recebem apenas o mascarado.</item>
/// </list>
///
/// Nada aqui escreve, então não há <c>ActivityLog</c> nem <c>Idempotency-Key</c>.
/// </summary>
public sealed class BuscaEndpoints : IEndpointModule
{
    public void MapEndpoints(IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/busca")
            .WithTags("Busca")
            .RequireAuthorization()
            .RequireRateLimiting(LimiteDeRequisicoes.Api);

        g.MapGet("", Buscar);
    }

    private static async Task<IResult> Buscar(AppDbContext db, IGlobalSearchService busca, ITierReader selos,
        HttpContext ctx, CancellationToken ct)
    {
        var q = ctx.Request.Query["q"].FirstOrDefault()?.Trim() ?? string.Empty;
        if (q.Length < TermoDeBusca.MinimoDeCaracteres)
            return Erros.BadRequest($"Digite ao menos {TermoDeBusca.MinimoDeCaracteres} caracteres para buscar.",
                Erros.Codigos.Validacao, new Dictionary<string, string> { ["q"] = "Mínimo de 2 caracteres." });

        var podeOs = Permissoes.Pode(ctx, Permissoes.Os.Ver);
        var podeVeiculos = Permissoes.Pode(ctx, Permissoes.Veiculos.Ver);
        var podeClientes = Permissoes.Pode(ctx, Permissoes.Clientes.Ver);
        if (!podeOs && !podeVeiculos && !podeClientes) return Erros.Forbidden();

        var papel = Usuario.Papel(ctx);
        var escopo = new BuscaGlobalEscopo(
            podeOs, podeVeiculos, podeClientes,
            PodeCriarOs: Permissoes.Pode(ctx, Permissoes.Os.Criar),
            Papel: papel,
            UsuarioId: Usuario.UserId(ctx));

        var resultado = await busca.BuscarAsync(q, escopo, ct);

        // Settings só são lidas quando a permissão está em modo `f` (Mecânico/Auxiliar); nos outros
        // papéis a matriz já decide e a busca não paga uma consulta a mais.
        var precisaDaFlag = Permissoes.ModoDe(Usuario.Role(ctx), Permissoes.Clientes.TelefoneCompleto) == Permissoes.Modo.Flag;
        var settings = precisaDaFlag ? await db.TenantSettings.AsNoTracking().FirstOrDefaultAsync(ct) : null;

        // Selo de nível (API §25) de TODOS os clientes citados na resposta, numa consulta só —
        // 15 resultados não podem virar 15 consultas de nível no Ctrl+K.
        var niveis = await SelosDeNivel.LoteAsync(selos, Usuario.Tenant(ctx), BuscaMapas.ClienteIds(resultado), ct);

        return Results.Ok(BuscaMapas.Resposta(resultado, BuscaMapas.PodeVerTelefone(papel, settings), niveis));
    }
}
