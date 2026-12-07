using System.Text.Json;
using MareAuto.Infrastructure.Services.Ai;

namespace MareAuto.Tests.Ia;

/// <summary>
/// O prompt que sai da oficina nos três usos da OS (IA.md §0, §4, §5 e §6).
///
/// <b>Este é um teste de REGRESSÃO DE LGPD.</b> O cliente fictício de <see cref="IaBanco"/> tem
/// telefone, segundo telefone, CPF, e-mail, endereço e nome completo preenchidos; o veículo tem VIN,
/// RENAVAM e placa inteira. Nenhum desses valores pode aparecer nos JSONs de fatos. Se alguém trocar
/// a montagem campo-por-campo por um <c>JsonSerializer.Serialize(cliente)</c> — que é a mudança
/// "inofensiva" que acontece quando o arquivo é editado às pressas —, este teste fica vermelho antes
/// de o dado sair da máquina da oficina.
///
/// Os três prompts são verificados, e não só um: o vazamento costuma entrar pelo uso que foi escrito
/// depois.
/// </summary>
public class IaFactsBuilderTests
{
    private static async Task<(IaBanco Banco, IaContextoDaOs Ctx, IaFactsBuilder Fatos, IaCatalogo Catalogo)> MontarAsync()
    {
        var banco = new IaBanco(diagnostico: "Pastilha dianteira com 2 mm e disco com sulco.");
        var db = banco.Novo();
        var s = banco.Montar(db);
        var ctx = await banco.ContextoAsync(s);
        var catalogo = await banco.CatalogoAsync(s, IaOrcamentoService.TextoDeBusca(ctx));
        return (banco, ctx, s.Fatos, catalogo);
    }

    /// <summary>Os valores que NUNCA podem sair da oficina, um por linha, com o nome do campo.</summary>
    private static void NaoVazaDadoPessoal(string json, string prompt)
    {
        foreach (var (campo, valor) in new[]
                 {
                     ("telefone", IaBanco.Telefone),
                     ("telefone 2", "558533334444"),
                     ("CPF", IaBanco.Documento),
                     ("e-mail", IaBanco.Email),
                     ("endereço", IaBanco.Rua),
                     ("CEP", "60000000"),
                     ("nome completo", IaBanco.NomeCompleto),
                     ("sobrenome", "Albuquerque"),
                     ("placa inteira", IaBanco.Placa),
                     ("VIN", "93HFA16509Z100001"),
                     ("RENAVAM", "12345678901"),
                 })
        {
            Assert.False(json.Contains(valor, StringComparison.OrdinalIgnoreCase),
                $"{prompt}: o prompt levou o {campo} do cliente ({valor}).");
        }
    }

    [Fact]
    public async Task Prompt_de_IA_01_nao_leva_dado_pessoal()
    {
        var (banco, ctx, fatos, _) = await MontarAsync();
        using var _d = banco;

        NaoVazaDadoPessoal(fatos.MontarDiagnostico(ctx, ctx.Os.CustomerComplaint), "IA-01");
    }

    [Fact]
    public async Task Prompt_de_IA_02_nao_leva_dado_pessoal()
    {
        var (banco, ctx, fatos, catalogo) = await MontarAsync();
        using var _d = banco;

        NaoVazaDadoPessoal(fatos.MontarOrcamento(ctx, catalogo), "IA-02");
    }

    [Fact]
    public async Task Prompt_de_IA_03_nao_leva_dado_pessoal()
    {
        var (banco, ctx, fatos, _) = await MontarAsync();
        using var _d = banco;

        foreach (var objetivo in IaTermos.Objetivos)
            NaoVazaDadoPessoal(fatos.MontarMensagem(ctx, objetivo, "pode falar que o carro está pronto"),
                $"IA-03 ({objetivo})");
    }

    [Fact]
    public async Task Prompt_de_IA_03_leva_so_o_primeiro_nome_e_a_placa_parcial()
    {
        var (banco, ctx, fatos, _) = await MontarAsync();
        using var _d = banco;

        using var doc = JsonDocument.Parse(fatos.MontarMensagem(ctx, "agradecer", null));
        var contexto = doc.RootElement.GetProperty("contexto");

        Assert.Equal("Sidney", contexto.GetProperty("cliente").GetProperty("primeiroNome").GetString());
        Assert.Equal("ABC-1*23", contexto.GetProperty("veiculo").GetProperty("placaParcial").GetString());
    }

