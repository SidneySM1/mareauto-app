using MareAuto.API.Endpoints.Portfolio;
using MareAuto.Infrastructure.Services.Portfolio;
using Microsoft.EntityFrameworkCore;

namespace MareAuto.Tests.Portfolio;

/// <summary>
/// <c>GET /api/public/portfolio/{idOuSlug}</c> — a única resposta do sistema que qualquer pessoa na
/// internet pode pedir sem link assinado.
///
/// Os testes aqui cobrem duas classes de erro bem diferentes:
/// <list type="bullet">
///   <item><b>vazamento entre oficinas</b>. A rota é anônima, o filtro global de tenant está
///   desligado, e o recorte é escrito à mão. Errar isso não dá exceção nenhuma: a página sobe
///   mostrando o catálogo da oficina vizinha. É o que
///   <see cref="A_vitrine_de_uma_oficina_nao_mostra_servico_de_outra"/> existe para impedir;</item>
///   <item><b>mostrar o que a oficina pediu para esconder</b> — serviço inativo, serviço oculto,
///   categoria oculta e, acima de tudo, PREÇO. O preço não vem do backend quando
///   <c>ShowPrices</c> está desligado; "o front esconde" é o desenho que publica a tabela de preços
///   no primeiro DevTools aberto.</item>
/// </list>
/// </summary>
public class PortfolioPublicoTests
{
    private static IReadOnlyList<ServicoDoPortfolio> Servicos(PortfolioPublico p) =>
        p.Categorias.SelectMany(c => c.Servicos).ToList();

    // ═════════════════════════════ fora do ar ═════════════════════════════

    [Fact]
    public async Task Vitrine_nao_publicada_nao_abre()
    {
        using var banco = new PortfolioBanco();
        banco.SemearVitrine(banco.TenantId, "mare-auto", publicada: false);

        using var db = banco.NovoSemTenant();
        Assert.Null(await banco.Servico(db).PublicaAsync("mare-auto", default));
    }

    [Fact]
    public async Task Vitrine_inexistente_e_vitrine_fora_do_ar_dao_a_mesma_resposta()
    {
        // As duas devolvem `null` e o endpoint responde o MESMO 404. Diferenciar transformaria a
        // rota em sonda: quem varresse slugs saberia quais oficinas usam o sistema.
        using var banco = new PortfolioBanco();
        banco.SemearVitrine(banco.TenantId, "mare-auto", publicada: false);

        using var db = banco.NovoSemTenant();
        var servico = banco.Servico(db);

        Assert.Null(await servico.PublicaAsync("mare-auto", default));
        Assert.Null(await servico.PublicaAsync("oficina-que-nunca-existiu", default));
        Assert.Null(await servico.PublicaAsync(Guid.CreateVersion7().ToString(), default));
        Assert.Null(await servico.PublicaAsync("", default));
    }

    [Fact]
    public async Task Oficina_inativa_nao_abre_a_vitrine()
    {
        using var banco = new PortfolioBanco();
        banco.SemearVitrine(banco.TenantId, "mare-auto");

        using (var db = banco.NovoSemTenant())
        {
            var tenant = await db.Tenants.FirstAsync(t => t.Id == banco.TenantId);
            tenant.IsActive = false;
            await db.SaveChangesAsync();
        }

        using var leitura = banco.NovoSemTenant();
        Assert.Null(await banco.Servico(leitura).PublicaAsync("mare-auto", default));
    }

    // ═════════════════════════════ resolução ═════════════════════════════

    [Fact]
    public async Task Resolve_pelo_slug_da_vitrine()
    {
        using var banco = new PortfolioBanco();
        banco.SemearVitrine(banco.TenantId, "mare-auto");

        using var db = banco.NovoSemTenant();
        var v = await banco.Servico(db).PublicaAsync("mare-auto", default);

        Assert.NotNull(v);
        Assert.Equal(banco.TenantId, v.Vitrine.TenantId);
        Assert.Equal("Maré Auto", PortfolioMapas.Publico(v, banco.Storage).Oficina);
    }

