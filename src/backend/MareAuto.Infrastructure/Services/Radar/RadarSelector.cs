using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;

namespace MareAuto.Infrastructure.Services.Radar;

/// <summary>
/// A seleção de DOMINIO §5.4: quem entra no lote de hoje, dentro do <c>RadarDailyLimit</c>.
///
/// <list type="number">
///   <item><b>Crítica entra inteira</b>, até o limite. Freio vencido não concorre em sorteio.</item>
///   <item><b>O resto é amostragem ponderada por <c>score^1.5</c></b>, não "os N maiores". Pegar
///   sempre o topo faria o deck mostrar o mesmo carro todo dia até alguém decidir, e deixaria o
///   meio da lista invisível para sempre. O expoente 1,5 mantém a vantagem do score alto sem
///   zerar a chance do médio.</item>
///   <item><b>Um veículo por cliente</b> (exclusão 7 de §5.1): fica o de maior score. Duas
///   mensagens no mesmo dia para a mesma pessoa é o jeito mais rápido de virar spam.</item>
/// </list>
///
/// Determinístico: o sorteio usa a semente <c>BatchId + VehicleId</c> do próprio candidato
/// (<see cref="RadarScorer.Semente"/>), então o mesmo lote seleciona o mesmo conjunto se for
/// recalculado — e o teste de seleção não é um teste de sorte.
/// </summary>
public sealed class RadarSelector
{
    /// <summary>Expoente do peso da amostragem (DOMINIO §5.4).</summary>
    public const double Expoente = 1.5;

    /// <summary>
    /// Escolhe até <paramref name="limite"/> candidatos. <paramref name="batchId"/> é a semente do
    /// sorteio (o mesmo lote escolhe o mesmo conjunto).
    /// </summary>
    public IReadOnlyList<RadarCandidato> Selecionar(IReadOnlyList<RadarCandidato> candidatos, int limite, Guid batchId)
    {
        if (limite <= 0 || candidatos.Count == 0) return [];

        var unicos = UmPorCliente(candidatos);

        var criticas = unicos
            .Where(c => c.Pontuacao.Faixa == RadarPriority.Critical)
            .OrderByDescending(c => c.Pontuacao.Total)
            .Take(limite)
            .ToList();

        var vagas = limite - criticas.Count;
        if (vagas <= 0) return criticas;

        var restantes = unicos
            .Where(c => c.Pontuacao.Faixa != RadarPriority.Critical)
            .ToList();

        var sorteadas = AmostrarPonderado(restantes, vagas, batchId);

        return [.. criticas, .. sorteadas];
    }

    /// <summary>Exclusão 7 de §5.1: um veículo por cliente no lote, o de maior score.</summary>
    public static IReadOnlyList<RadarCandidato> UmPorCliente(IReadOnlyList<RadarCandidato> candidatos) =>
        candidatos
            .GroupBy(c => c.Contexto.Cliente.Id)
            .Select(g => g
                .OrderByDescending(c => c.Pontuacao.Total)
                // Empate resolvido pelo id do veículo: estável entre execuções.
                .ThenBy(c => c.Contexto.Veiculo.Id)
                .First())
            .ToList();

    /// <summary>
    /// Amostragem aleatória ponderada SEM reposição (algoritmo da chave exponencial de
    /// Efraimidis–Spirakis): cada item recebe <c>chave = u^(1/peso)</c> com <c>u</c> em (0,1] e
    /// ficam os de maior chave. Uma passada, sem laço de remoção, e dá o mesmo resultado que
    /// sortear um a um com probabilidade proporcional ao peso.
    /// </summary>
    public static IReadOnlyList<RadarCandidato> AmostrarPonderado(IReadOnlyList<RadarCandidato> candidatos,
        int quantidade, Guid batchId)
    {
        if (quantidade <= 0 || candidatos.Count == 0) return [];
        if (candidatos.Count <= quantidade)
            return candidatos.OrderByDescending(c => c.Pontuacao.Total).ToList();

        return candidatos
            .Select(c => new { Candidato = c, Chave = Chave(c, batchId) })
            .OrderByDescending(x => x.Chave)
            .Take(quantidade)
            .Select(x => x.Candidato)
            .ToList();
    }

    private static double Chave(RadarCandidato candidato, Guid batchId)
    {
        var peso = Math.Pow(Math.Max(candidato.Pontuacao.Total, 1), Expoente);
        var u = Uniforme(batchId, candidato.Contexto.Veiculo.Id);
        return Math.Pow(u, 1.0 / peso);
    }

    /// <summary>Uniforme em (0,1] derivado da semente estável do candidato.</summary>
    public static double Uniforme(Guid batchId, Guid vehicleId)
    {
        // 53 bits é a mantissa do double: usa tudo e nunca devolve 0 (u=0 zeraria a chave e o item
        // nunca seria escolhido, nem com peso altíssimo).
        var bits = RadarScorer.Semente(batchId, vehicleId) >> 11;
        return (bits + 1) / 9007199254740993.0;
    }
}

/// <summary>
/// Um veículo elegível, já avaliado e pontuado, à espera da seleção. Carrega o contexto inteiro
/// porque quem vence o sorteio ainda precisa gerar texto (que usa os fatos) e virar
/// <c>RadarSuggestion</c>.
/// </summary>
/// <param name="Contexto">Dados do veículo que as regras usaram.</param>
/// <param name="Sinais">Sinais detectados (≥ 1, senão o veículo não seria candidato).</param>
/// <param name="Pontuacao">Pontuação aberta de §5.3.</param>
/// <param name="ServicosSugeridos">Serviços do catálogo ligados aos tipos dos sinais.</param>
public sealed record RadarCandidato(
    RadarVeiculoContexto Contexto,
    IReadOnlyList<RadarSignal> Sinais,
    RadarPontuacao Pontuacao,
    IReadOnlyList<RadarServicoSugerido> ServicosSugeridos);

/// <summary>Serviço do catálogo que a sugestão propõe (nome e preço aparecem no cartão e no Match).</summary>
public sealed record RadarServicoSugerido(Guid Id, string Nome, decimal Preco, Guid? TipoDeManutencaoId);
