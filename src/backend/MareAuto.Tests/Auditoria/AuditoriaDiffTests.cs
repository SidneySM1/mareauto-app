using MareAuto.API.Common;
using MareAuto.API.Endpoints.Auditoria;

namespace MareAuto.Tests.Auditoria;

/// <summary>
/// Leitura do <c>changesJson</c> (AUD-01: "detalhe com diff sem segredos"). O módulo não controla quem
/// escreve o log, então o diff tem de aguentar os formatos que aparecem na prática e nunca quebrar.
/// </summary>
public sealed class AuditoriaDiffTests
{
    [Fact]
    public void Sem_changes_json_nao_tem_diff()
    {
        Assert.Empty(AuditoriaConsulta.Diff(null));
        Assert.Empty(AuditoriaConsulta.Diff(""));
        Assert.Empty(AuditoriaConsulta.Diff("   "));
        Assert.Empty(AuditoriaConsulta.Diff("{}"));
    }

    [Fact]
    public void Par_por_campo_vira_de_e_para()
    {
        var diff = AuditoriaConsulta.Diff("""{"status":{"de":"Approved","para":"InProgress"}}""");

        var linha = Assert.Single(diff);
        Assert.Equal("status", linha.Campo);
        Assert.Equal("Status", linha.Rotulo);
        Assert.Equal("Approved", linha.De);
        Assert.Equal("InProgress", linha.Para);
        Assert.True(linha.Era);
        Assert.Equal(AuditoriaAlteracao.Tipos.Texto, linha.Tipo);
    }

    [Theory]
    [InlineData("""{"km":{"from":100,"to":200}}""")]
    [InlineData("""{"km":{"old":100,"new":200}}""")]
    [InlineData("""{"km":{"anterior":100,"novo":200}}""")]
    [InlineData("""{"km":{"antes":100,"depois":200}}""")]
    public void Aceita_os_apelidos_de_antes_e_depois(string json)
    {
        var linha = Assert.Single(AuditoriaConsulta.Diff(json));

        Assert.Equal("Quilometragem", linha.Rotulo);
        Assert.Equal("100", linha.De);
        Assert.Equal("200", linha.Para);
        Assert.Equal(AuditoriaAlteracao.Tipos.Numero, linha.Tipo);
    }

    [Fact]
    public void Par_de_objetos_compara_campo_a_campo_e_ignora_o_que_nao_mudou()
    {
        var diff = AuditoriaConsulta.Diff("""
            {"antes":{"status":"Draft","total":100.0,"observacao":"igual"},
             "depois":{"status":"Sent","total":189.9,"observacao":"igual"}}
            """);

        Assert.Equal(2, diff.Count);
        Assert.DoesNotContain(diff, a => a.Campo == "observacao");

        var total = diff.Single(a => a.Campo == "total");
        Assert.Equal("Total", total.Rotulo);
        Assert.Equal("100.0", total.De);
        Assert.Equal("189.9", total.Para);
        Assert.Equal(AuditoriaAlteracao.Tipos.Dinheiro, total.Tipo);
    }

    [Fact]
    public void Campo_que_desapareceu_no_depois_tambem_e_alteracao()
    {
        var diff = AuditoriaConsulta.Diff("""{"antes":{"prazo":"2026-12-07T18:00:00Z"},"depois":{}}""");

        var linha = Assert.Single(diff);
        Assert.Equal("Prazo", linha.Rotulo);
        Assert.Equal("2026-12-07T18:00:00Z", linha.De);
        Assert.Null(linha.Para);
        Assert.True(linha.Era);
        Assert.Equal(AuditoriaAlteracao.Tipos.Data, linha.Tipo);
    }

    [Fact]
    public void Valores_simples_viram_linhas_sem_antes()
    {
        var diff = AuditoriaConsulta.Diff("""{"nome":"Oficina Maré","slug":"mare","ip":"10.0.0.1"}""");

        Assert.Equal(3, diff.Count);
        Assert.All(diff, a => Assert.False(a.Era));
        Assert.All(diff, a => Assert.Null(a.De));
        Assert.Equal("Nome", diff[0].Rotulo);
        Assert.Equal("Oficina Maré", diff[0].Para);
        Assert.Equal("Identificador na URL", diff[1].Rotulo);
        Assert.Equal("IP", diff[2].Rotulo);
    }

