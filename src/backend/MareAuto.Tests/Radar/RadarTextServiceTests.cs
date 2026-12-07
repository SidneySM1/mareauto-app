using System.Text.Json;
using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;
using MareAuto.Infrastructure.Services.Radar;

namespace MareAuto.Tests.Radar;

/// <summary>
/// Validação da resposta da IA e o fallback determinístico (IA.md §2 e §10).
///
/// Cada regra aqui é uma mensagem que NÃO pode chegar ao cliente: link (cheira a golpe e derruba a
/// reputação do número), preço fechado sem o carro na rampa, enxurrada de emoji, texto longo que
/// ninguém lê, nome do cliente ausente. Quando qualquer uma falha, o texto vira o do fallback — a
/// fila continua cheia (RAD-02), e é isso que o último teste prova para os 23 códigos de sinal.
/// </summary>
public class RadarTextServiceTests
{
    private static readonly DateOnly Hoje = new(2026, 12, 7);

    [Fact]
    public void Mensagem_boa_passa_na_validacao()
    {
        var mensagem = "Oi Sidney, aqui é da Maré Auto. O óleo do seu Civic 2008 está no prazo de troca. Quer agendar?";
        Assert.True(RadarTextService.MensagemValida(mensagem, "Sidney", out _));
    }

    [Theory]
    [InlineData("Oi Sidney, veja em http://maré.com/promo", "url")]
    [InlineData("Oi Sidney, acesse www.oficina.com", "url")]
    [InlineData("Oi Sidney, agende em oficina.com.br hoje", "url")]
    [InlineData("Oi Sidney, a troca sai por R$ 189,90", "preco")]
    [InlineData("Oi Sidney, fica em 189,90 no total", "preco")]
    [InlineData("Oi Sidney, são 200 reais na troca", "preco")]
    [InlineData("Oi Sidney 🎉🚗🔧 vamos trocar o óleo?", "emoji")]
    [InlineData("Oi cliente, seu carro precisa de óleo", "sem_nome")]
    public void Mensagem_invalida_e_recusada_com_o_motivo(string mensagem, string motivoEsperado)
    {
        Assert.False(RadarTextService.MensagemValida(mensagem, "Sidney", out var motivo));
        Assert.Equal(motivoEsperado, motivo);
    }

    [Fact]
    public void Mensagem_longa_e_recusada()
    {
        var longa = "Oi Sidney, " + new string('a', RadarSuggestion.TamanhoMessagePreview);
        Assert.False(RadarTextService.MensagemValida(longa, "Sidney", out var motivo));
        Assert.Equal("comprimento", motivo);
    }

    [Fact]
    public void Um_emoji_e_permitido_e_acento_nao_conta_como_emoji()
    {
        Assert.True(RadarTextService.MensagemValida(
            "Oi Sidney, tudo certo com a revisão do Civic? Dá uma passada aqui 🙂", "Sidney", out _));

        Assert.Equal(0, RadarTextService.ContarEmojis("Atenção à manutenção preventiva: óleo, correia e coração."));
    }

    [Fact]
    public void Emoji_com_modificador_de_tom_de_pele_conta_como_um() =>
        Assert.Equal(1, RadarTextService.ContarEmojis("Valeu 👍🏽"));

    [Fact]
    public void Resposta_da_ia_valida_substitui_o_fallback()
    {
        var candidato = Candidato();
        var fallback = RadarTextService.Fallback(candidato, "Maré Auto");
        var servico = candidato.ServicosSugeridos[0].Id;

        var texto = Interpretar(candidato, fallback, $$"""
            {
              "headline": "Civic 2008 de Sidney: hora do óleo",
              "body": "Última troca em 20/11/2025 a 137.800 km. Conferir nível e vazamento.",
              "messagePreview": "Oi Sidney, aqui é da Maré Auto. A última troca de óleo do seu Civic foi há um ano. Quer agendar?",
              "suggestedServiceIds": ["{{servico}}"]
            }
            """);

        Assert.False(texto.Fallback);
        Assert.Equal("Civic 2008 de Sidney: hora do óleo", texto.Headline);
        Assert.Equal([servico], texto.ServicoIds);
    }

    [Fact]
    public void Ids_fora_da_lista_sao_removidos_sem_invalidar_o_texto()
    {
        var candidato = Candidato();
        var fallback = RadarTextService.Fallback(candidato, "Maré Auto");
        var permitido = candidato.ServicosSugeridos[0].Id;
        var intruso = Guid.CreateVersion7();

        var texto = Interpretar(candidato, fallback, $$"""
            {
              "headline": "Civic 2008 de Sidney: hora do óleo",
              "body": "Troca vencida.",
              "messagePreview": "Oi Sidney, aqui é da Maré Auto. O óleo do seu Civic está no prazo. Quer agendar?",
              "suggestedServiceIds": ["{{intruso}}", "{{permitido}}"]
            }
            """);

        Assert.False(texto.Fallback);
        Assert.Equal([permitido], texto.ServicoIds);
    }

