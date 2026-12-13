using System.Text.Json;
using MareAuto.API.Common;
using MareAuto.API.Hospedagem;
using MareAuto.Domain.Abstractions;
using MareAuto.Domain.Entities;
using MareAuto.Domain.Events;
using MareAuto.Infrastructure.Data;
using MareAuto.Infrastructure.Services.Email;
using MareAuto.Infrastructure.Services.Security;
using MareAuto.Infrastructure.Services.Storage;
using Microsoft.EntityFrameworkCore;

namespace MareAuto.API.Endpoints.Auth;

/// <summary>
/// <c>/api/auth</c> (API §1): login, refresh, logout, me, recuperação e redefinição de senha, convite
/// (consulta e aceite) e troca de senha do próprio usuário. Rotas anônimas usam a política <c>auth</c>
/// (10/min/IP) e consultam com <c>IgnoreQueryFilters</c> — fora de requisição autenticada o filtro de
/// tenant já está desligado, mas a intenção fica explícita.
/// </summary>
public sealed class AuthEndpoints : IEndpointModule
{
    public static readonly TimeSpan ValidadeDaRecuperacao = TimeSpan.FromHours(1);

    public void MapEndpoints(IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/auth").WithTags("Auth");

        g.MapPost("/login", Login).AllowAnonymous().RequireRateLimiting(LimiteDeRequisicoes.Auth);
        g.MapPost("/refresh", Refresh).AllowAnonymous().RequireRateLimiting(LimiteDeRequisicoes.Auth);
        g.MapPost("/logout", Logout).RequireAuthorization();
        g.MapGet("/me", Me).RequireAuthorization();
        g.MapPost("/recuperar-senha", RecuperarSenha).AllowAnonymous().RequireRateLimiting(LimiteDeRequisicoes.Auth);
        g.MapPost("/redefinir-senha", RedefinirSenha).AllowAnonymous().RequireRateLimiting(LimiteDeRequisicoes.Auth);
        g.MapGet("/convite/{token}", ConsultarConvite).AllowAnonymous().RequireRateLimiting(LimiteDeRequisicoes.Auth);
        g.MapPost("/convite/{token}/aceitar", AceitarConvite).AllowAnonymous().RequireRateLimiting(LimiteDeRequisicoes.Auth);
        // Troca de senha do próprio usuário. O módulo `equipe` expõe PUT /api/equipe/perfil/senha (API §2) com a mesma regra.
        g.MapPut("/senha", TrocarSenha).RequireAuthorization();
    }

    // ───────────────────────── Login / tokens ─────────────────────────

    private static async Task<IResult> Login(LoginRequest req, AppDbContext db, IPasswordService senhas, JwtService jwt,
        IActivityLogger log, HttpContext ctx, CancellationToken ct)
    {
        var email = req.Email?.Trim().ToLowerInvariant();
        var fields = new Dictionary<string, string>();
        if (string.IsNullOrWhiteSpace(email) || !email.Contains('@')) fields["email"] = "Informe um e-mail válido.";
        if (string.IsNullOrEmpty(req.Senha)) fields["senha"] = "Informe a senha.";
        if (fields.Count > 0) return Erros.Validacao(fields, "Informe e-mail e senha.");

        // O e-mail é único por tenant, não no sistema: um mesmo e-mail em duas oficinas entra na que a senha abrir.
        var candidatos = await db.AppUsers.IgnoreQueryFilters().Where(u => u.Email == email).ToListAsync(ct);
        var tenantIds = candidatos.Select(u => u.TenantId).Distinct().ToList();
        var tenants = await db.Tenants.Where(t => tenantIds.Contains(t.Id)).ToDictionaryAsync(t => t.Id, ct);

        AppUser? autenticado = null;
        var inativo = false;
        foreach (var u in candidatos)
        {
            if (!senhas.Verify(u, req.Senha!)) continue;
            if (!u.IsActive || !tenants.TryGetValue(u.TenantId, out var t) || !t.IsActive) { inativo = true; continue; }
            autenticado = u;
            break;
        }

        if (autenticado is null)
            return inativo
                ? Erros.Forbidden("Usuário desativado. Fale com o gerente.", Erros.Codigos.UsuarioInativo)
                : Erros.Unauthorized("E-mail ou senha incorretos.", Erros.Codigos.CredenciaisInvalidas);

        return Results.Ok(await EmitirTokensAsync(db, senhas, jwt, log, autenticado, tenants[autenticado.TenantId], Usuario.Ip(ctx), "usuario.login", ct));
    }