    [Fact]
    public void Tipos_sao_inferidos_do_valor_e_do_nome_do_campo()
    {
        var diff = AuditoriaConsulta.Diff("""
            {"valorTotal":1289.9,"quantidade":3,"ativo":true,"entregueEm":"2026-12-06T14:03:00Z",
             "nascimento":"1990-05-12","placa":"ABC1D23","itens":[1,2],"endereco":{"rua":"X"}}
            """);

        string Tipo(string campo) => diff.Single(a => a.Campo == campo).Tipo;

        Assert.Equal(AuditoriaAlteracao.Tipos.Dinheiro, Tipo("valorTotal"));
        Assert.Equal(AuditoriaAlteracao.Tipos.Numero, Tipo("quantidade"));
        Assert.Equal(AuditoriaAlteracao.Tipos.Booleano, Tipo("ativo"));
        Assert.Equal(AuditoriaAlteracao.Tipos.Data, Tipo("entregueEm"));
        Assert.Equal(AuditoriaAlteracao.Tipos.Data, Tipo("nascimento"));
        Assert.Equal(AuditoriaAlteracao.Tipos.Texto, Tipo("placa"));
        Assert.Equal(AuditoriaAlteracao.Tipos.Json, Tipo("itens"));
        Assert.Equal(AuditoriaAlteracao.Tipos.Json, Tipo("endereco"));

        // Rótulo do campo sem tradução cadastrada ainda sai legível.
        Assert.Equal("Valor total", diff.Single(a => a.Campo == "valorTotal").Rotulo);
        Assert.Equal("Nascimento", diff.Single(a => a.Campo == "nascimento").Rotulo);
    }

    [Fact]
    public void Objeto_comum_num_campo_nao_e_confundido_com_par_antes_depois()
    {
        var linha = Assert.Single(AuditoriaConsulta.Diff("""{"endereco":{"rua":"X","numero":"10"}}"""));

        Assert.False(linha.Era);
        Assert.Equal(AuditoriaAlteracao.Tipos.Json, linha.Tipo);
        Assert.Contains("\"rua\"", linha.Para);
    }

    [Fact]
    public void Segredo_nunca_aparece_no_diff_mesmo_se_alguem_gravar()
    {
        // O contrato do IActivityLogger proíbe segredo no changesJson; aqui está a segunda tranca, porque
        // a tabela é append-only e um vazamento ficaria para sempre.
        var diff = AuditoriaConsulta.Diff("""
            {"nome":"Ana","senha":"123456","passwordHash":"abc","apiToken":"xyz","Authorization":"Bearer k"}
            """);

        var linha = Assert.Single(diff);
        Assert.Equal("nome", linha.Campo);

        var emPar = AuditoriaConsulta.Diff("""{"antes":{"senha":"a","nome":"Ana"},"depois":{"senha":"b","nome":"Bia"}}""");
        Assert.Equal("nome", Assert.Single(emPar).Campo);
    }

    [Fact]
    public void Json_invalido_virou_uma_linha_de_texto_em_vez_de_erro()
    {
        var linha = Assert.Single(AuditoriaConsulta.Diff("isto não é json"));

        Assert.Equal("valor", linha.Campo);
        Assert.Equal("isto não é json", linha.Para);
        Assert.False(linha.Era);
    }

    [Fact]
    public void Json_que_nao_e_objeto_tambem_e_mostrado()
    {
        Assert.Equal("42", Assert.Single(AuditoriaConsulta.Diff("42")).Para);
        Assert.Equal("texto", Assert.Single(AuditoriaConsulta.Diff("\"texto\"")).Para);
    }

    [Fact]
    public void Resumo_formata_em_pt_BR_e_corta_no_terceiro_campo()
    {
        var diff = AuditoriaConsulta.Diff("""
            {"status":{"de":"Approved","para":"InProgress"},
             "total":{"de":1000.0,"para":1289.9},
             "ativo":{"de":false,"para":true},
             "km":{"de":1,"para":2}}
            """);

        var resumo = AuditoriaConsulta.Resumo(diff);

        Assert.StartsWith("Status: Approved → InProgress", resumo);
        Assert.Contains(" · ", resumo);
        Assert.Contains("1.289,90", resumo);           // dinheiro com separador pt-BR
        Assert.EndsWith("+2", resumo);                 // só as duas primeiras aparecem
        Assert.Equal(string.Empty, AuditoriaConsulta.Resumo([]));
    }

    [Fact]
    public void Resumo_de_valor_simples_nao_desenha_seta()
    {
        var resumo = AuditoriaConsulta.Resumo(AuditoriaConsulta.Diff("""{"ip":"10.0.0.1"}"""));

        Assert.Equal("IP: 10.0.0.1", resumo);
        Assert.DoesNotContain("→", resumo);
    }

    [Fact]
    public void Booleano_e_vazio_formatados_para_leitura()
    {
        Assert.Equal("Sim", AuditoriaConsulta.FormatarPt("true", AuditoriaAlteracao.Tipos.Booleano));
        Assert.Equal("Não", AuditoriaConsulta.FormatarPt("false", AuditoriaAlteracao.Tipos.Booleano));
        Assert.Equal("vazio", AuditoriaConsulta.FormatarPt(null, AuditoriaAlteracao.Tipos.Texto));
        Assert.Equal("06/12/2026", AuditoriaConsulta.FormatarPt("2026-12-06", AuditoriaAlteracao.Tipos.Data));
        Assert.Equal("06/12/2026 14:03", AuditoriaConsulta.FormatarPt("2026-12-06T14:03:00", AuditoriaAlteracao.Tipos.Data));
    }

