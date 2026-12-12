using MareAuto.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace MareAuto.Infrastructure.Services.Portfolio;

/// <summary>
/// <c>ViewCount</c> e <c>LastViewedAt</c> da vitrine pública — FORA do caminho da resposta.
///
/// A página pública é a única do sistema que qualquer pessoa na internet abre, e o número de
/// visitas é estatística: ninguém decide nada com ele dentro da mesma requisição. Gravar no meio da
/// resposta somaria um round-trip de ESCRITA a toda abertura da página, e um pico de divulgação
/// (link no status do WhatsApp) viraria contenção de escrita na mesma linha para todo mundo que
/// abriu junto.
///
/// Por isso o mesmo desenho do <c>AiCallLogger</c>: ESCOPO PRÓPRIO, <c>SaveChanges</c> próprio e
/// falha que só vira log. Duas diferenças de propósito:
/// <list type="bullet">
///   <item><b>não é esperado</b>: <see cref="Registrar"/> devolve na hora e a tarefa termina depois
///   da resposta. Contador perdido num reinício é contador perdido; página lenta é dano real;</item>
///   <item><b>é UPDATE, não read-modify-write</b>: <c>ExecuteUpdateAsync</c> manda
///   <c>view_count = view_count + 1</c> para o banco somar. Ler a linha, incrementar em memória e
///   salvar perderia visitas simultâneas (e ainda carimbaria <c>UpdatedAt</c>, fazendo "a oficina
///   editou a vitrine" aparecer na auditoria a cada abertura da página).</item>
/// </list>
/// </summary>
public sealed class ContadorDeVisitasDoPortfolio
{
    private readonly IServiceScopeFactory _escopos;
    private readonly ILogger<ContadorDeVisitasDoPortfolio> _log;

    public ContadorDeVisitasDoPortfolio(IServiceScopeFactory escopos, ILogger<ContadorDeVisitasDoPortfolio> log)
    {
        _escopos = escopos;
        _log = log;
    }

    /// <summary>
    /// Anota a visita e devolve imediatamente. Sem <c>CancellationToken</c> da requisição de
    /// propósito: o token é cancelado QUANDO a resposta termina, que é exatamente quando esta
    /// gravação costuma estar acontecendo.
    /// </summary>
    public void Registrar(Guid vitrineId) => _ = EmSegundoPlanoAsync(vitrineId);

    private async Task EmSegundoPlanoAsync(Guid vitrineId)
    {
        try
        {
            using var escopo = _escopos.CreateScope();
            var db = escopo.ServiceProvider.GetRequiredService<AppDbContext>();
            await IncrementarAsync(db, vitrineId, CancellationToken.None);
        }
        catch (Exception ex)
        {
            // Estatística não derruba a vitrine de ninguém.
            _log.LogWarning(ex, "Não foi possível contar a visita da vitrine {Vitrine}.", vitrineId);
        }
    }

    /// <summary>
    /// O UPDATE em si, com o tenant recortado pelo <c>Id</c> da própria vitrine.
    /// <c>IgnoreQueryFilters</c> porque o escopo de fora da requisição não tem tenant nos claims —
    /// e, como o <c>Id</c> é a chave primária, não há como alcançar a linha de outra oficina.
    /// </summary>
    public static Task<int> IncrementarAsync(AppDbContext db, Guid vitrineId, CancellationToken ct)
    {
        var agora = (DateTime?)DateTime.UtcNow;
        return db.PortfolioSettings.IgnoreQueryFilters()
            .Where(p => p.Id == vitrineId)
            .ExecuteUpdateAsync(s => s
                .SetProperty(p => p.ViewCount, p => p.ViewCount + 1)
                .SetProperty(p => p.LastViewedAt, agora), ct);
    }
}