    private static async Task<IResult> Refresh(RefreshRequest req, AppDbContext db, IPasswordService senhas, JwtService jwt,
        IActivityLogger log, HttpContext ctx, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(req.RefreshToken))
            return Erros.BadRequest("Informe o refreshToken.");

        var hash = senhas.HashToken(req.RefreshToken.Trim());
        var atual = await db.RefreshTokens.IgnoreQueryFilters()
            .Include(r => r.User)
            .FirstOrDefaultAsync(r => r.TokenHash == hash, ct);

        if (atual is null || !atual.Ativo || atual.User is null)
            return Erros.Unauthorized("Sua sessão expirou. Entre de novo.", Erros.Codigos.TokenExpirado);

        var tenant = await db.Tenants.FirstOrDefaultAsync(t => t.Id == atual.TenantId, ct);
        if (tenant is null || !tenant.IsActive || !atual.User.IsActive)
        {
            atual.RevokedAt = DateTime.UtcNow;
            await db.SaveChangesAsync(ct);
            return Erros.Forbidden("Usuário desativado. Fale com o gerente.", Erros.Codigos.UsuarioInativo);
        }

        // Rotação: o antigo morre agora e aponta para o novo (cadeia auditável).
        var (novoToken, novoHash) = senhas.NovoToken();
        atual.RevokedAt = DateTime.UtcNow;
        atual.ReplacedByTokenHash = novoHash;

