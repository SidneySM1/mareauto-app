using MareAuto.API.Common;
using MareAuto.API.Endpoints.Configuracoes;

namespace MareAuto.Tests.Configuracoes;

/// <summary>
/// Rótulos da tela e o contrato do mapeamento. O teste da aba Módulos existe porque é o único lugar
/// do sistema onde o dono da oficina liga e desliga coisa: cada chave PRECISA ter uma linha dizendo
/// o que passa a existir — "StockEnabled" não é resposta para ninguém.
/// </summary>
public sealed class RotulosConfiguracoesTests
{
    public static readonly string[] ChavesDeModulo = ["estoque", "financeiro", "comissao", "pesquisa", "radar", "filiais"];

    [Fact]
    public void Todo_modulo_opcional_tem_descricao_propria_em_portugues()
    {
        foreach (var chave in ChavesDeModulo)
        {
            var descricao = Rotulos.DescricaoDoModulo(chave);
            Assert.False(string.IsNullOrWhiteSpace(descricao));
            // Sem fallback: a descrição não pode ser só o nome do módulo.
            Assert.NotEqual(Rotulos.Modulo(chave), descricao);
            Assert.True(descricao.Length > 25, $"Descrição curta demais para {chave}: {descricao}");
        }
    }

    [Fact]
    public void Descricao_da_comissao_diz_que_depende_do_financeiro()
    {
        Assert.Contains("Financeiro", Rotulos.DescricaoDoModulo("comissao"));
    }

    [Fact]
    public void Abas_de_telas_3_29_tem_rotulo()
    {
        string[] abas = ["oficina", "modulos", "parametros", "termos", "chips", "agenda", "checklists", "manutencao"];
        foreach (var aba in abas)
            Assert.False(string.IsNullOrWhiteSpace(Rotulos.AbaDeConfiguracoes(aba)));

        Assert.Equal("Módulos", Rotulos.AbaDeConfiguracoes("modulos"));
        Assert.Equal("Baias e horários", Rotulos.AbaDeConfiguracoes("agenda"));
    }

    [Fact]
    public void Parametro_desconhecido_cai_no_humanizar_em_vez_de_mostrar_a_chave_crua()
    {
        Assert.Equal("Validade do orçamento (dias)", Rotulos.ParametroDeConfiguracao("quoteValidityDays"));
        Assert.DoesNotContain("algumCampoNovo", Rotulos.ParametroDeConfiguracao("algumCampoNovo"));
    }

    [Fact]
    public void Toda_faixa_numerica_tem_nome_em_portugues_na_tela()
    {
        // Se um parâmetro ganhar faixa e ninguém lhe der rótulo, o erro da tela sai em inglês.
        foreach (var chave in MareAuto.Infrastructure.Services.Settings.SettingsFaixas.Inteiros.Keys)
            Assert.NotEqual(chave, Rotulos.ParametroDeConfiguracao(chave));
        foreach (var chave in MareAuto.Infrastructure.Services.Settings.SettingsFaixas.Decimais.Keys)
            Assert.NotEqual(chave, Rotulos.ParametroDeConfiguracao(chave));
    }

    [Fact]
    public void Variaveis_do_termo_vem_entre_chaves_duplas_e_incluem_as_da_os()
    {
        var vars = ConfiguracoesMapas.VariaveisDoTermo;
        Assert.NotEmpty(vars);
        Assert.All(vars, v => Assert.StartsWith("{{", v));
        Assert.All(vars, v => Assert.EndsWith("}}", v));
        Assert.Contains("{{oficina.nome}}", vars);
        Assert.Contains("{{veiculo.placa}}", vars);
        Assert.Contains("{{os.numero}}", vars);
    }
}
