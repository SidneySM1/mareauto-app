using MareAuto.Domain.Entities;
using MareAuto.Infrastructure.Services.Portfolio;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;

namespace MareAuto.Tests.Portfolio;

/// <summary>
/// <c>/api/portfolio</c> — o criador da vitrine, com login.
///
/// O que estes testes protegem, em ordem de dano: o SLUG (trocar ou duplicar quebra links já
/// enviados, e quem enviou não fica sabendo), o "campo ausente não mexe" (um salvamento parcial que
/// apaga conteúdo é perda de trabalho silenciosa) e o pega-ou-cria (uma oficina com duas vitrines
/// de endereço único deixaria a rota pública escolhendo "a primeira que o banco devolver").
/// </summary>
public class PortfolioCriadorTests
{
    private static async Task<PortfolioSettings> UnicaAsync(PortfolioBanco banco, PortfolioService servico)
    {
        var vitrines = await servico.ListarAsync(banco.TenantId, default);
        return Assert.Single(vitrines);
    }

    // ═════════════════════════════ pega ou cria ═════════════════════════════

    [Fact]
    public async Task A_oficina_de_endereco_unico_ganha_uma_vitrine_fora_do_ar()
    {
        using var banco = new PortfolioBanco();
        using var db = banco.Novo();

        var vitrine = await UnicaAsync(banco, banco.Servico(db));

        Assert.Null(vitrine.BranchId);
        // O slug começa igual ao da oficina: é o endereço que o dono já conhece.
        Assert.Equal("mare", vitrine.Slug);
        // Nasce FORA DO AR e sem preço: publicar é decisão, não consequência de existir.
        Assert.False(vitrine.IsPublished);
        Assert.False(vitrine.ShowPrices);
    }

    [Fact]
    public async Task Abrir_a_tela_duas_vezes_nao_cria_duas_vitrines()
    {
        using var banco = new PortfolioBanco();
        using var db = banco.Novo();
        var servico = banco.Servico(db);

        await servico.ListarAsync(banco.TenantId, default);
        var segunda = await servico.ListarAsync(banco.TenantId, default);

        Assert.Single(segunda);
    }

    [Fact]
    public async Task Multifilial_ganha_uma_vitrine_por_filial_ativa()
    {
        using var banco = new PortfolioBanco(multifilial: true);
        using var db = banco.Novo();

        var vitrines = await banco.Servico(db).ListarAsync(banco.TenantId, default);

        Assert.Equal(2, vitrines.Count);
        Assert.All(vitrines, v => Assert.NotNull(v.BranchId));
        Assert.Contains(banco.FilialMucuripeId, vitrines.Select(v => v.BranchId));
        Assert.Contains(banco.FilialMessejanaId, vitrines.Select(v => v.BranchId));
        // Endereço, telefone e horário são da filial, então o slug também: dois links diferentes.
        Assert.Equal(2, vitrines.Select(v => v.Slug).Distinct().Count());
        Assert.Contains("mare-mucuripe", vitrines.Select(v => v.Slug));
    }

    [Fact]
    public async Task Filial_desativada_nao_ganha_vitrine()
    {
        using var banco = new PortfolioBanco(multifilial: true);

        using (var preparo = banco.NovoSemTenant())
        {
            var messejana = await preparo.Branches.IgnoreQueryFilters()
                .FirstAsync(b => b.Id == banco.FilialMessejanaId);
            messejana.IsActive = false;
            await preparo.SaveChangesAsync();
        }

        using var db = banco.Novo();
        var vitrine = await UnicaAsync(banco, banco.Servico(db));

        Assert.Equal(banco.FilialMucuripeId, vitrine.BranchId);
    }

    [Fact]
    public async Task A_url_publica_sai_pronta_para_copiar()
    {
        using var banco = new PortfolioBanco();
        using var db = banco.Novo();

        Assert.Equal($"{PortfolioBanco.BaseDoFront}/port/mare", banco.Servico(db).UrlPublica("mare"));
    }

    // ═════════════════════════════ slug ═════════════════════════════

    [Fact]
    public async Task Slug_duplicado_dentro_do_mesmo_tenant_e_recusado()
    {
        using var banco = new PortfolioBanco(multifilial: true);
        using var db = banco.Novo();
        var servico = banco.Servico(db);

        var vitrines = await servico.ListarAsync(banco.TenantId, default);
        var primeira = vitrines[0];
        var segunda = vitrines[1];

        var r = await servico.SalvarAsync(banco.TenantId, segunda.Id,
            new EdicaoDoPortfolio(Slug: primeira.Slug), default);

        Assert.False(r.Ok);
        Assert.Equal(StatusCodes.Status409Conflict, r.Status);
        Assert.Equal("conflito_unicidade", r.Codigo);
    }