    [Fact]
    public async Task Prompt_de_IA_01_tem_a_estrutura_de_IA_md_4()
    {
        var (banco, ctx, fatos, _) = await MontarAsync();
        using var _d = banco;

        using var doc = JsonDocument.Parse(fatos.MontarDiagnostico(ctx, "Barulho ao frear"));
        var raiz = doc.RootElement;

        foreach (var chave in new[] { "queixa", "veiculo", "dtc", "historicoResumido" })
            Assert.True(raiz.TryGetProperty(chave, out _), $"falta a chave {chave} no JSON de fatos de IA-01");

        var veiculo = raiz.GetProperty("veiculo");
        foreach (var chave in new[] { "marca", "familia", "ano", "km", "combustivel", "cambio" })
            Assert.True(veiculo.TryGetProperty(chave, out _), $"falta {chave} no veículo de IA-01");

        Assert.Equal("Barulho ao frear", raiz.GetProperty("queixa").GetString());
        Assert.Equal("Honda", veiculo.GetProperty("marca").GetString());
        Assert.Equal("Civic", veiculo.GetProperty("familia").GetString());
        Assert.Equal(2008, veiculo.GetProperty("ano").GetInt32());
        // Km de referência é o de ENTRADA da OS (medido no check-in), não o último do cadastro.
        Assert.Equal(147_000, veiculo.GetProperty("km").GetInt32());
        Assert.Equal("Manual", veiculo.GetProperty("cambio").GetString());
        Assert.Equal("P0301", raiz.GetProperty("dtc")[0].GetString());

        // A placa não entra em IA-01 nem parcial: o diagnóstico é técnico e não precisa dela.
        Assert.False(veiculo.TryGetProperty("placaParcial", out _));
    }

    [Fact]
    public async Task Prompt_de_IA_01_leva_o_historico_de_manutencao()
    {
        var (banco, ctx, fatos, _) = await MontarAsync();
        using var _d = banco;

        using var doc = JsonDocument.Parse(fatos.MontarDiagnostico(ctx, "Barulho ao frear"));
        var historico = doc.RootElement.GetProperty("historicoResumido");

        Assert.Equal(1, historico.GetArrayLength());
        Assert.Equal("Troca de óleo e filtro", historico[0].GetProperty("descricao").GetString());
        Assert.Equal(137_800, historico[0].GetProperty("km").GetInt32());
        Assert.Equal(IaBanco.Hoje.AddMonths(-13).ToString("yyyy-MM-dd"), historico[0].GetProperty("data").GetString());
    }

    [Fact]
    public async Task Prompt_de_IA_02_leva_o_catalogo_com_os_ids_para_a_ia_escolher()
    {
        var (banco, ctx, fatos, catalogo) = await MontarAsync();
        using var _d = banco;

        using var doc = JsonDocument.Parse(fatos.MontarOrcamento(ctx, catalogo));
        var bloco = doc.RootElement.GetProperty("catalogo");

        var servicos = bloco.GetProperty("servicos").EnumerateArray().ToList();
        var pecas = bloco.GetProperty("pecas").EnumerateArray().ToList();

        Assert.Equal(catalogo.Servicos.Count, servicos.Count);
        Assert.Equal(catalogo.Pecas.Count, pecas.Count);
        Assert.Contains(servicos, s => s.GetProperty("id").GetString()
            == banco.ServicosDoCatalogo["Troca de pastilhas de freio dianteiras"].ToString());

        // PREÇO NÃO VAI AO PROMPT (IA.md §5: a IA não informa preço). Se fosse, o modelo o repetiria
        // e a tela mostraria "valor sugerido pela IA" — que é exatamente o que não pode existir.
        foreach (var item in servicos.Concat(pecas))
            Assert.False(item.TryGetProperty("preco", out _), "o catálogo foi ao prompt com preço");

        Assert.DoesNotContain("189,90", fatos.MontarOrcamento(ctx, catalogo));
        Assert.DoesNotContain("189.90", fatos.MontarOrcamento(ctx, catalogo));
    }

    [Fact]
    public async Task Prompt_de_IA_02_leva_o_diagnostico_salvo_como_objeto_quando_e_json()
    {
        var banco = new IaBanco(diagnostico: "Pastilha com 2 mm.");
        using var _d = banco;

        using (var escrita = banco.Novo())
        {
            var os = escrita.ServiceOrders.First(o => o.Id == banco.OsId);
            os.DiagnosisJson = """{"sistemasProvaveis":["freios"],"urgencia":"alta"}""";
            escrita.SaveChanges();
        }

        var db = banco.Novo();
        var s = banco.Montar(db);
        var ctx = await banco.ContextoAsync(s);
        var catalogo = await banco.CatalogoAsync(s, IaOrcamentoService.TextoDeBusca(ctx));

        using var doc = JsonDocument.Parse(s.Fatos.MontarOrcamento(ctx, catalogo));
        var diagnostico = doc.RootElement.GetProperty("diagnosticoJson");

        Assert.Equal(JsonValueKind.Object, diagnostico.ValueKind);
        Assert.Equal("freios", diagnostico.GetProperty("sistemasProvaveis")[0].GetString());
    }

