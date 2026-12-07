using MareAuto.API.Endpoints.Tecnico;
using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;
using MareAuto.Infrastructure.Services.Tecnico;
using Microsoft.EntityFrameworkCore;

namespace MareAuto.Tests.Tecnico;

/// <summary>
/// O acervo de links da biblioteca técnica (API §26).
///
/// O que estes testes travam é a regra que faz o módulo valer com dez linhas em vez de mil:
/// <b>campo nulo no link quer dizer "serve para qualquer veículo"</b>. Se essa consulta errar, o
/// sintoma não é erro: é a tabela de torque de roda deixando de aparecer na gaveta do carro que está
/// na baia — e ninguém vai abrir um defeito dizendo "faltou um link que eu não sei que existe".
///
/// Em segundo lugar a ORDEM (mais usados primeiro, depois mais recentes), que é a única curadoria
/// que uma oficina de verdade mantém, e a conferência de URL no servidor.
/// </summary>
public class TecnicoTests
{
    private static FiltroDeLinks DoGol(string? sistema = null) =>
        new("Volkswagen", "Gol", 2012, VehicleCategory.Car, sistema);

    private static FiltroDeLinks DaCg(string? sistema = null) =>
        new("Honda", "CG 160", 2018, VehicleCategory.Motorcycle, sistema);

    private static async Task<List<string>> TitulosAsync(TechnicalLinkService servico, FiltroDeLinks filtro)
    {
        var (itens, _) = await servico.ListarAsync(filtro, 0, 50, CancellationToken.None);
        return [.. itens.Select(i => i.Title)];
    }

    // ───────────────────────── "Campo nulo = serve para qualquer veículo" ─────────────────────────

    [Fact]
    public async Task Link_sem_nenhum_recorte_serve_para_todo_veiculo()
    {
        using var banco = new TecnicoBanco();
        await using var db = banco.Novo();
        banco.Link(db, "Torque de roda", TechnicalLinkKind.Torque);
        await db.SaveChangesAsync();

        var (servico, _, _) = banco.Montar(db);

        // O mesmo link para um Gol 2012 e para uma CG 160 2018: é o caso que justifica a regra.
        Assert.Contains("Torque de roda", await TitulosAsync(servico, DoGol()));
        Assert.Contains("Torque de roda", await TitulosAsync(servico, DaCg()));
    }

    [Fact]
    public async Task Marca_sem_familia_serve_para_toda_a_marca_e_nao_para_a_outra()
    {
        using var banco = new TecnicoBanco();
        await using var db = banco.Novo();
        banco.Link(db, "Procedimento VW", TechnicalLinkKind.ProcedimentoProprio, marca: "Volkswagen");
        await db.SaveChangesAsync();

        var (servico, _, _) = banco.Montar(db);

        Assert.Contains("Procedimento VW", await TitulosAsync(servico, DoGol()));
        Assert.DoesNotContain("Procedimento VW", await TitulosAsync(servico, DaCg()));
    }

    [Fact]
    public async Task Familia_recorta_dentro_da_marca()
    {
        using var banco = new TecnicoBanco();
        await using var db = banco.Novo();
        banco.Link(db, "Diagrama do Gol", marca: "Volkswagen", familia: "Gol");
        banco.Link(db, "Diagrama do Fox", marca: "Volkswagen", familia: "Fox");
        await db.SaveChangesAsync();

        var (servico, _, _) = banco.Montar(db);
        var titulos = await TitulosAsync(servico, DoGol());

        Assert.Contains("Diagrama do Gol", titulos);
        Assert.DoesNotContain("Diagrama do Fox", titulos);
    }

    [Fact]
    public async Task Marca_e_familia_comparam_sem_ligar_para_maiuscula()
    {
        using var banco = new TecnicoBanco();
        await using var db = banco.Novo();
        banco.Link(db, "Gritando", marca: "VOLKSWAGEN", familia: "GOL");
        await db.SaveChangesAsync();

        var (servico, _, _) = banco.Montar(db);

        // O cadastro vem da FIPE em caixa alta e o veículo vem com a caixa que a tela gravou;
        // comparar cru esconderia o link sem nenhum sinal de erro.
        Assert.Contains("Gritando", await TitulosAsync(servico, DoGol()));
    }