    [Fact]
    public async Task Resolve_pelo_slug_e_pelo_id_da_oficina()
    {
        // Os ids existem para um slug trocado não deixar na mão quem já recebeu o link.
        using var banco = new PortfolioBanco();
        banco.SemearVitrine(banco.TenantId, "endereco-novo");

        using var db = banco.NovoSemTenant();
        var servico = banco.Servico(db);

        Assert.NotNull(await servico.PublicaAsync("mare", default));
        Assert.NotNull(await servico.PublicaAsync(banco.TenantId.ToString(), default));
    }

    [Fact]
    public async Task Resolve_pelo_id_da_filial_e_mostra_o_nome_dela()
    {
        using var banco = new PortfolioBanco(multifilial: true);
        banco.SemearVitrine(banco.TenantId, "mare-mucuripe", filialId: banco.FilialMucuripeId);

        using var db = banco.NovoSemTenant();
        var v = await banco.Servico(db).PublicaAsync(banco.FilialMucuripeId.ToString(), default);

        Assert.NotNull(v);
        Assert.Equal("Mucuripe", PortfolioMapas.Publico(v, banco.Storage).Filial);
    }

    [Fact]
    public async Task Oficina_de_endereco_unico_nao_mostra_nome_de_filial()
    {
        using var banco = new PortfolioBanco();
        banco.SemearVitrine(banco.TenantId, "mare-auto");

        using var db = banco.NovoSemTenant();
        var v = await banco.Servico(db).PublicaAsync("mare-auto", default);

        Assert.Null(PortfolioMapas.Publico(v!, banco.Storage).Filial);
    }

    // ═════════════════════════════ o teste que mais importa ═════════════════════════════

    [Fact]
    public async Task A_vitrine_de_uma_oficina_nao_mostra_servico_de_outra()
    {
        using var banco = new PortfolioBanco();
        banco.SemearVitrine(banco.TenantId, "mare-auto", mostraPrecos: true);
        banco.SemearVitrine(banco.OutroTenantId, "vizinho-auto", mostraPrecos: true);

        using var db = banco.NovoSemTenant();
        var servico = banco.Servico(db);

        var minha = PortfolioMapas.Publico((await servico.PublicaAsync("mare-auto", default))!, banco.Storage);
        var doVizinho = PortfolioMapas.Publico((await servico.PublicaAsync("vizinho-auto", default))!, banco.Storage);

        var meus = Servicos(minha);
        Assert.DoesNotContain(banco.ServicoDoVizinhoId, meus.Select(s => s.Id));
        Assert.DoesNotContain("Alinhamento do vizinho", meus.Select(s => s.Nome));
        // Pastilhas, disco, óleo e diagnóstico: o catálogo ATIVO desta oficina, inteiro e só ele.
        Assert.Equal(4, meus.Count);
        Assert.Equal(4, minha.TotalDeServicos);

        // E o contrário também: a vitrine do vizinho mostra o catálogo DELE, não o nosso.
        var dele = Servicos(doVizinho);
        Assert.Single(dele);
        Assert.Equal(banco.ServicoDoVizinhoId, dele[0].Id);
    }

    [Fact]
    public async Task A_vitrine_de_uma_filial_nao_herda_a_filial_de_outra_oficina()
    {
        // Mesmo id de filial não existe, mas um `Where(b => b.Id == id)` sem o tenant devolveria a
        // filial de QUALQUER oficina. A guarda é o `TenantId` no mesmo Where.
        using var banco = new PortfolioBanco();
        banco.SemearVitrine(banco.TenantId, "mare-auto", filialId: banco.FilialMucuripeId);

        using var db = banco.NovoSemTenant();
        var v = await banco.Servico(db).PublicaAsync("mare-auto", default);

        Assert.NotNull(v);
        Assert.NotNull(v.Filial);
        Assert.Equal(banco.TenantId, v.Filial.TenantId);
    }

    // ═════════════════════════════ o que não aparece ═════════════════════════════

