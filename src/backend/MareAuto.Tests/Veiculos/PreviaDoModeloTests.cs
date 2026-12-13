using System.Net;
using MareAuto.API.Endpoints.Vehicles;
using MareAuto.Domain.Abstractions;
using MareAuto.Infrastructure.Data;
using MareAuto.Infrastructure.Services.Vehicles.Images;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace MareAuto.Tests.Veiculos;

/// <summary>
/// Prévia do modelo pela Wikipedia (INTEGRACOES §5) — a feature de mostrar a FOTO do carro.
/// O que precisa estar garantido: a imagem é BAIXADA para o disco (nunca hotlink de CDN, CONTEXTO §4.6),
/// o cache de 30 dias evita a segunda ida à rede, o cache negativo de 7 dias evita martelar a Wikimedia
/// por um modelo sem página, e o endpoint responde 204 + <c>Cache-Control: public</c> nesse caso.
/// </summary>
public sealed class PreviaDoModeloTests : IDisposable
{

    /// <summary>
    /// O endpoint da imagem passou a receber uma fábrica de log (13/12/2026): ele agora ENGOLE a
    /// falha do armazenamento e registra, em vez de deixar virar 500 numa rota que serve foto.
    /// `NullLoggerFactory` porque o que importa no teste é o resultado HTTP, não o texto do log.
    /// </summary>
    private static readonly ILoggerFactory LogsDeTeste = NullLoggerFactory.Instance;
    private const string RespostaPt = """
        {"batchcomplete":"","query":{"pages":{"483687":{"pageid":483687,"ns":0,"title":"Honda Civic",
        "thumbnail":{"source":"https://thumb.wikimedia.org/foto-civic.jpg","width":800,"height":462},
        "original":{"source":"https://upload.wikimedia.org/foto-civic-grande.jpg"}}}}}
        """;

    private static readonly byte[] BytesDaFoto = [0xFF, 0xD8, 0xFF, 0xE0, 1, 2, 3, 4];

    private readonly SqliteConnection _conn;

    public PreviaDoModeloTests()
    {
        _conn = new SqliteConnection("DataSource=:memory:");
        _conn.Open();
        using var db = NovoDb();
        db.Database.EnsureCreated();
    }