    [Theory]
    [InlineData("{\"headline\":\"\",\"body\":\"x\",\"messagePreview\":\"Oi Sidney, tudo bem?\",\"suggestedServiceIds\":[]}")]
    [InlineData("{\"body\":\"x\",\"messagePreview\":\"Oi Sidney, tudo bem?\",\"suggestedServiceIds\":[]}")]
    [InlineData("{\"headline\":\"Civic 2008 de Sidney: hora do óleo\",\"body\":\"x\",\"messagePreview\":\"Oi Sidney, veja http://x.com\",\"suggestedServiceIds\":[]}")]
    [InlineData("{\"headline\":\"Civic 2008 de Sidney: hora do óleo\",\"body\":\"x\",\"messagePreview\":\"Oi Sidney, sai por R$ 190\",\"suggestedServiceIds\":[]}")]
    public void Resposta_fora_do_contrato_cai_no_fallback(string json)
    {
        var candidato = Candidato();
        var fallback = RadarTextService.Fallback(candidato, "Maré Auto");

        var texto = Interpretar(candidato, fallback, json);

        Assert.True(texto.Fallback);
        Assert.Equal(fallback.MessagePreview, texto.MessagePreview);
    }

    [Fact]
    public void Headline_longa_demais_cai_no_fallback()
    {
        var candidato = Candidato();
        var fallback = RadarTextService.Fallback(candidato, "Maré Auto");
        var headline = new string('x', RadarTextService.TamanhoDaHeadline + 5);

        var texto = Interpretar(candidato, fallback,
            $"{{\"headline\":\"{headline}\",\"body\":\"x\",\"messagePreview\":\"Oi Sidney, tudo bem?\",\"suggestedServiceIds\":[]}}");

        Assert.True(texto.Fallback);
    }

    [Fact]
    public void Km_estimado_forca_cerca_de_no_corpo_mesmo_se_a_ia_esquecer()
    {
        var candidato = Candidato(kmEstimado: true);
        var fallback = RadarTextService.Fallback(candidato, "Maré Auto");

        var texto = Interpretar(candidato, fallback, """
            {
              "headline": "Civic 2008 de Sidney: hora do óleo",
              "body": "Troca vencida a 148.200 km.",
              "messagePreview": "Oi Sidney, aqui é da Maré Auto. O óleo do seu Civic está no prazo. Quer agendar?",
              "suggestedServiceIds": []
            }
            """);

        Assert.False(texto.Fallback);
        Assert.Contains("cerca de", texto.Body);
    }

    // ───────────────────────── Fallback ─────────────────────────

    [Fact]
    public void Fallback_gera_texto_valido_para_todos_os_23_codigos_de_sinal()
    {
        foreach (var codigo in RadarSignalCodes.Todos)
        {
            var candidato = Candidato(codigo);
            var texto = RadarTextService.Fallback(candidato, "Maré Auto");

            Assert.True(texto.Fallback);
            Assert.False(string.IsNullOrWhiteSpace(texto.Headline), $"{codigo}: headline vazia");
            Assert.False(string.IsNullOrWhiteSpace(texto.Body), $"{codigo}: body vazio");
            Assert.True(texto.Headline.Length <= RadarSuggestion.TamanhoHeadline, $"{codigo}: headline longa");

            Assert.True(RadarTextService.MensagemValida(texto.MessagePreview, "Sidney", out var motivo),
                $"{codigo}: mensagem de fallback inválida ({motivo}) → {texto.MessagePreview}");
        }
    }

    [Fact]
    public void Fallback_cita_o_veiculo_e_o_primeiro_nome_na_headline()
    {
        var texto = RadarTextService.Fallback(Candidato(), "Maré Auto");

        Assert.Contains("Civic 2008", texto.Headline);
        Assert.Contains("Sidney", texto.Headline);
    }

