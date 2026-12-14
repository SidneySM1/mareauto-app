using MareAuto.API.Common;
using MareAuto.Domain.Entities;
using MareAuto.Infrastructure.Data;
using MareAuto.Infrastructure.Services.Push;
using MareAuto.Infrastructure.Services.Security;
using Microsoft.EntityFrameworkCore;

namespace MareAuto.API.Endpoints.Mensagens;

/// <summary>
/// <c>/api/push</c>: as inscrições de notificação no navegador, sempre do usuário LOGADO. Não existe
/// rota para inscrever ou listar o aparelho de outra pessoa, nem com permissão de dono — o endereço
/// de push é credencial de entrega, e quem o tiver manda aviso para aquele aparelho.
/// </summary>
public sealed class PushEndpoints : IEndpointModule
{
    public void MapEndpoints(IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/push").WithTags("Push").RequireAuthorization();

        g.MapGet("/chave", Chave);
        g.MapPost("/inscricoes", Inscrever);
        // POST para descadastrar, e não DELETE: o endpoint vem no CORPO (tem mais de 200 caracteres e
        // uma barra a cada dois) e DELETE com corpo é recusado por proxy e cache pelo caminho.
        g.MapPost("/inscricoes/remover", Remover);
    }

    /// <summary>
    /// O que o front precisa saber ANTES de pedir permissão: a chave pública (vai em
    /// <c>applicationServerKey</c>) e se o servidor sabe mandar push. Sem par configurado devolve
    /// <c>configurado: false</c> com o motivo, em vez de 404 ou de uma chave vazia — assim a tela
    /// pode dizer "o administrador ainda não ligou isto" em vez de o botão não fazer nada.
    /// </summary>
    private static IResult Chave(HttpContext ctx, ConfiguracaoDoWebPush cfg)
    {
        if (Usuario.UserId(ctx) is null) return Erros.Unauthorized();
        return Results.Ok(new ChaveDePushResponse(cfg.Configurado, cfg.Configurado ? cfg.ChavePublica : null,
            cfg.Configurado ? null : cfg.Problema ?? "As notificações no navegador não foram configuradas neste servidor."));
    }

    /// <summary>
    /// Grava (ou atualiza) a inscrição deste navegador. É UPSERT pelo endpoint: o navegador renova a
    /// inscrição por conta própria de tempos em tempos e reapresenta o mesmo endereço com chaves
    /// novas — inserir outra linha faria o aparelho apitar duas vezes por aviso.
    /// </summary>
    private static async Task<IResult> Inscrever(InscreverPushRequest corpo, HttpContext ctx, AppDbContext db,
        ConfiguracaoDoWebPush cfg, CancellationToken ct)
    {
        if (Permissoes.Exigir(ctx, Permissoes.Notificacoes.Proprias) is { } erro) return erro;
        if (Usuario.UserId(ctx) is not Guid userId) return Erros.Unauthorized();
        var tenantId = Usuario.Tenant(ctx);

        if (!cfg.Configurado)
            return Erros.Conflict(cfg.Problema ?? "As notificações no navegador não foram configuradas neste servidor.", "push_sem_vapid");

        if (Validar(corpo) is { } problema) return Erros.BadRequest(problema);

        var inscricao = await db.PushSubscriptions
            .FirstOrDefaultAsync(s => s.TenantId == tenantId && s.Endpoint == corpo.Endpoint, ct);

        if (inscricao is null)
        {
            inscricao = new PushSubscription { TenantId = tenantId, Endpoint = corpo.Endpoint.Trim() };
            db.PushSubscriptions.Add(inscricao);
        }

        // O mesmo navegador pode ter trocado de pessoa (computador compartilhado da recepção): o dono
        // da inscrição passa a ser quem está logado AGORA, senão o aviso iria para quem saiu.
        inscricao.UserId = userId;
        inscricao.P256dh = corpo.P256dh.Trim();
        inscricao.Auth = corpo.Auth.Trim();
        inscricao.UserAgent = Corta(ctx.Request.Headers.UserAgent.ToString(), 300);
        // Reinscrever RESSUSCITA: é exatamente o que a pessoa quis dizer ao tocar o botão de novo
        // depois de ter limpado os dados do navegador.
        inscricao.DesativadaEm = null;
        inscricao.UltimoErro = null;

        await db.SaveChangesAsync(ct);
        return Results.Ok(new InscricaoDePushResponse(inscricao.Id, inscricao.CreatedAt));
    }

    private static async Task<IResult> Remover(RemoverPushRequest corpo, HttpContext ctx, AppDbContext db, CancellationToken ct)
    {
        if (Usuario.UserId(ctx) is not Guid userId) return Erros.Unauthorized();
        var tenantId = Usuario.Tenant(ctx);

        if (string.IsNullOrWhiteSpace(corpo.Endpoint)) return Erros.BadRequest("Informe o endpoint da inscrição.");

        // Só a PRÓPRIA inscrição, e some de verdade: quem desligou o aviso não quer uma linha
        // "desativada" que um bug de reativação possa trazer de volta.
        var removidas = await db.PushSubscriptions
            .Where(s => s.TenantId == tenantId && s.UserId == userId && s.Endpoint == corpo.Endpoint)
            .ExecuteDeleteAsync(ct);

        return Results.Ok(new { removidas });
    }

    /// <summary>
    /// Confere o que o navegador mandou. Pública e pura para o teste cobrir cada recusa sem HTTP —
    /// e vale a pena conferir aqui: chave torta só daria sinal muito depois, no worker, como um push
    /// que ninguém recebe.
    /// </summary>
    public static string? Validar(InscreverPushRequest corpo)
    {
        if (string.IsNullOrWhiteSpace(corpo.Endpoint)) return "Informe o endpoint da inscrição.";
        if (!Uri.TryCreate(corpo.Endpoint, UriKind.Absolute, out var url) || url.Scheme != Uri.UriSchemeHttps)
            return "O endpoint da inscrição precisa ser uma URL https.";
        if (corpo.Endpoint.Length > 500) return "O endpoint da inscrição é longo demais.";

        if (!Base64Url.TryDecode(corpo.P256dh ?? "", out var p256dh)
            || p256dh.Length != CriptografiaDeWebPush.TamanhoDaChavePublica || p256dh[0] != 0x04)
            return "A chave p256dh do navegador veio fora do formato esperado.";

        // 16 bytes é o que a RFC 8291 §3.2 manda; nenhum navegador manda outra coisa, e aceitar
        // tamanho diferente só adiaria a descoberta do problema para o worker.
        if (!Base64Url.TryDecode(corpo.Auth ?? "", out var auth) || auth.Length != 16)
            return "O segredo de autenticação do navegador veio fora do formato esperado.";

        return null;
    }

    private static string? Corta(string? v, int max) =>
        string.IsNullOrWhiteSpace(v) ? null : v.Length <= max ? v : v[..max];
}

public sealed record InscreverPushRequest(string Endpoint, string P256dh, string Auth);

public sealed record RemoverPushRequest(string Endpoint);

public sealed record ChaveDePushResponse(bool Configurado, string? ChavePublica, string? Motivo);

public sealed record InscricaoDePushResponse(Guid Id, DateTime CriadaEm);
