using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;
using MareAuto.Infrastructure.Services.Radar;

namespace MareAuto.Tests.Radar;

/// <summary>
/// Pontuação (DOMINIO §5.3) e seleção (§5.4) — TST-02. Os dois são determinísticos de propósito:
/// mesmo lote, mesma pontuação e mesmo conjunto escolhido. Um teste de amostragem aleatória que
/// depende de sorte é um teste que vai falhar numa sexta-feira à noite sem ninguém saber por quê.
/// </summary>
public class RadarScorerTests
{
    private static readonly DateOnly Hoje = new(2026, 12, 7);
    private readonly RadarScorer _pontuador = new();

    [Theory]
    [InlineData(RadarPriority.Critical, RadarScorer.BaseCritica)]
    [InlineData(RadarPriority.High, RadarScorer.BaseAlta)]
    [InlineData(RadarPriority.Medium, RadarScorer.BaseMedia)]
    [InlineData(RadarPriority.Low, RadarScorer.BaseBaixa)]
    public void Base_segue_a_faixa(RadarPriority faixa, int esperado) =>
        Assert.Equal(esperado, RadarScorer.Base(faixa));

    [Fact]
    public void Sinal_extra_soma_dez_ate_o_teto_de_sessenta()
    {
        var ctx = Contexto();
        var umSinal = _pontuador.Pontuar(ctx, Sinais(1), 0m, Guid.Empty);
        var tresSinais = _pontuador.Pontuar(ctx, Sinais(3), 0m, Guid.Empty);
        var muitos = _pontuador.Pontuar(ctx, Sinais(12), 0m, Guid.Empty);

        Assert.Equal(0, umSinal.Extras);
        Assert.Equal(20, tresSinais.Extras);
        Assert.Equal(RadarScorer.MaximoDeExtras, muitos.Extras);
    }

    [Fact]
    public void Confianca_soma_historico_e_km_recente()
    {
        var completo = _pontuador.Pontuar(Contexto(osEntregues: 2, kmAtualizadoDiasAtras: 10), Sinais(1), 0m, Guid.Empty);
        var semNada = _pontuador.Pontuar(Contexto(osEntregues: 0, kmAtualizadoDiasAtras: 200), Sinais(1), 0m, Guid.Empty);

        Assert.Equal(RadarScorer.PontosDeHistorico + RadarScorer.PontosDeKmRecente, completo.Confianca);
        Assert.Equal(0, semNada.Confianca);
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(199, 0)]
    [InlineData(200, RadarScorer.PontosDeTicketMedio)]
    [InlineData(500, RadarScorer.PontosDeTicketMedio)]
    [InlineData(900, RadarScorer.PontosDeTicketAlto)]
    public void Ticket_segue_as_faixas_de_preco(int preco, int esperado) =>
        Assert.Equal(esperado, _pontuador.Pontuar(Contexto(), Sinais(1), preco, Guid.Empty).Ticket);

    [Fact]
    public void Nps_baixo_penaliza_e_manda_para_o_comercial()
    {
        var pontuacao = _pontuador.Pontuar(Contexto(nps: 4), Sinais(1), 0m, Guid.Empty);

        Assert.Equal(RadarScorer.PenalidadeNpsBaixo, pontuacao.Penalidades);
        Assert.Equal(UserRole.Sales, pontuacao.FilaSugerida);
        Assert.Contains(pontuacao.MotivosDePenalidade, m => m.Contains("NPS"));
    }

    [Fact]
    public void Veiculo_velho_e_parado_penaliza_dez()
    {
        var ctx = Contexto(ano: 2005, ultimaOsMesesAtras: 30, osEntregues: 1, kmAtualizadoDiasAtras: 200);
        var pontuacao = _pontuador.Pontuar(ctx, Sinais(1), 0m, Guid.Empty);

        Assert.Equal(RadarScorer.PenalidadeVeiculoVelhoParado, pontuacao.Penalidades);
    }

    [Fact]
    public void Marketing_sem_resposta_penaliza_quinze()
    {
        var pontuacao = _pontuador.Pontuar(Contexto(marketingSemResposta: 2), Sinais(1), 0m, Guid.Empty);
        Assert.Equal(RadarScorer.PenalidadeMarketingSemResposta, pontuacao.Penalidades);
    }