    [Fact]
    public void Fallback_nao_leva_o_rodape_de_optout_no_texto()
    {
        // O rodapé é anexado pelo template no envio, com o token do cliente: se viesse aqui, a
        // pessoa poderia apagá-lo na prévia e a mensagem sairia sem saída.
        var texto = RadarTextService.Fallback(Candidato(), "Maré Auto");

        Assert.DoesNotContain("optout", texto.MessagePreview, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("http", texto.MessagePreview, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Fallback_usa_os_servicos_das_regras_como_sugestao()
    {
        var candidato = Candidato();
        var texto = RadarTextService.Fallback(candidato, "Maré Auto");

        Assert.Equal(candidato.ServicosSugeridos.Select(s => s.Id), texto.ServicoIds);
    }

    // ───────────────────────── Apoio ─────────────────────────

    private static RadarTexto Interpretar(RadarCandidato candidato, RadarTexto fallback, string json)
    {
        var servico = new RadarTextService(
            new RadarBanco.KyLlmFake(),
            new RadarFactsBuilder(),
            new IntegracoesDeTeste(),
            Microsoft.Extensions.Logging.Abstractions.NullLogger<RadarTextService>.Instance);

        var resultado = new MareAuto.Domain.Abstractions.KyLlmResult(
            true, JsonDocument.Parse(json), null, 100, 50, 300, false);

        return servico.Interpretar(resultado, candidato, "Maré Auto", fallback);
    }

    private static RadarCandidato Candidato(string codigo = RadarSignalCodes.OilOverdue, bool kmEstimado = false)
    {
        var tipoId = Guid.CreateVersion7();

        var veiculo = new Vehicle
        {
            Id = Guid.CreateVersion7(),
            CustomerId = Guid.CreateVersion7(),
            Brand = "Honda",
            Model = "Civic Sed. LXL 1.8 Flex",
            ModelFamily = "Civic",
            ModelYear = 2008,
            CurrentMileage = 146_900,
            Plate = "ABC1D23",
            PlateFormat = PlateFormat.Mercosul,
            Status = VehicleStatus.Active,
        };

        var cliente = new Customer
        {
            Id = veiculo.CustomerId,
            Name = "Sidney Mota",
            Phone = "5585988887777",
            PhoneIsWhatsApp = true,
            WhatsAppMarketingAllowed = true,
            IsActive = true,
        };

        var plano = new RadarPlanoDoVeiculo(Guid.CreateVersion7(), tipoId, MaintenanceTypeCodes.OilChange,
            "Troca de óleo e filtro", MaintenanceCriticality.Engine, PlanStatus.Overdue,
            Hoje.AddMonths(-13), 137_800, 147_800, Hoje.AddMonths(-1), 10_000, 12);

        var ctx = new RadarVeiculoContexto(veiculo, cliente, Hoje, 148_200, kmEstimado,
            [plano], [], [], [], [], [], Hoje.AddMonths(-9), null, false, true, 0,
            new HashSet<string>(StringComparer.Ordinal), new TenantSettings());

        var sinal = new RadarSignal(codigo, RadarSignalCodes.Faixa(codigo), RotuloDe(codigo),
            "137.800 km em 20/11/2025", nameof(MaintenancePlan), plano.PlanoId, Hoje.AddMonths(-13), tipoId,
            "Troca de óleo e filtro");

        var servico = new RadarServicoSugerido(Guid.CreateVersion7(), "Troca de óleo e filtro", 189.9m, tipoId);
        var pontuacao = new RadarPontuacao(350, sinal.Priority, 300, 0, 30, 10, 0, 10, 0, null, []);

        return new RadarCandidato(ctx, [sinal], pontuacao, [servico]);
    }

    /// <summary>Rótulo curto plausível por código — o fallback escreve a frase a partir dele.</summary>
    private static string RotuloDe(string codigo) => codigo switch
    {
        RadarSignalCodes.OilOverdue => "Último óleo há 13 meses",
        RadarSignalCodes.NoRecordHighKm => "Sem registro de correia de acessórios",
        RadarSignalCodes.Seasonal => "Palhetas antes das chuvas",
        RadarSignalCodes.WarrantyExpiring => "Garantia vence em 12 dias",
        RadarSignalCodes.CustomerReactivation => "Sem visita há 14 meses",
        RadarSignalCodes.MileageStale => "Km sem atualizar há 8 meses",
        RadarSignalCodes.ReviewRequest => "Deu nota 10 e não avaliou",
        RadarSignalCodes.RelationshipTouch => "Sem contato há 9 meses",
        _ => "Item para revisar",
    };

    /// <summary>Leitor de integração mínimo (o serviço só o usa para descobrir o nome do modelo).</summary>
    private sealed class IntegracoesDeTeste : MareAuto.Domain.Abstractions.IIntegrationSettingsReader
    {
        public Task<MareAuto.Domain.Abstractions.IntegrationSnapshot<TConfig, TSecrets>?> GetAsync<TConfig, TSecrets>(
            Guid tenantId, string provider, CancellationToken ct)
            where TConfig : class, new()
            where TSecrets : class, new() =>
            Task.FromResult<MareAuto.Domain.Abstractions.IntegrationSnapshot<TConfig, TSecrets>?>(null);

        public bool IsConfigured(Guid tenantId, string provider) => false;

        public void Invalidate(Guid tenantId, string provider) { }
    }
}