    [Fact]
    public async Task O_mesmo_slug_em_outra_oficina_e_aceito()
    {
        // O índice é `(tenant_id, slug)`: duas oficinas podem escolher "mare-auto" e nenhuma está
        // errada. Recusar aqui seria distribuir endereços por ordem de chegada entre clientes que
        // não têm nada a ver um com o outro.
        using var banco = new PortfolioBanco();
        banco.SemearVitrine(banco.OutroTenantId, "mare-auto");

        using var db = banco.Novo();
        var servico = banco.Servico(db);
        var minha = await UnicaAsync(banco, servico);

        var r = await servico.SalvarAsync(banco.TenantId, minha.Id,
            new EdicaoDoPortfolio(Slug: "mare-auto"), default);
        await db.SaveChangesAsync();

        Assert.True(r.Ok, r.Erro);
        Assert.Equal("mare-auto", r.Vitrine!.Slug);
    }

    [Theory]
    [InlineData("Maré Auto")]     // acento e espaço
    [InlineData("ab")]            // curto demais para dizer de quem é
    [InlineData("mare--auto")]    // hífen duplo
    [InlineData("-mare")]         // hífen na ponta
    [InlineData("mare-")]
    [InlineData("mare_auto")]     // sublinhado não vai na URL deste produto
    [InlineData("mare auto")]
    public async Task Slug_invalido_e_recusado_dizendo_o_que_fazer(string slug)
    {
        using var banco = new PortfolioBanco();
        using var db = banco.Novo();
        var servico = banco.Servico(db);
        var vitrine = await UnicaAsync(banco, servico);

        var r = await servico.SalvarAsync(banco.TenantId, vitrine.Id, new EdicaoDoPortfolio(Slug: slug), default);

        Assert.False(r.Ok);
        Assert.Equal(StatusCodes.Status400BadRequest, r.Status);
        Assert.True(r.Campos.ContainsKey("slug"));
        Assert.Equal("mare", vitrine.Slug);
    }

    [Fact]
    public async Task Slug_digitado_em_maiusculas_e_aceito_e_guardado_minusculo()
    {
        // Ser rígido aqui não protege nada: a URL é minúscula de qualquer jeito, e devolver erro
        // para quem digitou com o Caps Lock ligado é só atrito.
        using var banco = new PortfolioBanco();
        using var db = banco.Novo();
        var servico = banco.Servico(db);
        var vitrine = await UnicaAsync(banco, servico);

        var r = await servico.SalvarAsync(banco.TenantId, vitrine.Id,
            new EdicaoDoPortfolio(Slug: " MARE-AUTO "), default);

        Assert.True(r.Ok, r.Erro);
        Assert.Equal("mare-auto", r.Vitrine!.Slug);
    }

    // ═════════════════════════════ destaques e textos ═════════════════════════════

    [Fact]
    public async Task Mais_destaques_que_o_maximo_e_recusado()
    {
        using var banco = new PortfolioBanco();
        using var db = banco.Novo();
        var servico = banco.Servico(db);
        var vitrine = await UnicaAsync(banco, servico);

        var demais = Enumerable.Range(1, PortfolioSettings.MaximoDeDestaques + 1)
            .Select(n => $"Destaque {n}")
            .ToList();

        var r = await servico.SalvarAsync(banco.TenantId, vitrine.Id,
            new EdicaoDoPortfolio(Destaques: demais), default);

        Assert.False(r.Ok);
        Assert.True(r.Campos.ContainsKey("destaques"));
        Assert.Empty(vitrine.Highlights);
    }

    [Fact]
    public async Task Destaques_no_limite_passam_e_os_vazios_somem()
    {
        using var banco = new PortfolioBanco();
        using var db = banco.Novo();
        var servico = banco.Servico(db);
        var vitrine = await UnicaAsync(banco, servico);

        var r = await servico.SalvarAsync(banco.TenantId, vitrine.Id,
            new EdicaoDoPortfolio(Destaques: ["Garantia de 90 dias", "  ", " Peça original ", ""]), default);
        await db.SaveChangesAsync();

        Assert.True(r.Ok, r.Erro);
        Assert.Equal(new[] { "Garantia de 90 dias", "Peça original" }, r.Vitrine!.Highlights);
    }

