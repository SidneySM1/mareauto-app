using MareAuto.Domain.Enums;
using MareAuto.Infrastructure.Services.Ai;
using MareAuto.Infrastructure.Services.Catalog;

namespace MareAuto.Tests.Ia;

/// <summary>
/// IA-02 — sugestão de itens de orçamento (IA.md §5).
///
/// O teste que mais importa aqui é o do <b>id fantasma</b>: a IA devolve um <c>catalogoId</c> que não
/// estava na lista enviada, e a linha tem de virar item livre em vez de entrar no orçamento do
/// cliente apontando para um serviço que não existe. É a mesma validação que o Radar faz com
/// <c>suggestedServiceIds</c>, e pelo mesmo motivo.
///
/// Depois dele, o do <b>preço</b>: o valor sai do catálogo, nunca da resposta. Uma IA que informa
/// preço é uma IA que fecha orçamento.
/// </summary>
public class IaOrcamentoServiceTests
{
    private const string Queixa = "Barulho ao frear e o pedal está baixo. Range quando freio forte.";

    private static async Task<(IaBanco Banco, IaBanco.Servicos S, IaContextoDaOs Ctx, IaCatalogo Catalogo)> MontarAsync(
        IaBanco.KyLlmFake? ia = null, IaEstado? estado = null)
    {
        var banco = new IaBanco(Queixa, diagnostico: "Pastilha dianteira com 2 mm.");
        var db = banco.Novo();
        var s = banco.Montar(db, ia, estado);
        var ctx = await banco.ContextoAsync(s);
        var catalogo = await banco.CatalogoAsync(s, IaOrcamentoService.TextoDeBusca(ctx));
        return (banco, s, ctx, catalogo);
    }

    private static string RespostaCom(Guid servicoId, Guid pecaId) => $$"""
        {
          "itens": [
            { "tipo": "servico", "descricao": "Trocar pastilhas dianteiras", "catalogoId": "{{servicoId}}",
              "quantidade": 1, "justificativa": "Pastilha com 2 mm", "urgencia": "Safety" },
            { "tipo": "peca", "descricao": "Pastilha dianteira", "catalogoId": "{{pecaId}}",
              "quantidade": 1, "justificativa": "Par dianteiro", "urgencia": "Safety" },
            { "tipo": "servico", "descricao": "Limpeza do sistema de freio", "catalogoId": null,
              "quantidade": 1, "justificativa": "Pó de pastilha acumulado", "urgencia": "Optional" }
          ],
          "observacoes": "Confirmar a medida do disco antes de fechar."
        }
        """;

    // ───────────────────────── Caminho com IA ─────────────────────────

    [Fact]
    public async Task Resposta_valida_vira_itens_com_preco_do_catalogo()
    {
        var banco = new IaBanco(Queixa, diagnostico: "Pastilha dianteira com 2 mm.");
        using var _d = banco;
        var servicoId = banco.ServicosDoCatalogo["Troca de pastilhas de freio dianteiras"];
        var pecaId = banco.PecasDoCatalogo["Pastilha de freio dianteira"];

        var db = banco.Novo();
        var s = banco.Montar(db, new IaBanco.KyLlmFake { Resposta = RespostaCom(servicoId, pecaId) });
        var ctx = await banco.ContextoAsync(s);

        var r = await s.Orcamento.SugerirAsync(ctx, CancellationToken.None);

        Assert.False(r.Fallback);
        Assert.Equal(3, r.Itens.Count);

        var servico = r.Itens[0];
        Assert.Equal(CatalogKinds.Servico, servico.Tipo);
        Assert.Equal(servicoId, servico.CatalogoId);
        Assert.Equal(180m, servico.PrecoUnitario);          // preço DO CATÁLOGO
        Assert.Equal(60, servico.Minutos);                  // tempo DO CATÁLOGO
        Assert.Equal("SRV-01", servico.Codigo);
        Assert.Equal(Urgency.Safety, servico.Urgencia);

        var peca = r.Itens[1];
        Assert.Equal(CatalogKinds.Peca, peca.Tipo);
        Assert.Equal(pecaId, peca.CatalogoId);
        Assert.Equal(120m, peca.PrecoUnitario);

        // Item livre: sem id e SEM preço — a pessoa digita o valor depois de inserir.
        var livre = r.Itens[2];
        Assert.Null(livre.CatalogoId);
        Assert.Null(livre.PrecoUnitario);
        Assert.Equal(Urgency.Optional, livre.Urgencia);

        Assert.Equal("Confirmar a medida do disco antes de fechar.", r.Observacoes);
    }

