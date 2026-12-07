using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;

namespace MareAuto.Infrastructure.Services.Radar;

/// <summary>
/// A pontuação de DOMINIO §5.3: <c>base + extras + confiança + ticket − penalidades + aleatório</c>.
/// Determinística — o aleatório tem semente <c>BatchId + VehicleId</c>, então o mesmo lote pontua
/// igual se for recalculado, e o teste não depende de sorte.
///
/// O aleatório não é enfeite: sem ele, a mesma lista de veículos apareceria na mesma ordem todo dia
/// e os de score médio nunca seriam vistos. 0–40 pontos embaralham vizinhos sem nunca passar por
/// cima de uma faixa inteira (o degrau entre faixas é 100).
/// </summary>
public sealed class RadarScorer
{
    public const int BaseCritica = 400;
    public const int BaseAlta = 300;
    public const int BaseMedia = 200;
    public const int BaseBaixa = 100;

    /// <summary>+10 por sinal além do primeiro, até +60.</summary>
    public const int PontosPorSinalExtra = 10;
    public const int MaximoDeExtras = 60;

    /// <summary>+15 com histórico (≥ 2 OS entregues) e +15 com km recente (&lt; 90 dias).</summary>
    public const int PontosDeHistorico = 15;
    public const int PontosDeKmRecente = 15;
    public const int DiasDeKmRecente = 90;

    /// <summary>Ticket: 200–500 → 10; &gt; 500 → 20.</summary>
    public const decimal TicketMedio = 200m;
    public const decimal TicketAlto = 500m;
    public const int PontosDeTicketMedio = 10;
    public const int PontosDeTicketAlto = 20;

    /// <summary>Penalidades de DOMINIO §5.3.</summary>
    public const int PenalidadeNpsBaixo = 20;
    public const int PenalidadeVeiculoVelhoParado = 10;
    public const int PenalidadeMarketingSemResposta = 15;

    /// <summary>NPS ≤ 6 é nota baixa (penaliza e manda para o Comercial).</summary>
    public const int NotaBaixa = 6;
    public const int AnosDeVeiculoVelho = 15;
    public const int AnosSemOs = 2;
    public const int MarketingSemRespostaParaPenalizar = 2;

    /// <summary>Faixa do aleatório estável (0–40).</summary>
    public const int MaximoAleatorio = 40;

    public static int Base(RadarPriority faixa) => faixa switch
    {
        RadarPriority.Critical => BaseCritica,
        RadarPriority.High => BaseAlta,
        RadarPriority.Medium => BaseMedia,
        _ => BaseBaixa,
    };

    /// <summary>Teto do peso do nível do cliente (NIVEIS §1.4), igual ao teto que a régua já grava.</summary>
    public const int MaximoPesoDoNivel = 100;

    /// <summary>
    /// Pontua o veículo já avaliado. <paramref name="precoDosServicos"/> é a soma dos preços dos
    /// serviços que a sugestão propõe (fatia "ticket"); zero quando o catálogo não tem item ligado.
    ///
    /// <para>
    /// <paramref name="pesoDoNivel"/> é o "Peso no Radar" do nível do cliente (NIVEIS §1.4: "sugestão
    /// de cliente de nível alto sobe na fila"), já resolvido pelo melhor-dos-dois na porta
    /// <c>ITierReader</c>. Entra como PARCELA da pontuação, e não como ordenação por fora, por dois
    /// motivos: é a pontuação que decide quem entra no lote (a amostragem de
    /// <c>RadarSelector</c> é ponderada por <c>score^1,5</c>) e é ela que ordena as Críticas na
    /// frente do deck. 0 = o nível não concede peso, e aí a conta é a de hoje, dígito por dígito.
    /// </para>
    /// </summary>
    public RadarPontuacao Pontuar(RadarVeiculoContexto ctx, IReadOnlyList<RadarSignal> sinais,
        decimal precoDosServicos, Guid batchId, int pesoDoNivel = 0)
    {
        var faixa = RadarSignal.MaiorFaixa(sinais);
        var baseDaFaixa = Base(faixa);

        var extras = Math.Min((Math.Max(sinais.Count, 1) - 1) * PontosPorSinalExtra, MaximoDeExtras);

        var confianca = 0;
        if (ctx.OsEntregues.Count >= 2) confianca += PontosDeHistorico;
        if (ctx.Veiculo.MileageUpdatedAt is { } km
            && ctx.Hoje.DayNumber - DateOnly.FromDateTime(km).DayNumber < DiasDeKmRecente)
            confianca += PontosDeKmRecente;

        var ticket = precoDosServicos switch
        {
            > TicketAlto => PontosDeTicketAlto,
            >= TicketMedio => PontosDeTicketMedio,
            _ => 0,
        };

        var penalidades = 0;
        var motivos = new List<string>();

        var npsBaixo = ctx.NotaRecente is { } nota && nota <= NotaBaixa;
        if (npsBaixo)
        {
            penalidades += PenalidadeNpsBaixo;
            motivos.Add($"NPS {ctx.NotaRecente} nos últimos 60 dias");
        }

        if (VeiculoVelhoEParado(ctx))
        {
            penalidades += PenalidadeVeiculoVelhoParado;
            motivos.Add($"veículo com mais de {AnosDeVeiculoVelho} anos e sem OS há mais de {AnosSemOs} anos");
        }

        if (ctx.MarketingSemResposta >= MarketingSemRespostaParaPenalizar)
        {
            penalidades += PenalidadeMarketingSemResposta;
            motivos.Add($"{ctx.MarketingSemResposta} mensagens de marketing sem resposta em 90 dias");
        }

        var aleatorio = Aleatorio(batchId, ctx.Veiculo.Id);
        var nivel = Math.Clamp(pesoDoNivel, 0, MaximoPesoDoNivel);

        var total = baseDaFaixa + extras + confianca + ticket - penalidades + aleatorio + nivel;

        return new RadarPontuacao(
            Math.Max(total, 1),
            faixa,
            baseDaFaixa,
            extras,
            confianca,
            ticket,
            penalidades,
            aleatorio,
            nivel,
            // NPS baixo direciona a sugestão ao Comercial (DOMINIO §5.3): quem já reclamou precisa de
            // conversa, não de oferta na fila da recepção.
            npsBaixo ? UserRole.Sales : null,
            motivos);
    }