    [Theory]
    [InlineData(null, null, true)]       // intervalo aberto nos dois lados
    [InlineData(2008, null, true)]       // "2008 em diante" — o Gol é 2012
    [InlineData(null, 2013, true)]       // "até 2013"
    [InlineData(2008, 2013, true)]       // dentro
    [InlineData(2014, null, false)]      // só depois
    [InlineData(null, 2011, false)]      // só antes
    [InlineData(2013, 2018, false)]      // faixa que não pega 2012
    public async Task Faixa_de_ano_e_aberta_quando_o_limite_e_nulo(int? de, int? ate, bool apareceNoGol2012)
    {
        using var banco = new TecnicoBanco();
        await using var db = banco.Novo();
        banco.Link(db, "Na faixa", marca: "Volkswagen", familia: "Gol", anoDe: de, anoAte: ate);
        await db.SaveChangesAsync();

        var (servico, _, _) = banco.Montar(db);
        var titulos = await TitulosAsync(servico, DoGol());

        Assert.Equal(apareceNoGol2012, titulos.Contains("Na faixa"));
    }

    [Fact]
    public async Task Consulta_sem_ano_nao_esconde_link_com_faixa()
    {
        using var banco = new TecnicoBanco();
        await using var db = banco.Novo();
        banco.Link(db, "Gol 2008–2013", marca: "Volkswagen", familia: "Gol", anoDe: 2008, anoAte: 2013);
        await db.SaveChangesAsync();

        var (servico, _, _) = banco.Montar(db);

        // O lado nulo da regra é o do LINK. Não saber o ano do carro (veículo que ainda não foi
        // cadastrado, placa sem consulta) não é motivo para esconder o diagrama que existe.
        var semAno = new FiltroDeLinks("Volkswagen", "Gol");
        Assert.Contains("Gol 2008–2013", await TitulosAsync(servico, semAno));
    }

    [Fact]
    public async Task Categoria_pega_a_moto_de_qualquer_marca()
    {
        using var banco = new TecnicoBanco();
        await using var db = banco.Novo();
        banco.Link(db, "Torque de moto", TechnicalLinkKind.Torque, categoria: VehicleCategory.Motorcycle);
        await db.SaveChangesAsync();

        var (servico, _, _) = banco.Montar(db);

        Assert.Contains("Torque de moto", await TitulosAsync(servico, DaCg()));
        Assert.DoesNotContain("Torque de moto", await TitulosAsync(servico, DoGol()));
    }

    [Fact]
    public async Task Sistema_nulo_serve_a_qualquer_sistema_e_sistema_escolhido_recorta()
    {
        using var banco = new TecnicoBanco();
        await using var db = banco.Novo();
        banco.Link(db, "Qualquer sistema");
        banco.Link(db, "Só elétrica", sistema: "elétrica");
        banco.Link(db, "Só freios", sistema: "freios");
        await db.SaveChangesAsync();

        var (servico, _, _) = banco.Montar(db);
        var eletrica = await TitulosAsync(servico, DoGol("elétrica"));

        Assert.Contains("Qualquer sistema", eletrica);
        Assert.Contains("Só elétrica", eletrica);
        Assert.DoesNotContain("Só freios", eletrica);

        // Sem escolher sistema, aparece tudo: a gaveta abre antes de a pessoa decidir o que procura.
        Assert.Equal(3, (await TitulosAsync(servico, DoGol())).Count);
    }

    [Fact]
    public async Task Tipo_filtra_e_aceita_lista_separada_por_virgula()
    {
        using var banco = new TecnicoBanco();
        await using var db = banco.Novo();
        banco.Link(db, "O diagrama", TechnicalLinkKind.Diagrama);
        banco.Link(db, "O manual", TechnicalLinkKind.Manual);
        banco.Link(db, "O torque", TechnicalLinkKind.Torque);
        await db.SaveChangesAsync();

        var (servico, _, _) = banco.Montar(db);
        var filtro = new FiltroDeLinks(Tipos: TiposDeLink.Lista("diagrama,manual"));
        var titulos = await TitulosAsync(servico, filtro);

        Assert.Equal(2, titulos.Count);
        Assert.DoesNotContain("O torque", titulos);
    }

