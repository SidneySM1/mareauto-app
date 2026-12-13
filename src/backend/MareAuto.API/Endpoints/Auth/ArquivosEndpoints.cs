using MareAuto.API.Common;
using MareAuto.API.Hospedagem;
using MareAuto.Domain.Abstractions;
using MareAuto.Infrastructure.Data;
using MareAuto.Infrastructure.Services.Storage;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Net.Http.Headers;

namespace MareAuto.API.Endpoints.Auth;

/// <summary>
/// <c>/api/arquivos</c> (API §23). Upload multipart genérico (logo, avatar, importação, fotos do wizard
/// antes de a OS existir) limitado a <c>Storage:MaxUploadMb</c>; tipos: imagem, pdf, csv, xlsx, mp4.
/// <c>GET /api/arquivos/{key}</c> serve o arquivo: com <c>?t=</c> assinado (1 h — é a credencial da URL
/// que vai para a uazapi e para <c>&lt;img src&gt;</c>, por isso a rota é anônima, no espírito de
/// <c>/api/public</c>), ou para usuário autenticado do mesmo tenant da chave; caches globais
/// (<c>vehicle-images/</c>, <c>brand-logos/</c>) são públicos e sem dado de cliente. Fora disso: 404, nunca 403.
/// </summary>
public sealed class ArquivosEndpoints : IEndpointModule
{
    private static readonly HashSet<string> TiposPermitidos = new(StringComparer.OrdinalIgnoreCase)
    {
        "image/jpeg", "image/png", "image/webp", "image/gif", "image/svg+xml", "image/heic",
        "application/pdf", "text/csv", "application/vnd.ms-excel",
        "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", "video/mp4",
    };

    private static readonly HashSet<string> ExtensoesPermitidas = new(StringComparer.OrdinalIgnoreCase)
    {
        ".jpg", ".jpeg", ".png", ".webp", ".gif", ".svg", ".heic", ".pdf", ".csv", ".xlsx", ".mp4",
    };

    public void MapEndpoints(IEndpointRouteBuilder app)
    {
        var cfg = app.ServiceProvider.GetRequiredService<IConfiguration>();
        var maxMb = cfg.GetValue("Storage:MaxUploadMb", 10);

        var g = app.MapGroup("/api/arquivos").WithTags("Arquivos");

        g.MapPost("/", Upload)
            .RequireAuthorization()
            .RequireRateLimiting(LimiteDeRequisicoes.Upload)
            .WithMetadata(new RequestSizeLimitAttribute((maxMb + 2) * 1024L * 1024L))
            .DisableAntiforgery();

        g.MapGet("/{**key}", Baixar)
            .AllowAnonymous()
            .RequireRateLimiting(LimiteDeRequisicoes.Public);
    }

    private static async Task<IResult> Upload(HttpContext ctx, IFileStorage storage, IActivityLogger log, AppDbContext db, IConfiguration cfg, CancellationToken ct)
    {
        if (!Usuario.TryTenant(ctx, out var tenantId)) return Erros.Unauthorized();
        if (!ctx.Request.HasFormContentType) return Erros.BadRequest("Envie o arquivo como multipart/form-data no campo 'file'.");

        var maxMb = cfg.GetValue("Storage:MaxUploadMb", 10);
        var form = await ctx.Request.ReadFormAsync(ct);
        var arquivo = form.Files.GetFile("file") ?? form.Files.FirstOrDefault();
        if (arquivo is null || arquivo.Length == 0) return Erros.BadRequest("Nenhum arquivo enviado. Use o campo 'file'.");
        if (arquivo.Length > maxMb * 1024L * 1024L) return Erros.ArquivoGrande(maxMb);

        var ext = Path.GetExtension(arquivo.FileName);
        var tipo = string.IsNullOrWhiteSpace(arquivo.ContentType) ? LocalFileStorage.TipoPelaExtensao(arquivo.FileName) : arquivo.ContentType;
        if (!TiposPermitidos.Contains(tipo) && !ExtensoesPermitidas.Contains(ext))
            return Erros.BadRequest("Tipo de arquivo não aceito. Envie imagem, PDF, CSV, XLSX ou MP4.", Erros.Codigos.Validacao,
                new Dictionary<string, string> { ["file"] = $"Tipo {tipo} não aceito." });
        if (tipo is "application/vnd.ms-excel" && ext.Equals(".csv", StringComparison.OrdinalIgnoreCase)) tipo = "text/csv";

        // O escopo decide a PASTA no bucket, e o bucket é um só para toda a plataforma. Enquanto ele
        // era texto livre, qualquer pessoa autenticada criava pasta nova e nada quebrava — então
        // ninguém descobria, e depois não havia como saber de onde veio nem se podia apagar. Agora é
        // o catálogo fechado quem diz o que existe.
        var escopo = form["escopo"].FirstOrDefault();
        if (string.IsNullOrWhiteSpace(escopo)) escopo = EscoposDeArquivo.Padrao.Nome;
        if (!EscoposDeArquivo.Existe(escopo))
            return Erros.BadRequest($"Escopo de arquivo inválido. Use um de: {EscoposDeArquivo.NomesAceitos}.",
                Erros.Codigos.Validacao,
                new Dictionary<string, string> { ["escopo"] = $"'{escopo}' não existe." });

        var id = Guid.CreateVersion7();
        var key = IFileStorage.NovaChave(tenantId, escopo, arquivo.FileName, id);

        await using var stream = arquivo.OpenReadStream();
        var salvo = await storage.SaveAsync(key, tipo, stream, ct);

        log.Log("Arquivo", id, "arquivo.enviado", new { key, contentType = tipo, sizeBytes = salvo.SizeBytes, escopo, nomeOriginal = arquivo.FileName });
        // O upload não participa de transação de negócio: grava o ActivityLog direto.
        await db.SaveChangesAsync(ct);

        return Results.Created(salvo.Url, new ArquivoResponse(salvo.Key, salvo.Url, salvo.ContentType, salvo.SizeBytes));
    }

    private static async Task<IResult> Baixar(string key, HttpContext ctx, IFileStorage storage, CancellationToken ct)
    {
        if (!LocalFileStorage.ChaveValida(key)) return Erros.NotFound("Arquivo não encontrado.");

        var publico = IFileStorage.EhChavePublica(key);
        var token = ctx.Request.Query["t"].FirstOrDefault();
        var autorizado = publico
            || storage.ValidateAccessToken(key, token)
            || (Usuario.TryTenant(ctx, out var tenantAtual) && IFileStorage.TenantDaChave(key) == tenantAtual);
        if (!autorizado) return Erros.NotFound("Arquivo não encontrado.");

        var conteudo = await storage.OpenAsync(key, ct);
        if (conteudo is null) return Erros.NotFound("Arquivo não encontrado.");

        var headers = ctx.Response.Headers;
        headers[HeaderNames.CacheControl] = publico ? "public, max-age=2592000, immutable" : "private, max-age=3600";
        headers[HeaderNames.XContentTypeOptions] = "nosniff";

        var inline = conteudo.ContentType.StartsWith("image/", StringComparison.OrdinalIgnoreCase)
                     || conteudo.ContentType is "application/pdf" or "video/mp4";
        return Results.Stream(conteudo.Content, conteudo.ContentType,
            fileDownloadName: inline ? null : conteudo.FileName,
            enableRangeProcessing: true);
    }
}
