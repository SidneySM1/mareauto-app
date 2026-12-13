using System.Security.Cryptography;
using System.Text;
using MareAuto.API.Common;
using MareAuto.API.Hospedagem;
using MareAuto.Domain.Abstractions;
using MareAuto.Domain.Common;
using MareAuto.Domain.Events;
using MareAuto.Infrastructure.Data;
using MareAuto.Infrastructure.Data.Seed;
using MareAuto.Infrastructure.Services.Common;
using MareAuto.Infrastructure.Services.Email;
using Microsoft.EntityFrameworkCore;

namespace MareAuto.API.Endpoints.Auth;

/// <summary>
/// <c>POST /api/admin/tenants</c> (API §1; FUN-08): provisionamento de oficina protegido pelo header
/// <c>X-Admin-Key</c> (= <c>Admin:Key</c>), fora da matriz de papéis. Cria tenant + settings + filial +
/// sequências + Owner com convite, roda os seeds por tenant e publica <c>team.invited</c>.
/// </summary>
public sealed class AdminEndpoints : IEndpointModule
{
    public const string HeaderChave = "X-Admin-Key";

    public void MapEndpoints(IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/admin").WithTags("Admin");
        g.MapPost("/tenants", CriarTenant).AllowAnonymous().RequireRateLimiting(LimiteDeRequisicoes.Auth);
    }

    private static async Task<IResult> CriarTenant(NovoTenantRequest req, AppDbContext db, IUnitOfWork uow, IActivityLogger log,
        IConfiguration cfg, EntregaDeAcessoPorEmail entrega, HttpContext ctx, CancellationToken ct)
    {
        if (!ChaveValida(ctx, cfg))
            return Erros.Unauthorized("Chave de administração inválida.", Erros.Codigos.AdminKeyInvalida);

        var fields = new Dictionary<string, string>();
        var nome = req.Nome?.Trim();
        if (string.IsNullOrWhiteSpace(nome) || nome.Length < 2) fields["nome"] = "Informe o nome da oficina.";
        if (!string.IsNullOrWhiteSpace(req.Cnpj) && !Documentos.CnpjValido(req.Cnpj)) fields["cnpj"] = "CNPJ inválido. Confira os dígitos.";
        if (!string.IsNullOrWhiteSpace(req.Telefone) && !Telefone.EhValido(req.Telefone)) fields["telefone"] = "Telefone inválido. Use DDD + número, ex.: (85) 99999-0000.";
        if (!string.IsNullOrWhiteSpace(req.Timezone) && !FusoHorario.EhValido(req.Timezone)) fields["timezone"] = "Fuso horário desconhecido. Use um id IANA, ex.: America/Sao_Paulo.";

        var ownerNome = req.Owner?.Nome?.Trim();
        var ownerEmail = req.Owner?.Email?.Trim().ToLowerInvariant();
        if (string.IsNullOrWhiteSpace(ownerNome)) fields["owner.nome"] = "Informe o nome do dono.";
        if (string.IsNullOrWhiteSpace(ownerEmail) || !ownerEmail.Contains('@') || ownerEmail.Length > 160) fields["owner.email"] = "Informe um e-mail válido para o dono.";
        if (!string.IsNullOrWhiteSpace(req.Owner?.Telefone) && !Telefone.EhValido(req.Owner.Telefone)) fields["owner.telefone"] = "Telefone do dono inválido.";
        if (fields.Count > 0) return Erros.Validacao(fields);

        // O login é só por e-mail (API §1), então o e-mail do Owner precisa ser inédito no sistema inteiro.
        if (await db.AppUsers.IgnoreQueryFilters().AnyAsync(u => u.Email == ownerEmail, ct))
            return Erros.Conflict("Já existe um usuário com este e-mail. Use outro e-mail para o dono.", Erros.Codigos.EmailJaCadastrado);

        var r = await SeedData.ProvisionarTenantAsync(db, new SeedData.NovoTenant(
            Nome: nome!,
            OwnerNome: ownerNome!,
            OwnerEmail: ownerEmail!,
            NomeFantasia: req.NomeFantasia,
            Cnpj: req.Cnpj,
            Telefone: req.Telefone,
            Timezone: req.Timezone,
            OwnerTelefone: req.Owner!.Telefone), ct);

        var conviteUrl = $"{AuthEndpoints.BaseDoApp(cfg)}/convite/{r.ConviteToken}";
        var expira = r.ConviteExpiraEm!.Value;

        db.AddEvent(new TeamInvitedEvent(r.Tenant.Id, r.Owner.Id, r.Owner.Name, r.Owner.Email, r.Owner.Role.ToString(),
            conviteUrl, expira, r.Tenant.NomeExibicao, actorId: null));
        log.Log(r.Tenant.Id, null, ActivityLogger.AtorSistema, "Tenant", r.Tenant.Id, "tenant.provisionado",
            new { nome = r.Tenant.Name, slug = r.Tenant.Slug, ownerEmail = r.Owner.Email, ip = Usuario.Ip(ctx) }, highlight: true);
        await uow.CommitAsync(ct);

        // Depois do commit: o convite do dono vale só com o hash gravado. A resposta continua
        // trazendo o link porque quem provisiona precisa dele quando o e-mail não sai — e, sem SES,
        // é o log que guarda o motivo.
        await entrega.ConviteDeEquipeAsync(r.Owner.Email, r.Owner.Name, r.Tenant.NomeExibicao,
            Rotulos.Papel(r.Owner.Role), conviteUrl, expira, ct);

        return Results.Created($"/api/admin/tenants/{r.Tenant.Id}",
            new NovoTenantResponse(r.Tenant.Id, r.Tenant.Slug, conviteUrl, expira));
    }

    /// <summary>Comparação em tempo constante; sem <c>Admin:Key</c> configurada a rota fica fechada.</summary>
    private static bool ChaveValida(HttpContext ctx, IConfiguration cfg)
    {
        var esperada = cfg["Admin:Key"];
        var recebida = ctx.Request.Headers[HeaderChave].FirstOrDefault();
        if (string.IsNullOrWhiteSpace(esperada) || esperada.Length < 16 || string.IsNullOrWhiteSpace(recebida)) return false;
        var a = Encoding.UTF8.GetBytes(esperada);
        var b = Encoding.UTF8.GetBytes(recebida.Trim());
        return a.Length == b.Length && CryptographicOperations.FixedTimeEquals(a, b);
    }
}