    [Fact]
    public void Aleatorio_fica_na_faixa_e_e_estavel_por_lote_e_veiculo()
    {
        var lote = Guid.CreateVersion7();
        var veiculo = Guid.CreateVersion7();

        var primeiro = RadarScorer.Aleatorio(lote, veiculo);
        var segundo = RadarScorer.Aleatorio(lote, veiculo);
        var outroLote = RadarScorer.Aleatorio(Guid.CreateVersion7(), veiculo);

        Assert.InRange(primeiro, 0, RadarScorer.MaximoAleatorio);
        Assert.Equal(primeiro, segundo);
        Assert.InRange(outroLote, 0, RadarScorer.MaximoAleatorio);
    }

    [Fact]
    public void Total_nunca_fica_abaixo_de_um_mesmo_com_todas_as_penalidades()
    {
        var ctx = Contexto(ano: 2004, ultimaOsMesesAtras: 40, nps: 2, marketingSemResposta: 5,
            osEntregues: 0, kmAtualizadoDiasAtras: 400);

        var pontuacao = _pontuador.Pontuar(ctx, Sinais(1, RadarPriority.Low), 0m, Guid.Empty);
        Assert.True(pontuacao.Total >= 1);
    }

    [Fact]
    public void Critica_com_tudo_contra_ainda_pontua_mais_que_baixa_com_tudo_a_favor()
    {
        var lote = Guid.Empty;
        var critica = _pontuador.Pontuar(Contexto(nps: 3, marketingSemResposta: 3), Sinais(1, RadarPriority.Critical), 0m, lote);
        var baixa = _pontuador.Pontuar(Contexto(osEntregues: 5, kmAtualizadoDiasAtras: 1), Sinais(6, RadarPriority.Low), 900m, lote);

        Assert.True(critica.Total > baixa.Total,
            $"crítica {critica.Total} deveria vencer baixa {baixa.Total}: a faixa é o que decide, não o enfeite");
    }

    // ───────────────────────── Apoio ─────────────────────────

    private static IReadOnlyList<RadarSignal> Sinais(int quantos, RadarPriority faixa = RadarPriority.High) =>
        Enumerable.Range(0, quantos)
            .Select(i => new RadarSignal($"codigo_{i}", faixa, $"Sinal {i}"))
            .ToList();

    private static RadarVeiculoContexto Contexto(int osEntregues = 2, int kmAtualizadoDiasAtras = 10,
        short? nps = null, int marketingSemResposta = 0, int ano = 2008, int ultimaOsMesesAtras = 3)
    {
        var veiculo = new Vehicle
        {
            Id = Guid.CreateVersion7(),
            CustomerId = Guid.CreateVersion7(),
            Brand = "Honda",
            ModelFamily = "Civic",
            ModelYear = ano,
            CurrentMileage = 146_900,
            MileageUpdatedAt = Hoje.AddDays(-kmAtualizadoDiasAtras).ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc),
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

        var ordens = Enumerable.Range(0, osEntregues)
            .Select(i => new RadarOsEntregue(Guid.CreateVersion7(), 1000 + i,
                Hoje.AddMonths(-(ultimaOsMesesAtras + i)), 140_000))
            .ToList();

        return new RadarVeiculoContexto(veiculo, cliente, Hoje, 148_200, true, [], [], [], [], [], ordens,
            Hoje.AddDays(-20), nps, false, false, marketingSemResposta,
            new HashSet<string>(StringComparer.Ordinal), new TenantSettings());
    }
}

/// <summary>Seleção de DOMINIO §5.4: Crítica inteira, amostragem ponderada no resto, um por cliente.</summary>
public class RadarSelectorTests
{
    private static readonly DateOnly Hoje = new(2026, 12, 7);
    private readonly RadarSelector _seletor = new();

    [Fact]
    public void Criticas_entram_primeiro_e_ocupam_o_topo()
    {
        var lote = Guid.CreateVersion7();
        var candidatos = new List<RadarCandidato>();
        for (var i = 0; i < 8; i++) candidatos.Add(Candidato(RadarPriority.Medium, 220 + i, lote));
        for (var i = 0; i < 3; i++) candidatos.Add(Candidato(RadarPriority.Critical, 410 + i, lote));

        var escolhidos = _seletor.Selecionar(candidatos, 5, lote);

        Assert.Equal(5, escolhidos.Count);
        Assert.Equal(3, escolhidos.Take(3).Count(c => c.Pontuacao.Faixa == RadarPriority.Critical));
    }