    [Fact]
    public async Task Id_que_nao_estava_no_catalogo_enviado_vira_item_livre_e_nao_item_fantasma()
    {
        var intruso = Guid.CreateVersion7();
        var resposta = $$"""
            {"itens":[{"tipo":"servico","descricao":"Trocar pastilhas","catalogoId":"{{intruso}}",
                       "quantidade":1,"justificativa":"x","urgencia":"Safety"}],"observacoes":""}
            """;

        var (banco, s, ctx, _) = await MontarAsync(new IaBanco.KyLlmFake { Resposta = resposta });
        using var _d = banco;

        var r = await s.Orcamento.SugerirAsync(ctx, CancellationToken.None);

        Assert.False(r.Fallback);
        var item = Assert.Single(r.Itens);
        Assert.Null(item.CatalogoId);          // o id foi DESCARTADO
        Assert.Null(item.PrecoUnitario);       // e por isso não há preço de catálogo
        Assert.Equal("Trocar pastilhas", item.Descricao);
    }

    [Fact]
    public async Task Id_de_outro_tenant_tambem_e_descartado()
    {
        var banco = new IaBanco(Queixa);
        using var _d = banco;

        // Serviço de OUTRA oficina: existe no banco, mas não no catálogo que foi ao prompt.
        Guid doOutroTenant;
        using (var escrita = banco.NovoSemTenant())
        {
            var servico = new Domain.Entities.ServiceCatalogItem
            {
                TenantId = banco.OutroTenantId,
                Code = "SRV-X",
                Name = "Troca de pastilhas de freio dianteiras",
                Category = "Freios",
                Price = 999m,
                IsActive = true,
            };
            CatalogText.Atualizar(servico);
            escrita.ServiceCatalogItems.Add(servico);
            escrita.SaveChanges();
            doOutroTenant = servico.Id;
        }

        var resposta = $$"""
            {"itens":[{"tipo":"servico","descricao":"Trocar pastilhas","catalogoId":"{{doOutroTenant}}",
                       "quantidade":1,"justificativa":"x","urgencia":"Safety"}],"observacoes":""}
            """;

        var db = banco.Novo();
        var s = banco.Montar(db, new IaBanco.KyLlmFake { Resposta = resposta });
        var ctx = await banco.ContextoAsync(s);

        var r = await s.Orcamento.SugerirAsync(ctx, CancellationToken.None);

        var item = Assert.Single(r.Itens);
        Assert.Null(item.CatalogoId);
        Assert.Null(item.PrecoUnitario);
    }

    [Fact]
    public async Task Preco_que_a_ia_mandar_na_resposta_e_ignorado()
    {
        var banco = new IaBanco(Queixa);
        using var _d = banco;
        var servicoId = banco.ServicosDoCatalogo["Troca de pastilhas de freio dianteiras"];

        var resposta = $$"""
            {"itens":[{"tipo":"servico","descricao":"Trocar pastilhas","catalogoId":"{{servicoId}}",
                       "quantidade":1,"preco":2500.00,"precoUnitario":2500.00,"valor":2500.00,
                       "justificativa":"x","urgencia":"Safety"}],"observacoes":""}
            """;

        var db = banco.Novo();
        var s = banco.Montar(db, new IaBanco.KyLlmFake { Resposta = resposta });
        var ctx = await banco.ContextoAsync(s);

        var r = await s.Orcamento.SugerirAsync(ctx, CancellationToken.None);

        var item = Assert.Single(r.Itens);
        Assert.Equal(180m, item.PrecoUnitario);   // o do catálogo, não os 2.500 da IA
    }