    /// <summary>Veículo com mais de 15 anos e sem OS há mais de 2 anos (DOMINIO §5.3).</summary>
    private static bool VeiculoVelhoEParado(RadarVeiculoContexto ctx)
    {
        var ano = ctx.Veiculo.ModelYear ?? ctx.Veiculo.ManufactureYear;
        if (ano is null || ctx.Hoje.Year - ano < AnosDeVeiculoVelho) return false;

        var ultima = ctx.OsEntregues.Count > 0 ? ctx.OsEntregues.Max(o => o.EntregueEm) : (DateOnly?)null;
        return ultima is null || RadarFormato.MesesEntre(ultima.Value, ctx.Hoje) > AnosSemOs * 12;
    }

    /// <summary>
    /// Aleatório 0–40 ESTÁVEL por (lote, veículo). <see cref="HashCode"/> não serve: ele é
    /// randomizado por processo, e a mesma sugestão pontuaria diferente depois de reiniciar a API —
    /// o teste passaria na máquina de quem escreveu e falharia na integração.
    /// </summary>
    public static int Aleatorio(Guid batchId, Guid vehicleId)
    {
        var semente = Semente(batchId, vehicleId);
        return (int)(semente % (MaximoAleatorio + 1));
    }

    /// <summary>FNV-1a de 64 bits sobre os dois Guids — barato, estável e bem distribuído.</summary>
    public static ulong Semente(Guid a, Guid b)
    {
        Span<byte> bytes = stackalloc byte[32];
        a.TryWriteBytes(bytes[..16]);
        b.TryWriteBytes(bytes[16..]);

        var hash = 14695981039346656037UL;
        foreach (var x in bytes)
        {
            hash ^= x;
            hash *= 1099511628211UL;
        }
        return hash;
    }
}

/// <summary>
/// Pontuação aberta (não só o total): a tela de métricas e o teste precisam ver cada parcela, e
/// quem for ajustar o peso de uma delas tem de conseguir ver o efeito sem ler o código todo.
/// </summary>
/// <param name="Total">Pontuação final (mínimo 1 — peso zero quebraria a amostragem ponderada).</param>
/// <param name="Faixa">Maior faixa entre os sinais.</param>
/// <param name="Base">Parcela da faixa.</param>
/// <param name="Extras">+10 por sinal além do primeiro.</param>
/// <param name="Confianca">Histórico e km recente.</param>
/// <param name="Ticket">Valor dos serviços sugeridos.</param>
/// <param name="Penalidades">Soma das penalidades.</param>
/// <param name="Aleatorio">0–40, estável por lote + veículo.</param>
/// <param name="PesoDoNivel">"Peso no Radar" do nível/Cliente+ deste cliente (NIVEIS §1.4); 0 sem nível.</param>
/// <param name="FilaSugerida">Fila recomendada (<c>Sales</c> quando o NPS foi baixo); nulo = a do tenant.</param>
/// <param name="MotivosDePenalidade">Texto das penalidades, para explicar a pontuação.</param>
public sealed record RadarPontuacao(
    int Total,
    RadarPriority Faixa,
    int Base,
    int Extras,
    int Confianca,
    int Ticket,
    int Penalidades,
    int Aleatorio,
    int PesoDoNivel,
    UserRole? FilaSugerida,
    IReadOnlyList<string> MotivosDePenalidade);
