using MareAuto.Infrastructure.Services.Messaging;

namespace MareAuto.Tests.Mensagens;

/// <summary>
/// Renderização de templates (NOTIFICACOES §8): variáveis conhecidas e desconhecidas, moeda, data,
/// escape do texto do cliente e bloco condicional com true/false/ausente.
/// </summary>
public sealed class TemplateRendererTests
{
    private readonly TemplateRenderer _renderer = new();

    private static Dictionary<string, object?> Vars(params (string Chave, object? Valor)[] pares)
    {
        var d = new Dictionary<string, object?>(StringComparer.Ordinal);
        foreach (var (chave, valor) in pares) d[chave] = valor;
        return d;
    }

    [Fact]
    public void Troca_variavel_conhecida()
    {
        var r = _renderer.Render("Olá {{cliente.primeiroNome}}!", Vars(("cliente.primeiroNome", "Sidney")));

        Assert.Equal("Olá Sidney!", r.Text);
        Assert.Empty(r.UnknownVariables);
    }

    [Fact]
    public void Variavel_desconhecida_fica_vazia_e_gera_aviso_sem_quebrar()
    {
        var r = _renderer.Render("Oi {{cliente.apelido}}, tudo bem?", Vars(("cliente.primeiroNome", "Sidney")));

        Assert.Equal("Oi, tudo bem?", r.Text);
        Assert.Equal(["cliente.apelido"], r.UnknownVariables);
        Assert.Contains("Variável desconhecida: {{cliente.apelido}}", r.Avisos);
    }

    [Fact]
    public void Variavel_conhecida_com_valor_nulo_nao_gera_aviso()
    {
        var r = _renderer.Render("Previsão: {{os.previsao}}", Vars(("os.previsao", null)));

        Assert.Empty(r.UnknownVariables);
    }

    [Fact]
    public void Formata_dinheiro_data_e_hora_em_pt_br()
    {
        var r = _renderer.Render(
            "{{orcamento.total}} · {{orcamento.validade}} · {{agendamento.hora}}",
            Vars(("orcamento.total", 1289.90m),
                 ("orcamento.validade", new DateOnly(2026, 12, 6)),
                 ("agendamento.hora", new TimeOnly(14, 30))));

        Assert.Equal("R$ 1.289,90 · 06/12/2026 · 14:30", r.Text);
    }

    [Fact]
    public void Data_com_hora_usa_o_fuso_do_tenant()
    {
        // 06/12/2026 21:00 UTC = 17:00 em Manaus (UTC-4).
        var utc = new DateTime(2026, 12, 6, 21, 0, 0, DateTimeKind.Utc);
        var fuso = TimeZoneInfo.FindSystemTimeZoneById("America/Manaus");

        var r = _renderer.Render("Previsão: {{os.previsao}}", Vars(("os.previsao", utc)), fuso);

        Assert.Equal("Previsão: 06/12/2026 às 17:00", r.Text);
    }

    [Fact]
    public void Texto_do_cliente_nao_e_interpretado_como_variavel()
    {
        // A queixa veio do cliente e contém "{{...}}": renderizar duas vezes seria injeção de template.
        var r = _renderer.Render("Queixa: {{os.queixa}}",
            Vars(("os.queixa", "barulho {{oficina.nome}} na roda"), ("oficina.nome", "Maré Auto")));

        Assert.Equal("Queixa: barulho {{oficina.nome}} na roda", r.Text);
    }

    [Fact]
    public void Bloco_condicional_verdadeiro_mantem_o_miolo()
    {
        var corpo = "{{mecanico.nome}} pediu {{peca.qtd}}× {{peca.nome}} para a OS #{{os.numero}}" +
                    "{{#peca.bloqueante}} e não consegue continuar sem ela{{/peca.bloqueante}}.";

        var r = _renderer.Render(corpo, Vars(
            ("mecanico.nome", "João"), ("peca.qtd", 2), ("peca.nome", "pastilha"),
            ("os.numero", 1234), ("peca.bloqueante", true)));

        Assert.Equal("João pediu 2× pastilha para a OS #1234 e não consegue continuar sem ela.", r.Text);
        Assert.Empty(r.UnknownVariables);
    }

    [Fact]
    public void Bloco_condicional_falso_remove_o_miolo()
    {
        var corpo = "OS #{{os.numero}}{{#peca.bloqueante}} bloqueada{{/peca.bloqueante}}.";

        var r = _renderer.Render(corpo, Vars(("os.numero", 7), ("peca.bloqueante", false)));

        Assert.Equal("OS #7.", r.Text);
        Assert.Empty(r.UnknownVariables);
    }

    [Fact]
    public void Bloco_de_variavel_ausente_e_removido_e_gera_aviso()
    {
        var r = _renderer.Render("OS #{{os.numero}}{{#os.origemRadar}} (Radar){{/os.origemRadar}}.",
            Vars(("os.numero", 7)));

        Assert.Equal("OS #7.", r.Text);
        Assert.Equal(["os.origemRadar"], r.UnknownVariables);
    }

    [Theory]
    [InlineData(0, false)]
    [InlineData(3, true)]
    [InlineData("", false)]
    [InlineData("x", true)]
    public void Verdade_do_bloco_segue_a_regra_do_documento(object valor, bool esperado)
    {
        Assert.Equal(esperado, TemplateRenderer.EhVerdadeiro(valor));
    }

    [Fact]
    public void Lista_vazia_e_falsa_e_lista_com_item_e_verdadeira()
    {
        Assert.False(TemplateRenderer.EhVerdadeiro(Array.Empty<string>()));
        Assert.True(TemplateRenderer.EhVerdadeiro(new[] { "a" }));
        Assert.False(TemplateRenderer.EhVerdadeiro(null));
    }

    [Fact]
    public void Corta_em_mil_caracteres()
    {
        var r = _renderer.Render(new string('a', 1200), Vars());

        Assert.True(r.Truncated);
        Assert.Equal(1000, r.Text.Length);
        Assert.EndsWith("…", r.Text);
    }

    [Fact]
    public void Citadas_lista_variaveis_de_texto_e_de_bloco()
    {
        var citadas = TemplateRenderer.Citadas("{{a.b}} {{#c.d}}x{{/c.d}} {{a.b}}");

        Assert.Equal(["a.b", "c.d"], citadas.OrderBy(x => x, StringComparer.Ordinal).ToArray());
    }
}