    [Fact]
    public async Task Mais_de_doze_itens_e_cortado_no_teto_de_IA_md_5()
    {
        var itens = string.Join(",", Enumerable.Range(1, 30).Select(i =>
            $$"""{"tipo":"servico","descricao":"Item {{i}}","catalogoId":null,"quantidade":1,"justificativa":"x","urgencia":"Recommended"}"""));

        var (banco, s, ctx, _) = await MontarAsync(new IaBanco.KyLlmFake
        {
            Resposta = $$"""{"itens":[{{itens}}],"observacoes":""}""",
        });
        using var _d = banco;

        var r = await s.Orcamento.SugerirAsync(ctx, CancellationToken.None);

        Assert.Equal(IaOrcamentoService.MaximoDeItens, r.Itens.Count);
    }

    [Fact]
    public async Task Item_sem_descricao_e_descartado()
    {
        var (banco, s, ctx, _) = await MontarAsync(new IaBanco.KyLlmFake
        {
            Resposta = """
                {"itens":[{"tipo":"servico","descricao":"   ","catalogoId":null,"quantidade":1},
                          {"tipo":"servico","descricao":"Trocar pastilhas","catalogoId":null,"quantidade":2}],
                 "observacoes":""}
                """,
        });
        using var _d = banco;

        var r = await s.Orcamento.SugerirAsync(ctx, CancellationToken.None);

        var item = Assert.Single(r.Itens);
        Assert.Equal("Trocar pastilhas", item.Descricao);
        Assert.Equal(2m, item.Quantidade);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-3)]
    public async Task Quantidade_invalida_vira_um(decimal quantidade)
    {
        var (banco, s, ctx, _) = await MontarAsync(new IaBanco.KyLlmFake
        {
            Resposta = $$"""
                {"itens":[{"tipo":"servico","descricao":"Trocar pastilhas","catalogoId":null,
                           "quantidade":{{quantidade}},"justificativa":"x","urgencia":"Recommended"}],"observacoes":""}
                """,
        });
        using var _d = banco;

        var r = await s.Orcamento.SugerirAsync(ctx, CancellationToken.None);
        Assert.Equal(1m, Assert.Single(r.Itens).Quantidade);
    }

    [Fact]
    public async Task Chamada_usa_o_caso_de_uso_a_temperatura_e_o_timeout_de_IA_md()
    {
        var banco = new IaBanco(Queixa);
        using var _d = banco;
        var ia = new IaBanco.KyLlmFake
        {
            Resposta = """{"itens":[{"tipo":"servico","descricao":"x","catalogoId":null,"quantidade":1}],"observacoes":""}""",
        };

        var db = banco.Novo();
        var s = banco.Montar(db, ia);
        var ctx = await banco.ContextoAsync(s);

        await s.Orcamento.SugerirAsync(ctx, CancellationToken.None);

        Assert.Equal(AiUseCase.QuoteSuggest, ia.Usos[0]);
        Assert.Equal(IaOrcamentoService.Temperatura, ia.Opcoes[0].Temperature);
        Assert.Equal(IaOrcamentoService.Timeout, ia.Opcoes[0].Timeout);
        Assert.Equal(IaPrompts.Orcamento, ia.Sistemas[0]);
    }

    // ───────────────────────── Nada bloqueia o trabalho ─────────────────────────

    [Fact]
    public async Task Sem_ia_o_fallback_acha_no_catalogo_pelas_palavras_da_queixa()
    {
        var ia = new IaBanco.KyLlmFake { Configurado = false };
        var (banco, s, ctx, _) = await MontarAsync(ia);
        using var _d = banco;

        var r = await s.Orcamento.SugerirAsync(ctx, CancellationToken.None);

        Assert.Equal(0, ia.Chamadas);
        Assert.True(r.Fallback);
        Assert.NotEmpty(r.Itens);
        // Queixa de freio achou os itens de freio, e todos com id e preço de verdade.
        Assert.All(r.Itens, i => Assert.NotNull(i.CatalogoId));
        Assert.Contains(r.Itens, i => i.Descricao.Contains("freio", StringComparison.OrdinalIgnoreCase));
        Assert.False(string.IsNullOrWhiteSpace(r.Motivo));
    }

    [Fact]
    public async Task Uso_desligado_no_card_nem_chama_a_ia()
    {
        var ia = new IaBanco.KyLlmFake { Resposta = """{"itens":[],"observacoes":""}""" };
        var desligado = new IaEstado(true, Diagnostico: true, Orcamento: false, Mensagens: true, "kyllm-rapido", null);
        var (banco, s, ctx, _) = await MontarAsync(ia, desligado);
        using var _d = banco;

        var r = await s.Orcamento.SugerirAsync(ctx, CancellationToken.None);

        Assert.Equal(0, ia.Chamadas);
        Assert.True(r.Fallback);
        Assert.Contains("desligado", r.Motivo);
    }

    [Theory]
    [InlineData("creditos_esgotados")]
    [InlineData("timeout")]
    [InlineData("json_invalido")]
    public async Task Falha_da_ia_cai_no_fallback_do_catalogo(string codigo)
    {
        var (banco, s, ctx, _) = await MontarAsync(new IaBanco.KyLlmFake { ErroCodigo = codigo });
        using var _d = banco;

        var r = await s.Orcamento.SugerirAsync(ctx, CancellationToken.None);

        Assert.True(r.Fallback);
        Assert.NotEmpty(r.Itens);
        Assert.False(string.IsNullOrWhiteSpace(r.Motivo));
    }

    [Fact]
    public async Task Resposta_sem_item_cai_no_fallback()
    {
        var (banco, s, ctx, _) = await MontarAsync(new IaBanco.KyLlmFake
        {
            Resposta = """{"itens":[],"observacoes":"nada a sugerir"}""",
        });
        using var _d = banco;

        var r = await s.Orcamento.SugerirAsync(ctx, CancellationToken.None);

        Assert.True(r.Fallback);
        Assert.NotEmpty(r.Itens);
    }

    [Fact]
    public async Task Sem_queixa_nem_diagnostico_pede_o_texto_em_vez_de_chamar_a_ia()
    {
        var banco = new IaBanco(queixa: "");
        using var _d = banco;
        var ia = new IaBanco.KyLlmFake { Resposta = """{"itens":[],"observacoes":""}""" };

        var db = banco.Novo();
        var s = banco.Montar(db, ia);
        var ctx = await banco.ContextoAsync(s);

        var r = await s.Orcamento.SugerirAsync(ctx, CancellationToken.None);

        Assert.Equal(0, ia.Chamadas);
        Assert.True(r.Fallback);
        Assert.Empty(r.Itens);
        Assert.Contains("queixa", r.Motivo);
    }

    // ───────────────────────── Recorte do catálogo ─────────────────────────

    [Fact]
    public async Task Catalogo_do_prompt_so_tem_itens_do_tenant()
    {
        var (banco, s, _, catalogo) = await MontarAsync();
        using var _d = banco;

        var idsDoTenant = banco.ServicosDoCatalogo.Values.Concat(banco.PecasDoCatalogo.Values).ToHashSet();
        Assert.All(catalogo.Servicos, i => Assert.Contains(i.Id, idsDoTenant));
        Assert.All(catalogo.Pecas, i => Assert.Contains(i.Id, idsDoTenant));
    }

    [Fact]
    public void Fallback_sem_termo_nenhum_nao_inventa_item()
    {
        var r = IaOrcamentoService.Fallback("   ", IaCatalogo.Vazio, "sem ia");

        Assert.True(r.Fallback);
        Assert.Empty(r.Itens);
    }
}