    [Fact]
    public void Deteccao_de_data_iso_nao_pega_texto_qualquer()
    {
        Assert.True(AuditoriaConsulta.EhDataIso("2026-12-06"));
        Assert.True(AuditoriaConsulta.EhDataIso("2026-12-06T14:03:00Z"));
        Assert.False(AuditoriaConsulta.EhDataIso("ABC1D23"));
        Assert.False(AuditoriaConsulta.EhDataIso("06/12/2026"));
        Assert.False(AuditoriaConsulta.EhDataIso("2026"));
    }
}

/// <summary>
/// Tradução de tipo de entidade, ação e campo (<c>Rotulos.Auditoria.cs</c>), espelho de
/// <c>src/lib/labels/auditoria.ts</c>. O ponto crítico é o FALLBACK: módulos que ainda não existem vão
/// gravar chaves que ninguém cadastrou aqui, e nada pode aparecer cru na tela.
/// </summary>
public sealed class RotulosAuditoriaTests
{
    [Theory]
    [InlineData("ServiceOrder", "Ordem de serviço")]
    [InlineData("service_order", "Ordem de serviço")]
    [InlineData("AppUser", "Usuário")]
    [InlineData("Customer", "Cliente")]
    [InlineData("Vehicle", "Veículo")]
    [InlineData("Quote", "Orçamento")]
    [InlineData("Tenant", "Oficina")]
    [InlineData("Arquivo", "Arquivo")]
    public void Entidades_conhecidas_traduzidas(string entityType, string esperado) =>
        Assert.Equal(esperado, Rotulos.Entidade(entityType));

    [Fact]
    public void Entidade_desconhecida_sai_legivel_e_nunca_vazia()
    {
        Assert.Equal("Loyalty program", Rotulos.Entidade("LoyaltyProgram"));
        Assert.Equal("Loyalty program", Rotulos.Entidade("loyalty_program"));
        Assert.Equal("—", Rotulos.Entidade(null));
        Assert.Equal("—", Rotulos.Entidade("  "));
    }

    [Theory]
    [InlineData("service_order.created", "criou")]
    [InlineData("quote.updated", "alterou")]
    [InlineData("customer.deleted", "excluiu")]
    [InlineData("quote.sent", "enviou")]
    [InlineData("quote.approved", "aprovou")]
    [InlineData("service_order.cancelled", "cancelou")]
    [InlineData("usuario.login", "entrou")]
    [InlineData("usuario.logout", "saiu")]
    [InlineData("usuario.senha_alterada", "alterou a senha")]
    [InlineData("tenant.provisionado", "cadastrou a oficina")]
    [InlineData("arquivo.enviado", "enviou um arquivo")]
    [InlineData("created", "criou")]
    public void Acoes_conhecidas_traduzidas(string acao, string esperado) =>
        Assert.Equal(esperado, Rotulos.Acao(acao));

    [Fact]
    public void Acao_desconhecida_sai_legivel()
    {
        Assert.Equal("prazo alterado", Rotulos.Acao("os.prazo_alterado"));
        Assert.Equal("ponto virado", Rotulos.Acao("coisa.pontoVirado"));
        Assert.Equal("—", Rotulos.Acao(null));
    }

    [Theory]
    [InlineData("status", "Status")]
    [InlineData("valorTotal", "Valor total")]
    [InlineData("total", "Total")]
    [InlineData("kmAtual", "Quilometragem")]
    [InlineData("placa", "Placa")]
    [InlineData("promisedAt", "Prazo prometido")]
    [InlineData("ip", "IP")]
    public void Campos_conhecidos_traduzidos(string campo, string esperado) =>
        Assert.Equal(esperado, Rotulos.CampoAuditoria(campo));

    [Fact]
    public void Campo_desconhecido_sai_legivel()
    {
        Assert.Equal("Cor do capacete", Rotulos.CampoAuditoria("corDoCapacete"));
        Assert.Equal("Cor do capacete", Rotulos.CampoAuditoria("cor_do_capacete"));
        Assert.Equal("—", Rotulos.CampoAuditoria(null));
    }

    [Fact]
    public void Chave_normalizada_ignora_separadores_e_caixa()
    {
        Assert.Equal("serviceorder", Rotulos.NormalizarChave("ServiceOrder"));
        Assert.Equal("serviceorder", Rotulos.NormalizarChave("service_order"));
        Assert.Equal("serviceorder", Rotulos.NormalizarChave("Service Order"));
    }
}