    [Fact]
    public async Task Servico_inativo_nao_aparece()
    {
        using var banco = new PortfolioBanco();
        banco.SemearVitrine(banco.TenantId, "mare-auto");

        using var db = banco.NovoSemTenant();
        var v = await banco.Servico(db).PublicaAsync("mare-auto", default);
        var publico = PortfolioMapas.Publico(v!, banco.Storage);

        Assert.DoesNotContain(banco.RetificaInativaId, Servicos(publico).Select(s => s.Id));
        Assert.DoesNotContain("Retífica de motor", Servicos(publico).Select(s => s.Nome));
    }

    [Fact]
    public async Task Servico_oculto_nao_aparece_mesmo_com_a_categoria_visivel()
    {
        using var banco = new PortfolioBanco();
        banco.SemearVitrine(banco.TenantId, "mare-auto", servicosOcultos: [banco.PastilhasId]);

        using var db = banco.NovoSemTenant();
        var publico = PortfolioMapas.Publico((await banco.Servico(db).PublicaAsync("mare-auto", default))!,
            banco.Storage);

        Assert.DoesNotContain(banco.PastilhasId, Servicos(publico).Select(s => s.Id));
        // A categoria continua, porque o disco de freio segue visível.
        var freios = publico.Categorias.Single(c => c.Nome == "Freios");
        Assert.Equal(banco.DiscoId, Assert.Single(freios.Servicos).Id);
    }

    [Fact]
    public async Task Categoria_oculta_nao_aparece()
    {
        using var banco = new PortfolioBanco();
        banco.SemearVitrine(banco.TenantId, "mare-auto", categoriasOcultas: ["Freios"]);

        using var db = banco.NovoSemTenant();
        var publico = PortfolioMapas.Publico((await banco.Servico(db).PublicaAsync("mare-auto", default))!,
            banco.Storage);

        Assert.DoesNotContain("Freios", publico.Categorias.Select(c => c.Nome));
        Assert.DoesNotContain(banco.PastilhasId, Servicos(publico).Select(s => s.Id));
        Assert.DoesNotContain(banco.DiscoId, Servicos(publico).Select(s => s.Id));
        Assert.Equal(2, publico.TotalDeServicos);
    }

    [Fact]
    public async Task Categoria_sem_servico_visivel_nao_aparece()
    {
        // Esconder um a um todos os serviços de "Freios" tem de sumir com o TÍTULO também: seção
        // vazia faz a oficina parecer vazia justamente onde ela quis esconder algo.
        using var banco = new PortfolioBanco();
        banco.SemearVitrine(banco.TenantId, "mare-auto", servicosOcultos: [banco.PastilhasId, banco.DiscoId]);

        using var db = banco.NovoSemTenant();
        var publico = PortfolioMapas.Publico((await banco.Servico(db).PublicaAsync("mare-auto", default))!,
            banco.Storage);

        Assert.DoesNotContain("Freios", publico.Categorias.Select(c => c.Nome));
        Assert.All(publico.Categorias, c => Assert.NotEmpty(c.Servicos));
    }

    [Fact]
    public async Task A_ordem_e_a_do_catalogo()
    {
        using var banco = new PortfolioBanco();
        banco.SemearVitrine(banco.TenantId, "mare-auto");

        using var db = banco.NovoSemTenant();
        var publico = PortfolioMapas.Publico((await banco.Servico(db).PublicaAsync("mare-auto", default))!,
            banco.Storage);

        Assert.Equal(new[] { "Freios", "Motor", "Elétrica" }, publico.Categorias.Select(c => c.Nome));
        Assert.Equal(new[] { banco.PastilhasId, banco.DiscoId },
            publico.Categorias.First().Servicos.Select(s => s.Id));
    }

    // ═════════════════════════════ preço ═════════════════════════════

    [Fact]
    public async Task Preco_nao_vem_quando_a_oficina_nao_mostra_precos()
    {
        using var banco = new PortfolioBanco();
        banco.SemearVitrine(banco.TenantId, "mare-auto", mostraPrecos: false);

        using var db = banco.NovoSemTenant();
        var publico = PortfolioMapas.Publico((await banco.Servico(db).PublicaAsync("mare-auto", default))!,
            banco.Storage);

        Assert.False(publico.MostraPrecos);
        Assert.All(Servicos(publico), s => Assert.Null(s.Preco));
    }