    [Fact]
    public async Task Busca_livre_acha_por_titulo_marca_e_observacao()
    {
        using var banco = new TecnicoBanco();
        await using var db = banco.Novo();
        var comObservacao = banco.Link(db, "Esquema do painel", marca: "Volkswagen");
        comObservacao.Notes = "Chicote do painel na página 143";
        banco.Link(db, "Vista explodida do freio", TechnicalLinkKind.VistaExplodida);
        await db.SaveChangesAsync();

        var (servico, _, _) = banco.Montar(db);

        Assert.Single(await TitulosAsync(servico, new FiltroDeLinks(Busca: "PAINEL")));
        Assert.Single(await TitulosAsync(servico, new FiltroDeLinks(Busca: "143")));
        Assert.Single(await TitulosAsync(servico, new FiltroDeLinks(Busca: "volks")));
        Assert.Empty(await TitulosAsync(servico, new FiltroDeLinks(Busca: "carburador")));
    }

    // ───────────────────────── Ordem: é o que faz o link bom subir ─────────────────────────

    [Fact]
    public async Task Ordem_e_mais_usados_primeiro_depois_mais_recentes()
    {
        using var banco = new TecnicoBanco();
        await using var db = banco.Novo();

        // CreatedAt à mão: BaseEntity usa o relógio real e as quatro linhas nasceriam no mesmo
        // instante, deixando o desempate por data indefinido.
        banco.Link(db, "Usado 10 vezes", usos: 10, criadoEm: TecnicoBanco.AgoraUtc.AddDays(-30));
        banco.Link(db, "Usado 2 vezes", usos: 2, criadoEm: TecnicoBanco.AgoraUtc.AddDays(-20));
        banco.Link(db, "Novo sem uso", usos: 0, criadoEm: TecnicoBanco.AgoraUtc.AddDays(-1));
        banco.Link(db, "Velho sem uso", usos: 0, criadoEm: TecnicoBanco.AgoraUtc.AddDays(-10));
        await db.SaveChangesAsync();

        var (servico, _, _) = banco.Montar(db);

        Assert.Equal(
            ["Usado 10 vezes", "Usado 2 vezes", "Novo sem uso", "Velho sem uso"],
            await TitulosAsync(servico, new FiltroDeLinks()));
    }

    [Fact]
    public async Task Usei_conta_o_uso_marca_a_data_e_faz_o_link_subir()
    {
        using var banco = new TecnicoBanco();
        await using var db = banco.Novo();
        var alvo = banco.Link(db, "O que vai subir", usos: 0, criadoEm: TecnicoBanco.AgoraUtc.AddDays(-5));
        banco.Link(db, "O que estava na frente", usos: 1, criadoEm: TecnicoBanco.AgoraUtc.AddDays(-5));
        await db.SaveChangesAsync();

        var (servico, uow, _) = banco.Montar(db);

        await servico.RegistrarUsoAsync(alvo.Id, CancellationToken.None);
        await servico.RegistrarUsoAsync(alvo.Id, CancellationToken.None);
        await uow.CommitAsync(CancellationToken.None);

        var salvo = await db.TechnicalLinks.AsNoTracking().FirstAsync(l => l.Id == alvo.Id);
        Assert.Equal(2, salvo.UsageCount);
        Assert.Equal(TecnicoBanco.AgoraUtc, salvo.LastUsedAt);

        // É o ponto da feature: ninguém curou nada e o link bom está no topo.
        var titulos = await TitulosAsync(servico, new FiltroDeLinks());
        Assert.Equal("O que vai subir", titulos[0]);
    }

    [Fact]
    public async Task Usei_em_link_que_nao_existe_e_404_e_nao_explosao()
    {
        using var banco = new TecnicoBanco();
        await using var db = banco.Novo();
        var (servico, _, _) = banco.Montar(db);

        var resultado = await servico.RegistrarUsoAsync(Guid.CreateVersion7(), CancellationToken.None);

        Assert.False(resultado.Ok);
        Assert.Equal(404, resultado.Status);
    }

    // ───────────────────────── URL: conferida no servidor ─────────────────────────