    private AppDbContext NovoDb() =>
        new(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_conn).Options);

    private static HandlerFalso HandlerComFoto() => HandlerFalso.Mapa(new()
    {
        ["pt.wikipedia.org"] = (HttpStatusCode.OK, "application/json", HandlerFalso.Texto(RespostaPt)),
        ["foto-civic.jpg"] = (HttpStatusCode.OK, "image/jpeg", BytesDaFoto),
    });

    // `IFileStorage` e não `ArmazenamentoFalso`: desde 13/12/2026 há um duble que RECUSA a leitura
    // (o 403 que o S3 devolve sem `s3:ListBucket`), e ele precisa caber aqui.
    private static WikipediaImageProvider Provedor(AppDbContext db, HandlerFalso handler, IFileStorage disco) =>
        new(db, new FabricaFalsa(handler), disco, NullLogger<WikipediaImageProvider>.Instance);

    [Fact]
    public async Task Imagem_encontrada_e_baixada_para_o_disco_e_cacheada_por_30_dias()
    {
        using var db = NovoDb();
        var disco = new ArmazenamentoFalso();

        var r = await Provedor(db, HandlerComFoto(), disco).GetAsync("Honda", "Civic", 2008, CancellationToken.None);

        Assert.NotNull(r);
        Assert.Equal("wikipedia", r!.Source);
        Assert.Equal("Honda Civic", r.Title);
        Assert.Equal("vehicle-images/honda/civic.jpg", r.StorageKey);
        Assert.Equal(BytesDaFoto, disco.Arquivos[r.StorageKey].Bytes);

        var linha = await db.VehicleModelImages.SingleAsync();
        Assert.Equal("Honda", linha.Brand);
        Assert.Equal("Civic", linha.ModelFamily);
        // A URL da Wikimedia fica guardada só para auditoria; o front nunca a recebe.
        Assert.Contains("thumb.wikimedia.org", linha.SourceUrl!);
        Assert.InRange(linha.ExpiresAt, DateTime.UtcNow.AddDays(29), DateTime.UtcNow.AddDays(31));
    }

    [Fact]
    public async Task Segunda_consulta_sai_do_cache_sem_tocar_a_rede()
    {
        using var db = NovoDb();
        var handler = HandlerComFoto();
        var provedor = Provedor(db, handler, new ArmazenamentoFalso());

        await provedor.GetAsync("Honda", "Civic", 2008, CancellationToken.None);
        var chamadas = handler.Chamadas.Count;
        var segunda = await provedor.GetAsync("Honda", "Civic", 2008, CancellationToken.None);

        Assert.NotNull(segunda);
        Assert.Equal(chamadas, handler.Chamadas.Count);
        Assert.Equal(1, await db.VehicleModelImages.CountAsync());
    }

    [Fact]
    public async Task Modelo_sem_pagina_grava_cache_negativo_de_7_dias()
    {
        using var db = NovoDb();

        var r = await Provedor(db, HandlerFalso.Mapa(new()), new ArmazenamentoFalso())
            .GetAsync("Marca Nova", "Modelo Inexistente", 2024, CancellationToken.None);

        Assert.Null(r);
        var linha = await db.VehicleModelImages.SingleAsync();
        Assert.Null(linha.StorageKey);
        Assert.InRange(linha.ExpiresAt, DateTime.UtcNow.AddDays(6), DateTime.UtcNow.AddDays(8));
    }

    [Fact]
    public async Task Cache_e_global_sem_tenant()
    {
        using var db = NovoDb();

        await Provedor(db, HandlerComFoto(), new ArmazenamentoFalso()).GetAsync("Honda", "Civic", 2008, CancellationToken.None);

        // VehicleModelImage herda BaseEntity (DOMINIO §1): não existe coluna de tenant para filtrar.
        var linha = await db.VehicleModelImages.SingleAsync();
        Assert.IsAssignableFrom<Domain.Common.BaseEntity>(linha);
        Assert.DoesNotContain("TenantId", linha.GetType().GetProperties().Select(p => p.Name));
    }

    [Fact]
    public async Task Limpar_cache_apaga_linhas_e_arquivos()
    {
        using var db = NovoDb();
        var disco = new ArmazenamentoFalso();
        var provedor = Provedor(db, HandlerComFoto(), disco);
        await provedor.GetAsync("Honda", "Civic", 2008, CancellationToken.None);

        var removidos = await provedor.ClearCacheAsync(CancellationToken.None);

        Assert.Equal(1, removidos);
        Assert.Empty(disco.Arquivos);
        Assert.Equal(0, await db.VehicleModelImages.CountAsync());
    }

    // ───────────────────────── Endpoint ─────────────────────────

    [Fact]
    public async Task Endpoint_da_imagem_responde_com_cache_control_publico_de_30_dias()
    {
        using var db = NovoDb();
        var disco = new ArmazenamentoFalso();
        var provedor = Provedor(db, HandlerComFoto(), disco);
        var ctx = new DefaultHttpContext();

        var resultado = await VehicleImagesEndpoints.Imagem("Honda", "Civic", 2008, ctx, provedor, disco, LogsDeTeste, CancellationToken.None);

        Assert.IsType<FileStreamHttpResult>(resultado);
        Assert.Equal($"public, max-age={VehicleImagesEndpoints.CachePreviaSegundos}", ctx.Response.Headers.CacheControl);
        Assert.Equal("nosniff", ctx.Response.Headers.XContentTypeOptions);
    }

    [Fact]
    public async Task Endpoint_da_imagem_responde_204_quando_nao_ha_foto_e_ainda_assim_cacheia()
    {
        using var db = NovoDb();
        var disco = new ArmazenamentoFalso();
        var provedor = Provedor(db, HandlerFalso.Mapa(new()), disco);
        var ctx = new DefaultHttpContext();

        var resultado = await VehicleImagesEndpoints.Imagem("Marca Nova", "Modelo X", null, ctx, provedor, disco, LogsDeTeste, CancellationToken.None);

        Assert.IsType<NoContent>(resultado);
        // Sem Cache-Control no 204 a lista bateria no backend a cada rolagem.
        Assert.Equal("public, max-age=604800", ctx.Response.Headers.CacheControl);
    }

    [Fact]
    public async Task Endpoint_da_imagem_sem_marca_ou_modelo_responde_204()
    {
        using var db = NovoDb();
        var disco = new ArmazenamentoFalso();
        var provedor = Provedor(db, HandlerComFoto(), disco);

        var resultado = await VehicleImagesEndpoints.Imagem(null, "Civic", null, new DefaultHttpContext(), provedor, disco, LogsDeTeste, CancellationToken.None);

        Assert.IsType<NoContent>(resultado);
    }

    // ───────── as duas travas do incidente de 13/12/2026 (S3 ligado, fotos sumiram) ─────────

    [Fact]
    public async Task Armazenamento_que_recusa_a_leitura_nao_derruba_a_rota_da_foto()
    {
        using var db = NovoDb();
        var recusa = new ArmazenamentoQueRecusaLeitura();
        var provedor = Provedor(db, HandlerComFoto(), recusa);
        var ctx = new DefaultHttpContext();

        // Antes do conserto isto PROPAGAVA a exceção — e virava 500 numa rota que serve foto, com a
        // tela de veículos inteira sem imagem. Uma foto que não carrega é uma silhueta; uma rota que
        // estoura é uma tela quebrada.
        var resultado = await VehicleImagesEndpoints.Imagem(
            "Honda", "Civic", 2008, ctx, provedor, recusa, LogsDeTeste, CancellationToken.None);

        Assert.IsType<NoContent>(resultado);

        // E o 204 de FALHA não pode ser cacheado como o de "não tem foto": com 7 dias, o conserto
        // demoraria uma semana para aparecer no navegador de quem já abriu a tela.
        Assert.Equal("public, max-age=30", ctx.Response.Headers.CacheControl);
    }

    [Fact]
    public async Task Chave_em_cache_sem_arquivo_e_esquecida_e_a_foto_volta()
    {
        using var db = NovoDb();
        var disco = new ArmazenamentoFalso();
        var provedor = Provedor(db, HandlerComFoto(), disco);

        // Primeira chamada: baixa e grava.
        await VehicleImagesEndpoints.Imagem(
            "Honda", "Civic", 2008, new DefaultHttpContext(), provedor, disco, LogsDeTeste, CancellationToken.None);
        var chave = Assert.Single(disco.Arquivos).Key;
        Assert.Single(db.VehicleModelImages);

        // O ARQUIVO some sem a linha saber — exatamente o que a troca de disco para S3 fez com
        // TODO carro que já tinha foto.
        disco.Arquivos.Clear();

        var ctx = new DefaultHttpContext();
        var resultado = await VehicleImagesEndpoints.Imagem(
            "Honda", "Civic", 2008, ctx, provedor, disco, LogsDeTeste, CancellationToken.None);

        // Sem a cura, isto era 204 para sempre: a linha continuava apontando para o arquivo que não
        // existe, e só um DELETE na tabela à mão resolvia.
        Assert.IsType<FileStreamHttpResult>(resultado);
        Assert.True(disco.Arquivos.ContainsKey(chave), "o arquivo foi rebuscado e regravado na mesma chave");
    }

    [Fact]
    public async Task Endpoint_do_logo_nunca_404_e_cacheia_7_dias()
    {
        var ctx = new DefaultHttpContext();
        IBrandLogoProvider logos = new Infrastructure.Services.Vehicles.Logos.BrandLogoProvider(
            new FabricaFalsa(HandlerFalso.Mapa(new())), new ArmazenamentoFalso(),
            NullLogger<Infrastructure.Services.Vehicles.Logos.BrandLogoProvider>.Instance);

        var resultado = await VehicleImagesEndpoints.Logo("BYD", ctx, logos, CancellationToken.None);

        Assert.IsType<FileContentHttpResult>(resultado);
        Assert.Equal("public, max-age=604800", ctx.Response.Headers.CacheControl);
    }

    /// <summary>A URL da prévia que vai para o front é sempre rota do próprio backend.</summary>
    [Fact]
    public void Url_da_previa_aponta_para_o_backend_e_nunca_para_cdn()
    {
        var url = Rotas.Previa("Honda", "Civic", 2008);

        Assert.StartsWith("/api/vehicles/preview/imagem?", url);
        Assert.Contains("brand=Honda", url);
        Assert.Contains("model=Civic", url);
        Assert.Contains("year=2008", url);
        Assert.DoesNotContain("wikimedia", url);
    }

    [Fact]
    public void Url_da_previa_e_nula_sem_marca_ou_familia()
    {
        Assert.Null(Rotas.Previa(null, "Civic", 2008));
        Assert.Null(Rotas.Previa("Honda", "  ", 2008));
    }

    public void Dispose() => _conn.Dispose();
}
