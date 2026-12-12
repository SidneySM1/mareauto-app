using MareAuto.API.Common;
using MareAuto.API.Hospedagem;
using MareAuto.Domain.Abstractions;
using MareAuto.Infrastructure.Services.Portfolio;

namespace MareAuto.API.Endpoints.Portfolio;

/// <summary>
/// <c>GET /api/public/portfolio/{idOuSlug}</c> — a vitrine da oficina, sem login. <c>AllowAnonymous</c>
/// dentro de <c>/api/public/</c> e na política de limite <c>public</c> (CONTEXTO §4.4).
///
/// É a única resposta do sistema que qualquer pessoa na internet pode pedir sem ter recebido um link
/// assinado antes — as outras rotas públicas exigem token opaco. Por isso ela é desenhada ao
/// contrário das demais: não há nada aqui que valha proteger, porque só sai o que a oficina VENDE.
/// Sem cliente, sem veículo, sem OS, sem valor faturado, sem selo de nível (NIVEIS §1.5), sem id de
/// filial que não seja o já público.
///
/// AS TRÊS DECISÕES DE SEGURANÇA DESTA ROTA:
/// <list type="bullet">
///   <item><b>um 404 só, com a mesma frase</b>, para "não existe" e para "existe mas está fora do
///   ar". Distinguir os dois transformaria a rota em sonda de existência: quem varresse slugs
///   descobriria quais oficinas usam o sistema e quais ainda não publicaram — informação que não é
///   nossa para dar;</item>
///   <item><b>o recorte de tenant é escrito à mão</b>. Não há usuário logado, então não há claim
///   <c>tenant_id</c> e o filtro global do <c>AppDbContext</c> está DESLIGADO: o
///   <see cref="PortfolioService"/> usa <c>IgnoreQueryFilters()</c> e repete o <c>TenantId</c> da
///   vitrine em cada <c>Where</c>. Errar isto não dá erro nenhum — a página sobe, bonita, mostrando
///   o catálogo de OUTRA oficina;</item>
///   <item><b>a visita é contada fora da resposta</b> (<see cref="ContadorDeVisitasDoPortfolio"/>):
///   escrita bloqueante numa página divulgada em massa é contenção na mesma linha para todo mundo
///   que abriu junto.</item>
/// </list>
///
/// Sem <c>Cache-Control</c> de propósito: a página muda quando a oficina muda o catálogo (ela espera
/// ver o serviço novo lá assim que cadastra) e é ela quem olha o contador de visitas. Se um dia o
/// volume pedir cache, ele entra no proxy com invalidação por slug — não escondido aqui.
/// </summary>
public sealed class PublicPortfolioEndpoints : IEndpointModule
{
    public void MapEndpoints(IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/public/portfolio")
            .WithTags("Público")
            .AllowAnonymous()
            .RequireRateLimiting(LimiteDeRequisicoes.Public);

        g.MapGet("/{idOuSlug}", Obter);
    }

    private static async Task<IResult> Obter(
        string idOuSlug, PortfolioService servico, ContadorDeVisitasDoPortfolio contador,
        IFileStorage storage, CancellationToken ct)
    {
        var vitrine = await servico.PublicaAsync(idOuSlug, ct);
        if (vitrine is null) return PaginaNaoEncontrada();

        // Devolve na hora; a soma acontece depois, em escopo próprio.
        contador.Registrar(vitrine.Vitrine.Id);

        return Results.Ok(PortfolioMapas.Publico(vitrine, storage));
    }

    /// <summary>
    /// A MESMA resposta para vitrine inexistente, vitrine fora do ar, filial de outra oficina e
    /// oficina inativa. A frase fala com o visitante (que provavelmente clicou num link antigo) e
    /// não entrega nada sobre o que existe do outro lado.
    /// </summary>
    private static IResult PaginaNaoEncontrada() =>
        Erros.NotFound("Esta página não está disponível. Confira o link ou procure a oficina pelo WhatsApp.",
            Erros.Codigos.NaoEncontrado);
}