    [Theory]
    [InlineData("javascript:alert(1)")]
    [InlineData("file:///C:/manual.pdf")]
    [InlineData("ftp://servidor/manual.pdf")]
    [InlineData("data:text/html,<script>alert(1)</script>")]
    [InlineData("não é um link")]
    [InlineData("veja aqui https://exemplo.local")]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(null)]
    public async Task Url_que_nao_e_http_ou_https_e_recusada_com_codigo_proprio(string? url)
    {
        using var banco = new TecnicoBanco();
        await using var db = banco.Novo();
        var (servico, _, _) = banco.Montar(db);

        var resultado = await servico.CriarAsync(
            new EdicaoDeLink("Um título", url, TechnicalLinkKind.Diagrama), banco.DonoId, CancellationToken.None);

        Assert.False(resultado.Ok);
        Assert.Equal(TechnicalLinkService.CodigoUrlInvalida, resultado.Codigo);
        Assert.Equal(400, resultado.Status);
        // A mensagem diz O QUE FAZER (API §0), não "valor inválido".
        Assert.Contains("http", resultado.Erro);
    }

    [Theory]
    [InlineData("duckduckgo.com/?q=diagrama", "https://duckduckgo.com/?q=diagrama")]
    [InlineData("  https://exemplo.local/a  ", "https://exemplo.local/a")]
    [InlineData("http://exemplo.local/a", "http://exemplo.local/a")]
    public void Url_sem_esquema_e_completada_com_https(string bruta, string esperada)
    {
        // Recusar "duckduckgo.com/?q=…" porque faltou o prefixo que o navegador esconde há dez anos
        // seria recusar por burocracia — a pessoa colou um endereço.
        Assert.Equal(esperada, TechnicalLinkService.NormalizarUrl(bruta));
    }

    // ───────────────────────── Validação do recorte ─────────────────────────

    [Fact]
    public async Task Familia_sem_marca_e_recusada_dizendo_o_que_fazer()
    {
        using var banco = new TecnicoBanco();
        await using var db = banco.Novo();
        var (servico, _, _) = banco.Montar(db);

        var resultado = await servico.CriarAsync(
            new EdicaoDeLink("Diagrama", "https://exemplo.local/a", TechnicalLinkKind.Diagrama, Familia: "Gol"),
            banco.DonoId, CancellationToken.None);

        // "Gol" sem marca apareceria para o Gol da VW e para qualquer outro modelo chamado Gol.
        Assert.False(resultado.Ok);
        Assert.True(resultado.Campos.ContainsKey("marca"));
    }

    [Fact]
    public async Task Ano_invertido_e_ano_absurdo_sao_recusados()
    {
        using var banco = new TecnicoBanco();
        await using var db = banco.Novo();
        var (servico, _, _) = banco.Montar(db);

        var invertido = await servico.CriarAsync(
            new EdicaoDeLink("A", "https://exemplo.local/a", TechnicalLinkKind.Manual, AnoDe: 2020, AnoAte: 2010),
            banco.DonoId, CancellationToken.None);
        Assert.True(invertido.Campos.ContainsKey("anoAte"));

        var absurdo = await servico.CriarAsync(
            new EdicaoDeLink("A", "https://exemplo.local/a", TechnicalLinkKind.Manual, AnoDe: 12),
            banco.DonoId, CancellationToken.None);
        Assert.True(absurdo.Campos.ContainsKey("anoDe"));
    }

    [Fact]
    public async Task Titulo_vazio_e_recusado()
    {
        using var banco = new TecnicoBanco();
        await using var db = banco.Novo();
        var (servico, _, _) = banco.Montar(db);

        var resultado = await servico.CriarAsync(
            new EdicaoDeLink("   ", "https://exemplo.local/a", TechnicalLinkKind.Manual), banco.DonoId, CancellationToken.None);

        Assert.False(resultado.Ok);
        Assert.True(resultado.Campos.ContainsKey("titulo"));
    }

    [Fact]
    public async Task Sistema_e_gravado_em_minusculas_para_a_comparacao_nao_depender_de_quem_digitou()
    {
        using var banco = new TecnicoBanco();
        await using var db = banco.Novo();
        var (servico, uow, _) = banco.Montar(db);

        var criado = await servico.CriarAsync(
            new EdicaoDeLink("Diagrama", "https://exemplo.local/a", TechnicalLinkKind.Diagrama, Sistema: "  Elétrica  "),
            banco.DonoId, CancellationToken.None);
        await uow.CommitAsync(CancellationToken.None);

        Assert.Equal("elétrica", criado.Link!.System);
        Assert.Contains("Diagrama", await TitulosAsync(servico, DoGol("ELÉTRICA")));
    }

    // ───────────────────────── Duplicado ─────────────────────────

    [Fact]
    public async Task Mesma_url_com_mesmo_recorte_e_recusada_com_o_link_que_ja_existe()
    {
        using var banco = new TecnicoBanco();
        await using var db = banco.Novo();
        var (servico, uow, _) = banco.Montar(db);

        var dados = new EdicaoDeLink("Diagrama do Gol", "https://exemplo.local/gol", TechnicalLinkKind.Diagrama,
            Marca: "Volkswagen", Familia: "Gol");

        await servico.CriarAsync(dados, banco.DonoId, CancellationToken.None);
        await uow.CommitAsync(CancellationToken.None);

        var segunda = await servico.CriarAsync(dados with { Titulo = "Outro nome" }, banco.DonoId, CancellationToken.None);

        Assert.False(segunda.Ok);
        Assert.Equal(409, segunda.Status);
        // Com o link em mãos a tela consegue oferecer "abrir o que já existe" em vez de só dizer não.
        Assert.Equal("Diagrama do Gol", segunda.Duplicado!.Title);
    }

    [Fact]
    public async Task Mesma_url_com_recorte_diferente_e_aceita()
    {
        using var banco = new TecnicoBanco();
        await using var db = banco.Novo();
        var (servico, uow, _) = banco.Montar(db);

        var dados = new EdicaoDeLink("Manual do motor", "https://exemplo.local/ea111", TechnicalLinkKind.Manual,
            Marca: "Volkswagen", Familia: "Gol", AnoDe: 2008, AnoAte: 2013);

        var primeira = await servico.CriarAsync(dados, banco.DonoId, CancellationToken.None);
        await uow.CommitAsync(CancellationToken.None);

        // "Vale para o Gol 2008–2013" e "vale para o Fox" são duas linhas legítimas com a mesma
        // página — é por isso que não há índice único em (tenant_id, url).
        var segunda = await servico.CriarAsync(dados with { Familia = "Fox" }, banco.DonoId, CancellationToken.None);
        await uow.CommitAsync(CancellationToken.None);

        Assert.True(primeira.Ok);
        Assert.True(segunda.Ok);
        Assert.Equal(2, await db.TechnicalLinks.CountAsync());
    }

    // ───────────────────────── DELETE inativa ─────────────────────────

    [Fact]
    public async Task Delete_inativa_e_nao_apaga_e_o_link_sai_da_lista()
    {
        using var banco = new TecnicoBanco();
        await using var db = banco.Novo();
        var link = banco.Link(db, "Vai sair");
        await db.SaveChangesAsync();

        var (servico, uow, _) = banco.Montar(db);
        await servico.InativarAsync(link.Id, CancellationToken.None);
        await uow.CommitAsync(CancellationToken.None);

        // A linha continua: o link pode estar citado numa OS antiga.
        var salvo = await db.TechnicalLinks.AsNoTracking().FirstOrDefaultAsync(l => l.Id == link.Id);
        Assert.NotNull(salvo);
        Assert.False(salvo.IsActive);

        Assert.Empty(await TitulosAsync(servico, new FiltroDeLinks()));
        Assert.Single(await TitulosAsync(servico, new FiltroDeLinks(IncluirInativos: true)));
    }

    [Fact]
    public async Task Editar_com_ativo_true_devolve_o_link_ao_acervo()
    {
        using var banco = new TecnicoBanco();
        await using var db = banco.Novo();
        var link = banco.Link(db, "Arquivado", ativo: false);
        await db.SaveChangesAsync();

        var (servico, uow, _) = banco.Montar(db);
        var resultado = await servico.AtualizarAsync(link.Id,
            new EdicaoDeLink("Arquivado", link.Url, TechnicalLinkKind.Diagrama, Ativo: true),
            CancellationToken.None);
        await uow.CommitAsync(CancellationToken.None);

        Assert.True(resultado.Ok);
        Assert.Single(await TitulosAsync(servico, new FiltroDeLinks()));
    }

    // ───────────────────────── Multi-tenant ─────────────────────────

    [Fact]
    public async Task Acervo_de_uma_oficina_nao_aparece_na_outra()
    {
        using var banco = new TecnicoBanco();

        await using (var semTenant = banco.NovoSemTenant())
        {
            banco.Link(semTenant, "Da Maré");
            banco.Link(semTenant, "Do vizinho", tenantId: banco.OutroTenantId);
            await semTenant.SaveChangesAsync();
        }

        await using var db = banco.Novo();
        var (servico, _, _) = banco.Montar(db);
        var titulos = await TitulosAsync(servico, new FiltroDeLinks());

        Assert.Equal(["Da Maré"], titulos);
    }

    [Fact]
    public async Task Usar_link_de_outra_oficina_nao_acha_o_link()
    {
        using var banco = new TecnicoBanco();
        Guid doVizinho;

        await using (var semTenant = banco.NovoSemTenant())
        {
            doVizinho = banco.Link(semTenant, "Do vizinho", tenantId: banco.OutroTenantId).Id;
            await semTenant.SaveChangesAsync();
        }

        await using var db = banco.Novo();
        var (servico, _, _) = banco.Montar(db);

        // 404 e não 403: o filtro global recorta antes, e dizer "existe mas não é seu" entregaria
        // que a oficina ao lado tem esse link.
        var resultado = await servico.RegistrarUsoAsync(doVizinho, CancellationToken.None);
        Assert.Equal(404, resultado.Status);
    }

    // ───────────────────────── Veículo e buscas prontas ─────────────────────────

    [Fact]
    public async Task Veiculo_do_cadastro_entra_na_busca_com_a_familia_e_nao_com_a_versao_da_fipe()
    {
        using var banco = new TecnicoBanco();
        await using var db = banco.Novo();
        var (servico, _, _) = banco.Montar(db);

        var veiculo = await servico.VeiculoAsync(banco.GolId, CancellationToken.None);

        Assert.NotNull(veiculo);
        Assert.Equal("Volkswagen", veiculo.Value.Marca);
        Assert.Equal("Gol", veiculo.Value.Familia);
        Assert.Equal(2012, veiculo.Value.Ano);
        Assert.Equal(VehicleCategory.Car, veiculo.Value.Categoria);

        // O termo sai com a família — "GOL 1.6 MI TOTAL FLEX 8V 4P" é sufixo de tabela de preço.
        var buscas = BuscasProntas.Para(veiculo.Value);
        Assert.All(buscas, b => Assert.DoesNotContain("TOTAL FLEX", b.Termo));
    }

    [Fact]
    public async Task Veiculo_que_nao_existe_devolve_nulo_em_vez_de_explodir()
    {
        using var banco = new TecnicoBanco();
        await using var db = banco.Novo();
        var (servico, _, _) = banco.Montar(db);

        Assert.Null(await servico.VeiculoAsync(Guid.CreateVersion7(), CancellationToken.None));
    }

    [Fact]
    public async Task Veiculo_de_outra_oficina_nao_e_lido()
    {
        using var banco = new TecnicoBanco();
        await using var db = banco.Novo(banco.OutroTenantId);
        var (servico, _, _) = banco.Montar(db);

        Assert.Null(await servico.VeiculoAsync(banco.GolId, CancellationToken.None));
    }

    // ───────────────────────── Tipos: o contrato de API §26 ─────────────────────────

    [Fact]
    public void Os_oito_tipos_de_api_26_existem_e_vao_e_voltam_em_snake_case()
    {
        var esperados = new[] { "manual", "diagrama", "vista_explodida", "torque", "boletim", "procedimento_proprio", "video", "outro" };

        Assert.Equal(esperados, TiposDeLink.Opcoes.Select(o => o.Id));
        Assert.Equal(Enum.GetValues<TechnicalLinkKind>().Length, esperados.Length);

        foreach (var kind in Enum.GetValues<TechnicalLinkKind>())
        {
            var api = TiposDeLink.Api(kind);
            Assert.True(TiposDeLink.TryParse(api, out var voltou));
            Assert.Equal(kind, voltou);

            // O nome C# também é aceito: quem chama a API fora da tela tenta isso primeiro.
            Assert.True(TiposDeLink.TryParse(kind.ToString(), out var peloNome));
            Assert.Equal(kind, peloNome);

            Assert.False(string.IsNullOrWhiteSpace(TiposDeLink.Rotulo(kind)));
        }

        Assert.False(TiposDeLink.TryParse("diagramaa", out _));
        Assert.False(TiposDeLink.TryParse(null, out _));
    }

    [Fact]
    public void O_tipo_da_busca_pronta_usa_a_mesma_grafia_do_tipo_de_link()
    {
        // A tela usa UM ícone por tipo: o botão "Diagrama elétrico" da busca e o link salvo de
        // diagrama são a mesma coisa para quem olha.
        foreach (var tipo in Enum.GetValues<BuscasProntas.TipoDeBusca>())
        {
            var api = TiposDeLink.DaBusca(tipo);
            Assert.True(TiposDeLink.TryParse(api, out _), $"{tipo} virou \"{api}\", que não é tipo de link");
        }
    }

    // ───────────────────────── Alcance (o texto "serve para") ─────────────────────────

    [Theory]
    [InlineData(null, null, null, null, null, "Qualquer veículo")]
    [InlineData("Honda", null, null, null, null, "Honda")]
    [InlineData("Honda", "CG 160", null, null, null, "Honda · CG 160")]
    [InlineData("Honda", "CG 160", 2016, 2020, null, "Honda · CG 160 · 2016–2020")]
    [InlineData("Honda", "CG 160", 2016, null, null, "Honda · CG 160 · 2016 em diante")]
    [InlineData("Honda", "CG 160", null, 2020, null, "Honda · CG 160 · até 2020")]
    [InlineData("Honda", "CG 160", 2018, 2018, null, "Honda · CG 160 · 2018")]
    [InlineData(null, null, null, null, "freios", "freios")]
    public void Alcance_diz_para_quem_o_link_serve(string? marca, string? familia, int? de, int? ate, string? sistema, string esperado)
    {
        var link = new TechnicalLink
        {
            Title = "x",
            Url = "https://exemplo.local",
            Brand = marca,
            ModelFamily = familia,
            YearFrom = de,
            YearTo = ate,
            System = sistema,
        };

        // "Qualquer veículo" em vez de linha vazia: é a diferença entre "funciona em tudo" e
        // "alguém esqueceu de preencher".
        Assert.Equal(esperado, link.Alcance());
    }

    // ───────────────────────── ActivityLog ─────────────────────────

    [Fact]
    public async Task Criar_editar_remover_e_usar_gravam_ActivityLog()
    {
        using var banco = new TecnicoBanco();
        await using var db = banco.Novo();
        var (servico, uow, _) = banco.Montar(db);

        var criado = await servico.CriarAsync(
            new EdicaoDeLink("Diagrama", "https://exemplo.local/a", TechnicalLinkKind.Diagrama), banco.DonoId, CancellationToken.None);
        await uow.CommitAsync(CancellationToken.None);

        var id = criado.Link!.Id;
        await servico.AtualizarAsync(id, new EdicaoDeLink("Diagrama novo", "https://exemplo.local/a", TechnicalLinkKind.Diagrama), CancellationToken.None);
        await servico.RegistrarUsoAsync(id, CancellationToken.None);
        await servico.InativarAsync(id, CancellationToken.None);
        await uow.CommitAsync(CancellationToken.None);

        var linhas = await db.ActivityLogs.AsNoTracking()
            .Where(a => a.EntityId == id)
            .Select(a => new { a.Action, a.EntityType })
            .ToListAsync();

        // API §0: não há rota de escrita sem log. "usou" entra na conta de propósito — "quem abriu o
        // diagrama antes de desmontar" é o que se quer saber quando o serviço volta.
        Assert.Equal(["criou", "editou", "removeu", "usou"], linhas.Select(l => l.Action).Order(StringComparer.Ordinal));
        Assert.All(linhas, l => Assert.Equal(nameof(TechnicalLink), l.EntityType));
    }

    // ───────────────────────── Seed de demonstração ─────────────────────────

    [Fact]
    public async Task Seed_demo_cria_os_links_e_e_idempotente()
    {
        using var banco = new TecnicoBanco();
        await using var db = banco.NovoSemTenant();

        await TecnicoSeedDefaults.SemearDemoAsync(db, banco.TenantId, CancellationToken.None);
        var depoisDaPrimeira = await db.TechnicalLinks.IgnoreQueryFilters().CountAsync(l => l.TenantId == banco.TenantId);

        // O hook Demo roda a CADA arranque com Seed:Demo=true.
        await TecnicoSeedDefaults.SemearDemoAsync(db, banco.TenantId, CancellationToken.None);
        var depoisDaSegunda = await db.TechnicalLinks.IgnoreQueryFilters().CountAsync(l => l.TenantId == banco.TenantId);

        Assert.True(depoisDaPrimeira > 0);
        Assert.Equal(depoisDaPrimeira, depoisDaSegunda);
    }

    [Fact]
    public async Task Seed_demo_abre_com_conteudo_para_o_carro_e_para_a_moto()
    {
        using var banco = new TecnicoBanco();

        await using (var semTenant = banco.NovoSemTenant())
            await TecnicoSeedDefaults.SemearDemoAsync(semTenant, banco.TenantId, CancellationToken.None);

        await using var db = banco.Novo();
        var (servico, _, _) = banco.Montar(db);

        // A gaveta aberta vazia não demonstra nada — e tem de ter conteúdo nos DOIS tipos de veículo.
        Assert.NotEmpty(await TitulosAsync(servico, DoGol()));
        Assert.NotEmpty(await TitulosAsync(servico, DaCg()));

        // Nenhum link do demo aponta para arquivo de terceiro: só busca em buscador público
        // (APIS-EXTERNAS-VERIFICADAS §8 — nada hospedado, nada de PDF alheio).
        var urls = await db.TechnicalLinks.AsNoTracking().Select(l => l.Url).ToListAsync();
        Assert.All(urls, u => Assert.StartsWith("https://", u));
        Assert.All(urls, u => Assert.DoesNotContain(".pdf", u));
    }

    [Fact]
    public async Task Seed_demo_poe_uso_nos_links_para_a_ordem_aparecer_na_primeira_abertura()
    {
        using var banco = new TecnicoBanco();

        await using (var semTenant = banco.NovoSemTenant())
            await TecnicoSeedDefaults.SemearDemoAsync(semTenant, banco.TenantId, CancellationToken.None);

        await using var db = banco.Novo();
        var (servico, _, _) = banco.Montar(db);
        var (itens, _) = await servico.ListarAsync(new FiltroDeLinks(), 0, 50, CancellationToken.None);

        // Com tudo em zero a lista pareceria ordenada por data e a regra do módulo ficaria invisível.
        Assert.True(itens[0].UsageCount > 0);
        Assert.True(itens[0].UsageCount >= itens[itens.Count - 1].UsageCount);
    }

    // ───────────────────────── Paginação ─────────────────────────

    [Fact]
    public async Task Pagina_2_nao_repete_linha_quando_tudo_tem_uso_zero_e_a_mesma_data()
    {
        using var banco = new TecnicoBanco();
        await using var db = banco.Novo();
        for (var i = 0; i < 6; i++)
            banco.Link(db, $"Link {i}", criadoEm: TecnicoBanco.AgoraUtc);
        await db.SaveChangesAsync();

        var (servico, _, _) = banco.Montar(db);
        var (p1, total) = await servico.ListarAsync(new FiltroDeLinks(), 0, 3, CancellationToken.None);
        var (p2, _) = await servico.ListarAsync(new FiltroDeLinks(), 3, 3, CancellationToken.None);

        Assert.Equal(6, total);
        // Sem o desempate por Id, o seed (que grava tudo no mesmo segundo) faria a página 2 repetir.
        Assert.Empty(p1.Select(l => l.Id).Intersect(p2.Select(l => l.Id)));
    }
}