    [Fact]
    public async Task Prompt_de_IA_02_manda_nulo_quando_o_diagnostico_salvo_nao_e_json()
    {
        var banco = new IaBanco();
        using var _d = banco;

        using (var escrita = banco.Novo())
        {
            var os = escrita.ServiceOrders.First(o => o.Id == banco.OsId);
            os.DiagnosisJson = "não é json";
            escrita.SaveChanges();
        }

        var db = banco.Novo();
        var s = banco.Montar(db);
        var ctx = await banco.ContextoAsync(s);

        using var doc = JsonDocument.Parse(s.Fatos.MontarOrcamento(ctx, IaCatalogo.Vazio));

        // Nulo explícito, como no Radar: o campo existe e o modelo vê que não há diagnóstico
        // estruturado. O que não pode é chegar lá a string solta "não é json" como se fosse dado.
        Assert.Equal(JsonValueKind.Null, doc.RootElement.GetProperty("diagnosticoJson").ValueKind);
        Assert.DoesNotContain("não é json", s.Fatos.MontarOrcamento(ctx, IaCatalogo.Vazio));
    }

    [Fact]
    public async Task Prompt_de_IA_03_nao_leva_valor_nem_forma_de_pagamento()
    {
        var (banco, ctx, fatos, _) = await MontarAsync();
        using var _d = banco;

        // A OS de teste tem Total = 1.250,00. Se o total fosse ao prompt, o modelo o citaria e a
        // mensagem seria recusada pelo validador (sem "R$", sem centavos) TODA VEZ — ou, pior,
        // passaria com um preço que a oficina não combinou.
        var json = fatos.MontarMensagem(ctx, "explicar_orcamento", null);

        Assert.DoesNotContain("1250", json);
        Assert.DoesNotContain("1250.00", json);
        Assert.DoesNotContain("1.250", json);
        Assert.DoesNotContain("pagamento", json, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("total", json, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Prompt_de_IA_03_tem_a_estrutura_de_IA_md_6()
    {
        var (banco, ctx, fatos, _) = await MontarAsync();
        using var _d = banco;

        using var doc = JsonDocument.Parse(fatos.MontarMensagem(ctx, "avisar_atraso", "atrasou a peça"));
        var raiz = doc.RootElement;

        Assert.Equal("avisar_atraso", raiz.GetProperty("objetivo").GetString());
        Assert.Equal("atrasou a peça", raiz.GetProperty("instrucaoLivre").GetString());

        var contexto = raiz.GetProperty("contexto");
        foreach (var chave in new[] { "oficina", "cliente", "os", "veiculo", "itens" })
            Assert.True(contexto.TryGetProperty(chave, out _), $"falta {chave} no contexto de IA-03");

        Assert.Equal("Maré Auto", contexto.GetProperty("oficina").GetProperty("nome").GetString());
        Assert.Equal(1180, contexto.GetProperty("os").GetProperty("numero").GetInt32());
        Assert.Equal("Em diagnóstico", contexto.GetProperty("os").GetProperty("status").GetString());
        Assert.Equal(IaBanco.Hoje.AddDays(2).ToString("yyyy-MM-dd"),
            contexto.GetProperty("os").GetProperty("previsao").GetString());
    }

    [Fact]
    public async Task Prompt_de_sistema_de_IA_03_interpola_oficina_e_primeiro_nome()
    {
        var (banco, ctx, _, _) = await MontarAsync();
        using var _d = banco;

        var sistema = IaPrompts.Mensagem(ctx.NomeDaOficina, IaFactsBuilder.PrimeiroNome(ctx));

        Assert.Contains("em nome da oficina Maré Auto", sistema);
        Assert.Contains("para o cliente Sidney", sistema);
        Assert.Contains("no máximo 2 emojis", sistema);
        Assert.DoesNotContain(IaBanco.NomeCompleto, sistema);
        // O JSON de exemplo tem de chegar ao modelo com UMA chave (armadilha do `$"""`).
        Assert.Contains("""{"mensagem": string, "tom": string}""", sistema);
    }

    [Fact]
    public async Task Cliente_sem_nome_vira_voce_e_nao_quebra_o_prompt()
    {
        var banco = new IaBanco(ajustarCliente: c => c.Name = "   ");
        using var _d = banco;

        var db = banco.Novo();
        var s = banco.Montar(db);
        var ctx = await banco.ContextoAsync(s);

        using var doc = JsonDocument.Parse(s.Fatos.MontarMensagem(ctx, "agradecer", null));
        Assert.Equal("você", doc.RootElement.GetProperty("contexto").GetProperty("cliente")
            .GetProperty("primeiroNome").GetString());
    }
}
