using MareAuto.Infrastructure.Services.Settings;

namespace MareAuto.Tests.Configuracoes;

/// <summary>
/// Faixas dos parâmetros (DOMINIO §2.2; API §3). Puro, sem banco: é a camada que impede
/// <c>RadarDailyLimit = 5000</c> de virar 5 mil mensagens no dia seguinte.
/// </summary>
public sealed class SettingsFaixasTests
{
    [Theory]
    [InlineData(10)]
    [InlineData(30)]
    [InlineData(100)]
    public void Radar_dentro_da_faixa_passa(int limite)
    {
        var erros = SettingsFaixas.Validar(new ParametrosParaSalvar { RadarDailyLimit = limite });
        Assert.Empty(erros);
    }

    [Theory]
    [InlineData(9)]
    [InlineData(0)]
    [InlineData(101)]
    [InlineData(5000)]
    public void Radar_fora_da_faixa_10_a_100_e_recusado(int limite)
    {
        var erros = SettingsFaixas.Validar(new ParametrosParaSalvar { RadarDailyLimit = limite });
        Assert.True(erros.ContainsKey("radarDailyLimit"));
        Assert.Contains("10", erros["radarDailyLimit"]);
        Assert.Contains("100", erros["radarDailyLimit"]);
    }

    [Fact]
    public void Campo_nulo_nao_e_validado_porque_significa_nao_mexer()
    {
        // A aba Radar salva só os campos dela; o resto chega nulo e não pode virar erro.
        var erros = SettingsFaixas.Validar(new ParametrosParaSalvar());
        Assert.Empty(erros);
    }

    [Fact]
    public void Janela_do_cliente_com_fim_antes_do_inicio_e_recusada()
    {
        var erros = SettingsFaixas.Validar(new ParametrosParaSalvar { SendWindowStart = "20:00", SendWindowEnd = "08:00" });
        Assert.True(erros.ContainsKey("sendWindowEnd"));
    }

    [Fact]
    public void Janela_reativa_nao_pode_terminar_antes_da_normal()
    {
        var erros = SettingsFaixas.Validar(new ParametrosParaSalvar { SendWindowEnd = "20:00", ReactiveWindowEnd = "19:00" });
        Assert.True(erros.ContainsKey("reactiveWindowEnd"));
    }

    [Fact]
    public void Janela_da_equipe_valida_passa()
    {
        var erros = SettingsFaixas.Validar(new ParametrosParaSalvar { TeamWindowStart = "07:00", TeamWindowEnd = "21:00" });
        Assert.Empty(erros);
    }

    [Theory]
    [InlineData("25:00")]
    [InlineData("oito horas")]
    [InlineData("8")]
    public void Hora_mal_escrita_e_recusada(string valor)
    {
        var erros = SettingsFaixas.Validar(new ParametrosParaSalvar { RadarBatchHour = valor });
        Assert.True(erros.ContainsKey("radarBatchHour"));
    }

    [Theory]
    [InlineData("Receptionist")]
    [InlineData("Sales")]
    [InlineData("sales")]
    public void Fila_do_radar_aceita_recepcao_e_comercial(string papel)
    {
        var erros = SettingsFaixas.Validar(new ParametrosParaSalvar { RadarDefaultQueueRole = papel });
        Assert.Empty(erros);
    }

    [Theory]
    [InlineData("Mechanic")]
    [InlineData("Owner")]
    [InlineData("Faxineiro")]
    public void Fila_do_radar_recusa_qualquer_outro_papel(string papel)
    {
        var erros = SettingsFaixas.Validar(new ParametrosParaSalvar { RadarDefaultQueueRole = papel });
        Assert.True(erros.ContainsKey("radarDefaultQueueRole"));
    }

    [Fact]
    public void Link_de_avaliacao_sem_https_e_recusado()
    {
        var erros = SettingsFaixas.Validar(new ParametrosParaSalvar { GoogleReviewUrl = "http://g.page/oficina" });
        Assert.True(erros.ContainsKey("googleReviewUrl"));
    }

    [Fact]
    public void Link_de_avaliacao_para_rede_interna_e_bloqueado()
    {
        // A URL vai para a mensagem do cliente, mas o backend também a valida: nada de SSRF.
        var erros = SettingsFaixas.Validar(new ParametrosParaSalvar { GoogleReviewUrl = "https://192.168.0.10/review" });
        Assert.True(erros.ContainsKey("googleReviewUrl"));
    }

    [Fact]
    public void Link_de_avaliacao_https_passa()
    {
        var erros = SettingsFaixas.Validar(new ParametrosParaSalvar { GoogleReviewUrl = "https://g.page/r/oficina-mare/review" });
        Assert.Empty(erros);
    }

    [Fact]
    public void Desconto_acima_de_cem_por_cento_e_recusado()
    {
        var erros = SettingsFaixas.Validar(new ParametrosParaSalvar { MaxDiscountPercentWithoutApproval = 120m });
        Assert.True(erros.ContainsKey("maxDiscountPercentWithoutApproval"));
    }

    [Fact]
    public void Hora_do_resumo_fora_de_zero_a_vinte_e_tres_e_recusada()
    {
        var erros = SettingsFaixas.Validar(new ParametrosParaSalvar { DailySummaryHour = 24 });
        Assert.True(erros.ContainsKey("dailySummaryHour"));
    }

    [Fact]
    public void Hora_vai_e_volta_no_mesmo_formato_hh_mm()
    {
        // Ida e volta precisam bater: se o GET devolvesse "08:00:00" e o front mandasse "08:00",
        // "salvar sem mexer em nada" geraria diferença e sujaria a auditoria.
        var hora = SettingsFaixas.LerHora("08:00");
        Assert.NotNull(hora);
        Assert.Equal("08:00", SettingsFaixas.Escrever(hora!.Value));
        Assert.Equal("08:00", SettingsFaixas.Escrever(SettingsFaixas.LerHora("08:00:00")!.Value));
    }

    [Fact]
    public void Toda_faixa_tem_rotulo_em_portugues_para_a_mensagem_de_erro()
    {
        Assert.NotEmpty(SettingsFaixas.Inteiros);
        Assert.All(SettingsFaixas.Inteiros, par =>
        {
            Assert.False(string.IsNullOrWhiteSpace(par.Value.Rotulo));
            Assert.True(par.Value.Min <= par.Value.Max);
        });
        Assert.All(SettingsFaixas.Decimais, par => Assert.False(string.IsNullOrWhiteSpace(par.Value.Rotulo)));
    }
}