    [Fact]
    public async Task Preco_vem_quando_a_oficina_mostra_precos()
    {
        using var banco = new PortfolioBanco();
        banco.SemearVitrine(banco.TenantId, "mare-auto", mostraPrecos: true);

        using var db = banco.NovoSemTenant();
        var publico = PortfolioMapas.Publico((await banco.Servico(db).PublicaAsync("mare-auto", default))!,
            banco.Storage);

        Assert.True(publico.MostraPrecos);
        Assert.All(Servicos(publico), s => Assert.NotNull(s.Preco));

        var pastilhas = Servicos(publico).Single(s => s.Id == banco.PastilhasId);
        Assert.Equal(189.90m, pastilhas.Preco);
        Assert.Equal(60, pastilhas.TempoMinutos);
        Assert.Equal(90, pastilhas.GarantiaDias);
        Assert.Equal(5000, pastilhas.GarantiaKm);

        // Serviço por hora fecha pelo valor-hora da oficina (120/h × 90 min), e não pelo campo cru.
        Assert.Equal(180.00m, Servicos(publico).Single(s => s.Id == banco.DiagnosticoPorHoraId).Preco);
    }

    // ═════════════════════════════ contato, capa e endereço ═════════════════════════════

    [Fact]
    public async Task Whatsapp_desce_da_vitrine_para_a_filial_e_para_a_oficina()
    {
        using var banco = new PortfolioBanco(multifilial: true);
        // Mucuripe tem telefone próprio; Messejana não tem nenhum.
        banco.SemearVitrine(banco.TenantId, "mare-mucuripe", filialId: banco.FilialMucuripeId);
        banco.SemearVitrine(banco.TenantId, "mare-messejana", filialId: banco.FilialMessejanaId);

        using var db = banco.NovoSemTenant();
        var servico = banco.Servico(db);

        // Sem número na vitrine, o telefone da FILIAL.
        Assert.Equal(PortfolioBanco.TelefoneDaFilial,
            PortfolioMapas.Whatsapp((await servico.PublicaAsync("mare-mucuripe", default))!));

        // Sem filial com telefone, o da OFICINA: vitrine sem caminho de volta não serve para nada.
        Assert.Equal(PortfolioBanco.TelefoneDaOficina,
            PortfolioMapas.Whatsapp((await servico.PublicaAsync("mare-messejana", default))!));
    }

    [Fact]
    public async Task O_numero_da_vitrine_vence_o_da_filial_e_sai_em_E164()
    {
        // Guardado como a pessoa digitou ou já normalizado, o que vai para o `wa.me` passa pelo
        // mesmo `Telefone.Normalizar` do resto do sistema — montar a URL com um replace de dígitos
        // erra todo número sem o país.
        using var banco = new PortfolioBanco(multifilial: true);
        banco.SemearVitrine(banco.TenantId, "mare-mucuripe", filialId: banco.FilialMucuripeId,
            whatsapp: "(85) 91111-2222");

        using var db = banco.NovoSemTenant();
        Assert.Equal("5585911112222",
            PortfolioMapas.Whatsapp((await banco.Servico(db).PublicaAsync("mare-mucuripe", default))!));
    }

    [Fact]
    public async Task Vitrine_sem_whatsapp_cai_no_telefone_da_oficina()
    {
        using var banco = new PortfolioBanco();
        banco.SemearVitrine(banco.TenantId, "mare-auto");

        using var db = banco.NovoSemTenant();
        var v = (await banco.Servico(db).PublicaAsync("mare-auto", default))!;

        Assert.Equal(PortfolioBanco.TelefoneDaOficina, PortfolioMapas.Whatsapp(v));
        // E o telefone de exibição sai formatado para gente ler.
        Assert.Equal("(85) 99999-0000", PortfolioMapas.Publico(v, banco.Storage).Telefone);
    }