        var resposta = await EmitirTokensAsync(db, senhas, jwt, log, atual.User, tenant, Usuario.Ip(ctx), null, ct, (novoToken, novoHash));
        return Results.Ok(resposta);
    }

    private static async Task<IResult> Logout(LogoutRequest? req, AppDbContext db, IPasswordService senhas, IActivityLogger log,
        HttpContext ctx, CancellationToken ct)
    {
        var userId = Usuario.UserId(ctx);
        if (!string.IsNullOrWhiteSpace(req?.RefreshToken) && userId is not null)
        {
            var hash = senhas.HashToken(req.RefreshToken.Trim());
            var token = await db.RefreshTokens.FirstOrDefaultAsync(r => r.TokenHash == hash && r.UserId == userId, ct);
            if (token is { RevokedAt: null })
            {
                token.RevokedAt = DateTime.UtcNow;
                log.Log("AppUser", userId.Value, "usuario.logout");
                await db.SaveChangesAsync(ct);
            }
        }
        return Results.NoContent();
    }

    /// <summary>Grava o refresh token (novo ou já gerado na rotação), atualiza LastLoginAt, registra no ActivityLog e devolve o par.</summary>
    private static async Task<TokensResponse> EmitirTokensAsync(AppDbContext db, IPasswordService senhas, JwtService jwt, IActivityLogger log,
        AppUser usuario, Tenant tenant, string ip, string? acaoLog, CancellationToken ct, (string Token, string Hash)? refresh = null)
    {
        var (token, hash) = refresh ?? senhas.NovoToken();
        db.RefreshTokens.Add(new RefreshToken
        {
            TenantId = tenant.Id,
            UserId = usuario.Id,
            TokenHash = hash,
            ExpiresAt = DateTime.UtcNow.Add(jwt.DuracaoRefresh),
            CreatedByIp = ip.Length > 45 ? ip[..45] : ip,
        });
        usuario.LastLoginAt = DateTime.UtcNow;
        if (acaoLog is not null)
            log.Log(tenant.Id, usuario.Id, usuario.Name, "AppUser", usuario.Id, acaoLog, new { ip });
        await db.SaveChangesAsync(ct);

        var (access, expiresIn) = jwt.GerarAccessToken(usuario, tenant);
        return new TokensResponse(access, expiresIn, token,
            new UsuarioLoginDto(usuario.Id, usuario.Name, usuario.Email, usuario.Role.ToString(), tenant.Id, tenant.NomeExibicao));
    }

    // ───────────────────────── Me ─────────────────────────

    private static async Task<IResult> Me(AppDbContext db, IFileStorage storage, HttpContext ctx, CancellationToken ct)
    {
        var userId = Usuario.UserId(ctx);
        if (userId is null || !Usuario.TryTenant(ctx, out var tenantId))
            return Erros.Unauthorized();

        var usuario = await db.AppUsers.AsNoTracking().FirstOrDefaultAsync(u => u.Id == userId, ct);
        var tenant = await db.Tenants.AsNoTracking().FirstOrDefaultAsync(t => t.Id == tenantId, ct);
        if (usuario is null || tenant is null || !usuario.IsActive || !tenant.IsActive)
            return Erros.Forbidden("Usuário desativado. Fale com o gerente.", Erros.Codigos.UsuarioInativo);

        var settings = await db.TenantSettings.AsNoTracking().FirstOrDefaultAsync(ct);

        JsonElement? preferencias = null;
        if (!string.IsNullOrWhiteSpace(usuario.PreferencesJson))
        {
            try { preferencias = JsonSerializer.Deserialize<JsonElement>(usuario.PreferencesJson); }
            catch (JsonException) { preferencias = null; }
        }

        return Results.Ok(new MeResponse(
            // Foto e logo saem como URL montada AGORA: no banco está a chave, que não vence
            // (EnderecoDeArquivo). A foto é assinada porque o escopo é privado; o logo vai pela rota
            // estável, que é pública e serve a mesma URL para sempre.
            new UsuarioMeDto(usuario.Id, usuario.Name, usuario.Role.ToString(), FotoDePerfil.Url(storage, usuario), usuario.CalendarColor,
                usuario.Email, Rotulos.Papel(usuario.Role), usuario.BranchId, usuario.Phone),
            new TenantResumoDto(tenant.Id, tenant.NomeExibicao, tenant.Timezone, EnderecoDeArquivo.Estavel(tenant.LogoUrl), tenant.Phone, tenant.Slug),
            new ModulosDto(
                Estoque: settings?.StockEnabled ?? false,
                Financeiro: settings?.FinanceEnabled ?? false,
                Comissao: (settings?.FinanceEnabled ?? false) && (settings?.CommissionEnabled ?? false),
                Pesquisa: settings?.SurveyEnabled ?? true,
                Radar: settings?.RadarEnabled ?? true,
                Filiais: settings?.MultiBranchEnabled ?? false),
            Permissoes.Efetivas(usuario.Role, settings),
            Permissoes.ModosEfetivos(usuario.Role, settings),
            preferencias));
    }

    // ───────────────────────── Recuperação de senha ─────────────────────────

    private static async Task<IResult> RecuperarSenha(RecuperarSenhaRequest req, AppDbContext db, IPasswordService senhas, IUnitOfWork uow,
        IActivityLogger log, IConfiguration cfg, EntregaDeAcessoPorEmail entrega, CancellationToken ct)
    {
        var email = req.Email?.Trim().ToLowerInvariant();
        // Sempre 204: não revela se o e-mail existe (API §1).
        if (string.IsNullOrWhiteSpace(email) || !email.Contains('@')) return Results.NoContent();

        var usuarios = await db.AppUsers.IgnoreQueryFilters()
            .Where(u => u.Email == email && u.IsActive && u.PasswordHash != null)
            .ToListAsync(ct);
        if (usuarios.Count == 0) return Results.NoContent();

        var tenantIds = usuarios.Select(u => u.TenantId).Distinct().ToList();
        var tenants = await db.Tenants.Where(t => tenantIds.Contains(t.Id) && t.IsActive).ToDictionaryAsync(t => t.Id, ct);

        // O mesmo e-mail pode ter conta em duas oficinas: sai um link por oficina, cada um dizendo
        // de qual é. A entrega fica para depois do commit — ver a chamada lá embaixo.
        var paraEnviar = new List<(string Email, string Nome, string Oficina, string Link, DateTime Expira)>();

        foreach (var u in usuarios)
        {
            if (!tenants.TryGetValue(u.TenantId, out var tenant)) continue;
            var (token, hash) = senhas.NovoToken();
            var expira = DateTime.UtcNow.Add(ValidadeDaRecuperacao);
            u.PasswordResetTokenHash = hash;
            u.PasswordResetExpiresAt = expira;

            var link = $"{BaseDoApp(cfg)}/redefinir-senha/{token}";
            db.AddEvent(new TeamPasswordResetEvent(tenant.Id, u.Id, u.Name, u.Email, link, expira, tenant.NomeExibicao));
            log.Log(tenant.Id, u.Id, u.Name, "AppUser", u.Id, "usuario.recuperacao_solicitada");
            paraEnviar.Add((u.Email, u.Name, tenant.NomeExibicao, link, expira));
        }

        await uow.CommitAsync(ct);

        // DEPOIS do commit, e nunca antes: o hash do token só vale quando está gravado, e um e-mail
        // que chega na frente leva a pessoa a um link que o banco ainda não conhece.
        //
        // A resposta é 204 de qualquer jeito — enviado, falhado ou sem SES. Dizer "não conseguimos
        // enviar" aqui contaria que aquele e-mail existe no sistema, que é exatamente o que o 204
        // genérico esconde. Quando não sai, o link vai para o log com o motivo (ver a entrega).
        foreach (var (destinatario, nome, oficina, link, expira) in paraEnviar)
            await entrega.RecuperacaoDeSenhaAsync(destinatario, nome, oficina, link, expira, ct);

        return Results.NoContent();
    }

    private static async Task<IResult> RedefinirSenha(RedefinirSenhaRequest req, AppDbContext db, IPasswordService senhas,
        IActivityLogger log, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(req.Token)) return Erros.NotFound("Link inválido. Peça uma nova recuperação de senha.", Erros.Codigos.LinkInvalido);
        if (senhas.ValidarPolitica(req.NovaSenha) is { } erro) return Erros.Validacao(new Dictionary<string, string> { ["novaSenha"] = erro });

        var hash = senhas.HashToken(req.Token.Trim());
        var usuario = await db.AppUsers.IgnoreQueryFilters().FirstOrDefaultAsync(u => u.PasswordResetTokenHash == hash, ct);
        if (usuario is null || !usuario.IsActive)
            return Erros.NotFound("Link inválido. Peça uma nova recuperação de senha.", Erros.Codigos.LinkInvalido);
        if (usuario.PasswordResetExpiresAt is null || usuario.PasswordResetExpiresAt < DateTime.UtcNow)
            return Erros.Gone("Este link expirou. Peça uma nova recuperação de senha.", Erros.Codigos.LinkExpirado);

        usuario.PasswordHash = senhas.Hash(usuario, req.NovaSenha!);
        usuario.PasswordResetTokenHash = null;
        usuario.PasswordResetExpiresAt = null;
        await RevogarSessoesAsync(db, usuario.Id, ct);
        log.Log(usuario.TenantId, usuario.Id, usuario.Name, "AppUser", usuario.Id, "usuario.senha_redefinida", highlight: true);
        await db.SaveChangesAsync(ct);
        return Results.NoContent();
    }

    // ───────────────────────── Convite ─────────────────────────

    private static async Task<IResult> ConsultarConvite(string token, AppDbContext db, IPasswordService senhas, CancellationToken ct)
    {
        var (usuario, tenant, erro) = await LocalizarConviteAsync(token, db, senhas, ct);
        if (erro is not null) return erro;
        return Results.Ok(new ConviteResponse(tenant!.NomeExibicao, usuario!.Role.ToString(), Rotulos.Papel(usuario.Role),
            usuario.Name, usuario.Email, usuario.InviteExpiresAt!.Value));
    }

    private static async Task<IResult> AceitarConvite(string token, AceitarConviteRequest req, AppDbContext db, IPasswordService senhas,
        JwtService jwt, IActivityLogger log, HttpContext ctx, CancellationToken ct)
    {
        var fields = new Dictionary<string, string>();
        var nome = req.Nome?.Trim();
        if (string.IsNullOrWhiteSpace(nome) || nome.Length < 2) fields["nome"] = "Informe seu nome.";
        if (senhas.ValidarPolitica(req.Senha) is { } erroSenha) fields["senha"] = erroSenha;
        if (fields.Count > 0) return Erros.Validacao(fields);

        var (usuario, tenant, erro) = await LocalizarConviteAsync(token, db, senhas, ct);
        if (erro is not null) return erro;

        usuario!.Name = nome!.Length > 120 ? nome[..120] : nome;
        usuario.PasswordHash = senhas.Hash(usuario, req.Senha!);
        usuario.IsActive = true;
        usuario.InviteTokenHash = null;
        usuario.InviteExpiresAt = null;

        var resposta = await EmitirTokensAsync(db, senhas, jwt, log, usuario, tenant!, Usuario.Ip(ctx), "usuario.convite_aceito", ct);
        return Results.Ok(resposta);
    }

    private static async Task<(AppUser? Usuario, Tenant? Tenant, IResult? Erro)> LocalizarConviteAsync(string token, AppDbContext db,
        IPasswordService senhas, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(token) || token.Length > 128)
            return (null, null, Erros.NotFound("Convite inválido. Peça um novo convite ao gerente.", Erros.Codigos.ConviteInvalido));

        var hash = senhas.HashToken(token.Trim());
        var usuario = await db.AppUsers.IgnoreQueryFilters().FirstOrDefaultAsync(u => u.InviteTokenHash == hash, ct);
        if (usuario is null)
            return (null, null, Erros.NotFound("Convite inválido. Peça um novo convite ao gerente.", Erros.Codigos.ConviteInvalido));
        if (usuario.InviteExpiresAt is null || usuario.InviteExpiresAt < DateTime.UtcNow)
            return (null, null, Erros.Gone("Este convite expirou. Peça um novo convite ao gerente.", Erros.Codigos.ConviteExpirado));

        var tenant = await db.Tenants.FirstOrDefaultAsync(t => t.Id == usuario.TenantId, ct);
        if (tenant is null || !tenant.IsActive)
            return (null, null, Erros.NotFound("Convite inválido. Peça um novo convite ao gerente.", Erros.Codigos.ConviteInvalido));

        return (usuario, tenant, null);
    }

    // ───────────────────────── Troca de senha ─────────────────────────

    private static async Task<IResult> TrocarSenha(TrocarSenhaRequest req, AppDbContext db, IPasswordService senhas, IActivityLogger log,
        HttpContext ctx, CancellationToken ct)
    {
        var userId = Usuario.UserId(ctx);
        if (userId is null) return Erros.Unauthorized();

        var fields = new Dictionary<string, string>();
        if (string.IsNullOrEmpty(req.SenhaAtual)) fields["senhaAtual"] = "Informe a senha atual.";
        if (senhas.ValidarPolitica(req.NovaSenha) is { } erro) fields["novaSenha"] = erro;
        if (fields.Count > 0) return Erros.Validacao(fields);

        var usuario = await db.AppUsers.FirstOrDefaultAsync(u => u.Id == userId, ct);
        if (usuario is null || !usuario.IsActive) return Erros.Forbidden("Usuário desativado. Fale com o gerente.", Erros.Codigos.UsuarioInativo);
        if (!senhas.Verify(usuario, req.SenhaAtual!))
            return Erros.Validacao(new Dictionary<string, string> { ["senhaAtual"] = "Senha atual incorreta." });

        usuario.PasswordHash = senhas.Hash(usuario, req.NovaSenha!);
        await RevogarSessoesAsync(db, usuario.Id, ct);
        log.Log("AppUser", usuario.Id, "usuario.senha_alterada", highlight: true);
        await db.SaveChangesAsync(ct);
        return Results.NoContent();
    }

    // ───────────────────────── Utilitários ─────────────────────────

    /// <summary>Revoga todos os refresh tokens vivos do usuário (senha trocada/redefinida → sessões caem).</summary>
    private static async Task RevogarSessoesAsync(AppDbContext db, Guid userId, CancellationToken ct)
    {
        var agora = DateTime.UtcNow;
        var vivos = await db.RefreshTokens.IgnoreQueryFilters()
            .Where(r => r.UserId == userId && r.RevokedAt == null && r.ExpiresAt > agora)
            .ToListAsync(ct);
        foreach (var r in vivos) r.RevokedAt = agora;
    }

    /// <summary>Origem do front para montar links (<c>App:BaseUrl</c>; padrão Vite em dev).</summary>
    public static string BaseDoApp(IConfiguration cfg) =>
        (cfg["App:BaseUrl"] ?? "http://localhost:5173").TrimEnd('/');
}