    [Fact]
    public async Task Destaque_que_e_paragrafo_e_recusado()
    {
        using var banco = new PortfolioBanco();
        using var db = banco.Novo();
        var servico = banco.Servico(db);
        var vitrine = await UnicaAsync(banco, servico);

        var r = await servico.SalvarAsync(banco.TenantId, vitrine.Id,
            new EdicaoDoPortfolio(Destaques: [new string('x', PortfolioService.MaximoDoDestaque + 1)]), default);

        Assert.False(r.Ok);
        Assert.True(r.Campos.ContainsKey("destaques"));
    }

    [Fact]
    public async Task Campo_ausente_nao_mexe_no_que_ja_estava_salvo()
    {
        using var banco = new PortfolioBanco();
        using var db = banco.Novo();
        var servico = banco.Servico(db);
        var vitrine = await UnicaAsync(banco, servico);

        await servico.SalvarAsync(banco.TenantId, vitrine.Id, new EdicaoDoPortfolio(
            Headline: "Mecânica completa no Mucuripe",
            Horarios: "Seg a sex, 8h às 18h",
            Destaques: ["Garantia de 90 dias"]), default);
        await db.SaveChangesAsync();

        // A tela salva seção por seção: ligar o preço não pode apagar o horário nem o texto.
        var r = await servico.SalvarAsync(banco.TenantId, vitrine.Id,
            new EdicaoDoPortfolio(MostraPrecos: true), default);
        await db.SaveChangesAsync();

        Assert.True(r.Ok, r.Erro);
        Assert.True(r.Vitrine!.ShowPrices);
        Assert.Equal("Mecânica completa no Mucuripe", r.Vitrine.Headline);
        Assert.Equal("Seg a sex, 8h às 18h", r.Vitrine.Hours);
        Assert.Single(r.Vitrine.Highlights);
    }

    [Fact]
    public async Task Texto_vazio_limpa_o_campo()
    {
        using var banco = new PortfolioBanco();
        using var db = banco.Novo();
        var servico = banco.Servico(db);
        var vitrine = await UnicaAsync(banco, servico);

        await servico.SalvarAsync(banco.TenantId, vitrine.Id, new EdicaoDoPortfolio(Sobre: "Texto antigo"), default);
        await db.SaveChangesAsync();

        var r = await servico.SalvarAsync(banco.TenantId, vitrine.Id, new EdicaoDoPortfolio(Sobre: "   "), default);
        await db.SaveChangesAsync();

        Assert.True(r.Ok, r.Erro);
        Assert.Null(r.Vitrine!.About);
    }

    [Fact]
    public async Task Texto_maior_que_a_coluna_e_recusado_antes_de_chegar_ao_banco()
    {
        using var banco = new PortfolioBanco();
        using var db = banco.Novo();
        var servico = banco.Servico(db);
        var vitrine = await UnicaAsync(banco, servico);

        var r = await servico.SalvarAsync(banco.TenantId, vitrine.Id,
            new EdicaoDoPortfolio(Headline: new string('x', 121)), default);

        Assert.False(r.Ok);
        Assert.True(r.Campos.ContainsKey("headline"));
    }

    // ═════════════════════════════ WhatsApp ═════════════════════════════

    [Fact]
    public async Task Whatsapp_e_guardado_em_E164_e_o_invalido_e_recusado()
    {
        using var banco = new PortfolioBanco();
        using var db = banco.Novo();
        var servico = banco.Servico(db);
        var vitrine = await UnicaAsync(banco, servico);

        var ok = await servico.SalvarAsync(banco.TenantId, vitrine.Id,
            new EdicaoDoPortfolio(Whatsapp: "(85) 91111-2222"), default);
        await db.SaveChangesAsync();
        Assert.True(ok.Ok, ok.Erro);
        Assert.Equal("5585911112222", ok.Vitrine!.WhatsappNumber);

        var ruim = await servico.SalvarAsync(banco.TenantId, vitrine.Id,
            new EdicaoDoPortfolio(Whatsapp: "123"), default);
        Assert.False(ruim.Ok);
        Assert.True(ruim.Campos.ContainsKey("whatsapp"));
    }