    [Fact]
    public async Task A_capa_sai_como_url_assinada_e_nao_como_chave_de_storage()
    {
        // `<img src>` não manda Authorization: chave crua volta 404 e a página mostra a silhueta do
        // fallback como se não houvesse foto. Já aconteceu neste projeto.
        const string chave = "tenants/abc/portfolio/capa.jpg";
        using var banco = new PortfolioBanco();
        banco.SemearVitrine(banco.TenantId, "mare-auto", capa: chave);

        using var db = banco.NovoSemTenant();
        var publico = PortfolioMapas.Publico((await banco.Servico(db).PublicaAsync("mare-auto", default))!,
            banco.Storage);

        Assert.NotNull(publico.CapaUrl);
        Assert.Contains("t=assinado", publico.CapaUrl);

        var pedido = Assert.Single(banco.Storage.UrlsPedidas);
        Assert.Equal(chave, pedido.Chave);
        // Validade longa: a página fica aberta em aba por horas e é compartilhada em WhatsApp.
        Assert.Equal(PortfolioMapas.ValidadeDaCapa, pedido.Validade);
    }

    [Fact]
    public async Task Vitrine_sem_capa_nao_inventa_url()
    {
        using var banco = new PortfolioBanco();
        banco.SemearVitrine(banco.TenantId, "mare-auto");

        using var db = banco.NovoSemTenant();
        var publico = PortfolioMapas.Publico((await banco.Servico(db).PublicaAsync("mare-auto", default))!,
            banco.Storage);

        Assert.Null(publico.CapaUrl);
        Assert.Empty(banco.Storage.UrlsPedidas);
    }

    [Fact]
    public async Task Endereco_vem_da_filial_quando_a_vitrine_e_de_uma_filial()
    {
        using var banco = new PortfolioBanco(multifilial: true);
        banco.SemearVitrine(banco.TenantId, "mare-mucuripe", filialId: banco.FilialMucuripeId);

        using var db = banco.NovoSemTenant();
        var publico = PortfolioMapas.Publico((await banco.Servico(db).PublicaAsync("mare-mucuripe", default))!,
            banco.Storage);

        Assert.NotNull(publico.Endereco);
        Assert.Equal("Rua do Mucuripe, 500 — Mucuripe", publico.Endereco.Linha);
        Assert.Equal("Fortaleza", publico.Endereco.Cidade);
        Assert.Equal("CE", publico.Endereco.Estado);
    }

    // ═════════════════════════════ contador de visitas ═════════════════════════════

    [Fact]
    public async Task A_visita_soma_no_contador_sem_mexer_no_resto_da_vitrine()
    {
        using var banco = new PortfolioBanco();
        var vitrine = banco.SemearVitrine(banco.TenantId, "mare-auto");

        using var db = banco.NovoSemTenant();
        await ContadorDeVisitasDoPortfolio.IncrementarAsync(db, vitrine.Id, default);
        await ContadorDeVisitasDoPortfolio.IncrementarAsync(db, vitrine.Id, default);

        var lida = await db.PortfolioSettings.IgnoreQueryFilters().AsNoTracking()
            .FirstAsync(p => p.Id == vitrine.Id);

        Assert.Equal(2, lida.ViewCount);
        Assert.NotNull(lida.LastViewedAt);
        // O UPDATE do contador não é edição da vitrine: `UpdatedAt` segue intocado, senão a
        // auditoria diria "a oficina mexeu na vitrine" a cada abertura da página.
        Assert.Null(lida.UpdatedAt);
    }

    [Fact]
    public async Task O_contador_soma_so_na_vitrine_visitada()
    {
        using var banco = new PortfolioBanco();
        var minha = banco.SemearVitrine(banco.TenantId, "mare-auto");
        var doVizinho = banco.SemearVitrine(banco.OutroTenantId, "vizinho-auto");

        using var db = banco.NovoSemTenant();
        await ContadorDeVisitasDoPortfolio.IncrementarAsync(db, minha.Id, default);

        Assert.Equal(0, (await db.PortfolioSettings.IgnoreQueryFilters().AsNoTracking()
            .FirstAsync(p => p.Id == doVizinho.Id)).ViewCount);
    }
}