    [Fact]
    public void Limite_corta_ate_as_criticas()
    {
        var lote = Guid.CreateVersion7();
        var candidatos = Enumerable.Range(0, 6).Select(i => Candidato(RadarPriority.Critical, 400 + i, lote)).ToList();

        var escolhidos = _seletor.Selecionar(candidatos, 2, lote);

        Assert.Equal(2, escolhidos.Count);
        // Com limite apertado, as de maior score ficam.
        Assert.All(escolhidos, c => Assert.True(c.Pontuacao.Total >= 403));
    }

    [Fact]
    public void Um_veiculo_por_cliente_fica_o_de_maior_score()
    {
        var lote = Guid.CreateVersion7();
        var cliente = Guid.CreateVersion7();
        var fraco = Candidato(RadarPriority.High, 300, lote, cliente);
        var forte = Candidato(RadarPriority.High, 380, lote, cliente);

        var escolhidos = _seletor.Selecionar([fraco, forte], 10, lote);

        var escolhido = Assert.Single(escolhidos);
        Assert.Equal(380, escolhido.Pontuacao.Total);
    }

    [Fact]
    public void Selecao_e_estavel_para_o_mesmo_lote()
    {
        var lote = Guid.CreateVersion7();
        var candidatos = Enumerable.Range(0, 20)
            .Select(i => Candidato(RadarPriority.Medium, 200 + i, lote))
            .ToList();

        var primeira = _seletor.Selecionar(candidatos, 5, lote).Select(c => c.Contexto.Veiculo.Id).ToList();
        var segunda = _seletor.Selecionar(candidatos, 5, lote).Select(c => c.Contexto.Veiculo.Id).ToList();

        Assert.Equal(primeira, segunda);
    }

    [Fact]
    public void Score_alto_e_sorteado_mais_vezes_que_score_baixo()
    {
        // Prova a PONDERAÇÃO sem depender de sorte: 200 lotes diferentes, mesma dupla de candidatos.
        var vitoriasDoForte = 0;
        for (var i = 0; i < 200; i++)
        {
            var lote = Guid.CreateVersion7();
            var forte = Candidato(RadarPriority.High, 390, lote);
            var fraco = Candidato(RadarPriority.Low, 110, lote);
            var escolhido = Assert.Single(_seletor.Selecionar([forte, fraco], 1, lote));
            if (escolhido.Pontuacao.Total == 390) vitoriasDoForte++;
        }

        Assert.True(vitoriasDoForte > 140, $"o score alto ganhou só {vitoriasDoForte} de 200 — a ponderação não está valendo");
    }

    [Fact]
    public void Nenhum_candidato_devolve_lista_vazia() =>
        Assert.Empty(_seletor.Selecionar([], 10, Guid.CreateVersion7()));

    [Fact]
    public void Uniforme_fica_no_intervalo_aberto_em_zero()
    {
        for (var i = 0; i < 50; i++)
        {
            var u = RadarSelector.Uniforme(Guid.CreateVersion7(), Guid.CreateVersion7());
            Assert.True(u > 0 && u <= 1, $"u fora de (0,1]: {u}");
        }
    }

    private static RadarCandidato Candidato(RadarPriority faixa, int score, Guid lote, Guid? clienteId = null)
    {
        var veiculo = new Vehicle
        {
            Id = Guid.CreateVersion7(),
            CustomerId = clienteId ?? Guid.CreateVersion7(),
            Brand = "Honda",
            ModelFamily = "Civic",
            ModelYear = 2008,
            CurrentMileage = 100_000,
            Status = VehicleStatus.Active,
        };

        var cliente = new Customer { Id = veiculo.CustomerId, Name = "Cliente", Phone = "5585988887777", IsActive = true };

        var ctx = new RadarVeiculoContexto(veiculo, cliente, Hoje, 100_000, false, [], [], [], [], [], [],
            null, null, false, false, 0, new HashSet<string>(StringComparer.Ordinal), new TenantSettings());

        var sinais = new List<RadarSignal> { new("codigo", faixa, "Sinal") };
        var pontuacao = new RadarPontuacao(score, faixa, RadarScorer.Base(faixa), 0, 0, 0, 0, 0, 0, null, []);

        return new RadarCandidato(ctx, sinais, pontuacao, []);
    }
}
