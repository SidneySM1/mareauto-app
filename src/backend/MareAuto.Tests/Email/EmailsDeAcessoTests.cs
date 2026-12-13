using MareAuto.Infrastructure.Services.Email;

namespace MareAuto.Tests.Email;

/// <summary>
/// O corpo dos dois e-mails de acesso. Funções puras, então o teste é direto — e vale a pena porque
/// três coisas aqui quebram em silêncio: o link faltar no corpo em texto, o nome da oficina injetar
/// marcação, e a validade sair escrita de um jeito que contradiz o próprio sistema.
/// </summary>
public class EmailsDeAcessoTests
{
    private const string Link = "https://app.exemplo/convite/tok-abc";

    [Fact]
    public void O_link_aparece_nas_duas_versoes_do_corpo()
    {
        // Em texto o endereço é a única forma de chegar ao sistema; em HTML ele aparece no botão E
        // escrito, porque cliente corporativo reescreve href e às vezes só dá para copiar e colar.
        var senha = EmailsDeAcesso.RecuperacaoDeSenha("Sidney", "Maré Auto", Link, TimeSpan.FromHours(1));
        var convite = EmailsDeAcesso.ConviteDeEquipe("Ana", "Maré Auto", "Mecânico", Link, TimeSpan.FromDays(7));

        foreach (var m in new[] { senha, convite })
        {
            Assert.Contains(Link, m.Html);
            Assert.Contains(Link, m.Texto);
            Assert.NotEmpty(m.Assunto);
            Assert.DoesNotContain("<", m.Texto);   // a versão em texto é texto de verdade
        }
    }

    [Fact]
    public void Nome_de_oficina_com_marcacao_sai_escapado()
    {
        var m = EmailsDeAcesso.ConviteDeEquipe("Ana", "<script>alerta()</script>", "Mecânico", Link, TimeSpan.FromDays(7));

        Assert.DoesNotContain("<script>", m.Html);
        Assert.Contains("&lt;script&gt;", m.Html);
    }

    [Fact]
    public void A_saudacao_usa_so_o_primeiro_nome_e_arruma_a_caixa_alta()
    {
        var m = EmailsDeAcesso.RecuperacaoDeSenha("SIDNEY GOMES DE SOUZA", "Maré Auto", Link, TimeSpan.FromHours(1));

        Assert.Contains("Olá, Sidney.", m.Texto);
        Assert.DoesNotContain("GOMES", m.Texto);
    }

    [Fact]
    public void Nome_vazio_nao_gera_saudacao_quebrada()
    {
        var m = EmailsDeAcesso.RecuperacaoDeSenha("   ", "Maré Auto", Link, TimeSpan.FromHours(1));

        Assert.DoesNotContain("Olá, .", m.Texto);
    }

    [Theory]
    // 59 min e 59 s é como uma validade de "1 hora" chega aqui: o relógio andou entre gravar o
    // token e montar o e-mail. Tem de dizer "1 hora", não "60 minutos".
    [InlineData(3599, "1 hora")]
    [InlineData(3600, "1 hora")]
    [InlineData(1800, "30 minutos")]
    [InlineData(60, "1 minuto")]
    [InlineData(604800, "7 dias")]
    [InlineData(86400, "24 horas")]
    public void A_validade_e_escrita_como_duracao(int segundos, string esperado)
    {
        Assert.Equal(esperado, EmailsDeAcesso.Validade(TimeSpan.FromSeconds(segundos)));
    }

    [Fact]
    public void Validade_ja_vencida_nao_vira_numero_negativo()
    {
        // Acontece se o e-mail sair depois do prazo (fila presa, relógio do servidor). Melhor uma
        // frase vaga que "vale por -3 minutos".
        Assert.Equal("pouco tempo", EmailsDeAcesso.Validade(TimeSpan.FromMinutes(-3)));
    }

    [Fact]
    public void O_convite_sem_papel_nao_deixa_frase_pela_metade()
    {
        var m = EmailsDeAcesso.ConviteDeEquipe("Ana", "Maré Auto", "", Link, TimeSpan.FromDays(7));

        Assert.DoesNotContain(" como ", m.Texto);
        Assert.Contains("Maré Auto", m.Texto);
    }
}