    [Fact]
    public async Task Whatsapp_vazio_limpa_e_a_vitrine_volta_a_cair_na_filial()
    {
        using var banco = new PortfolioBanco();
        using var db = banco.Novo();
        var servico = banco.Servico(db);
        var vitrine = await UnicaAsync(banco, servico);

        await servico.SalvarAsync(banco.TenantId, vitrine.Id,
            new EdicaoDoPortfolio(Whatsapp: "(85) 91111-2222"), default);
        await db.SaveChangesAsync();

        var r = await servico.SalvarAsync(banco.TenantId, vitrine.Id, new EdicaoDoPortfolio(Whatsapp: ""), default);
        await db.SaveChangesAsync();

        Assert.True(r.Ok, r.Erro);
        Assert.Null(r.Vitrine!.WhatsappNumber);
    }

    // ═════════════════════════════ publicar e histórico ═════════════════════════════

    [Fact]
    public async Task Publicar_poe_no_ar_e_despublicar_tira()
    {
        using var banco = new PortfolioBanco();
        using var db = banco.Novo();
        var servico = banco.Servico(db);
        var vitrine = await UnicaAsync(banco, servico);

        var ligou = await servico.PublicarAsync(banco.TenantId, vitrine.Id, publicado: true, default);
        await db.SaveChangesAsync();
        Assert.True(ligou.Ok, ligou.Erro);
        Assert.True(ligou.Vitrine!.IsPublished);

        var desligou = await servico.PublicarAsync(banco.TenantId, vitrine.Id, publicado: false, default);
        await db.SaveChangesAsync();
        Assert.False(desligou.Vitrine!.IsPublished);

        var acoes = await db.ActivityLogs.IgnoreQueryFilters().AsNoTracking()
            .Where(a => a.EntityId == vitrine.Id)
            .Select(a => a.Action)
            .ToListAsync();

        Assert.Contains("portfolio.publicado", acoes);
        Assert.Contains("portfolio.despublicado", acoes);
    }

    [Fact]
    public async Task Salvar_grava_no_historico()
    {
        using var banco = new PortfolioBanco();
        using var db = banco.Novo();
        var servico = banco.Servico(db);
        var vitrine = await UnicaAsync(banco, servico);

        await servico.SalvarAsync(banco.TenantId, vitrine.Id, new EdicaoDoPortfolio(Headline: "Nova linha"), default);
        await db.SaveChangesAsync();

        var log = await db.ActivityLogs.IgnoreQueryFilters().AsNoTracking()
            .FirstOrDefaultAsync(a => a.EntityId == vitrine.Id && a.Action == "portfolio.salvo");

        Assert.NotNull(log);
        Assert.Equal(nameof(PortfolioSettings), log.EntityType);
        Assert.Equal(banco.TenantId, log.TenantId);
    }

    // ═════════════════════════════ recorte por oficina ═════════════════════════════

    [Fact]
    public async Task A_vitrine_de_outra_oficina_nao_pode_ser_lida_nem_salva()
    {
        using var banco = new PortfolioBanco();
        var doVizinho = banco.SemearVitrine(banco.OutroTenantId, "vizinho-auto");

        using var db = banco.Novo();
        var servico = banco.Servico(db);

        Assert.Null(await servico.PorIdAsync(banco.TenantId, doVizinho.Id, rastrear: false, default));

        var r = await servico.SalvarAsync(banco.TenantId, doVizinho.Id,
            new EdicaoDoPortfolio(Headline: "invasão"), default);

        Assert.False(r.Ok);
        Assert.Equal(StatusCodes.Status404NotFound, r.Status);

        var publicar = await servico.PublicarAsync(banco.TenantId, doVizinho.Id, publicado: true, default);
        Assert.Equal(StatusCodes.Status404NotFound, publicar.Status);
    }

    [Fact]
    public async Task O_criador_lista_so_o_catalogo_ativo_da_propria_oficina()
    {
        using var banco = new PortfolioBanco();
        using var db = banco.Novo();

        var catalogo = await banco.Servico(db).CatalogoAtivoAsync(banco.TenantId, default);

        Assert.DoesNotContain(banco.ServicoDoVizinhoId, catalogo.Select(s => s.Id));
        // Serviço desativado não entra: dar à oficina um interruptor que não acende nada só confunde.
        Assert.DoesNotContain(banco.RetificaInativaId, catalogo.Select(s => s.Id));
        Assert.Equal(4, catalogo.Count);
    }
}
