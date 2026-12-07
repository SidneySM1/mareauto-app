using System.Text.Json;
using System.Text.Json.Serialization;

namespace MareAuto.Infrastructure.Services.NiveisEquipe;

/// <summary>
/// PORTA SÓ DE LEITURA do nível da equipe (NIVEIS §4, "Acoplamento"). Quem consome os efeitos —
/// <c>orcamento</c> (limite de desconto), <c>financeiro</c> (percentual de comissão) e
/// <c>execucao</c> ("Pronto" sem conferência e sugestão de atribuição) — pergunta por aqui e NUNCA
/// toca em <c>TeamLevel</c> nem em <c>TeamMemberProfile</c>.
///
/// <para>
/// Tudo continua funcionando com o módulo desligado: a implementação
/// <see cref="TeamLevelReaderNeutro"/> responde "sem nível, sem efeito" e é registrada com
/// <c>TryAddScoped</c> por quem consome. Ligar ou desligar <c>TiersEnabled</c> /
/// <c>TeamLevelsEnabled</c> não muda uma linha de código nos consumidores: a implementação real
/// (<see cref="TeamLevelReader"/>) também devolve <see cref="EfeitosDoNivel.Neutro"/> quando a flag
/// está desligada. É de propósito — com níveis desligados, ninguém deve ganhar nem perder nada.
/// </para>
///
/// <para>
/// Leitura, e só. Nenhum método aqui escreve, publica evento ou chama <c>SaveChanges</c>.
/// </para>
/// </summary>
public interface ITeamLevelReader
{
    /// <summary>
    /// <c>false</c> na implementação neutra e quando as flags estão desligadas. Quem consome usa
    /// isto para decidir se MOSTRA o selo e a explicação ("limite de desconto do seu nível"), não
    /// para decidir o efeito — para o efeito basta ler <see cref="EfeitosAsync"/>, que já degrada.
    /// </summary>
    bool Disponivel { get; }

    /// <summary>Nível de uma pessoa; <c>null</c> quando não tem nível ou o módulo está desligado.</summary>
    Task<NivelDaEquipe?> NivelAsync(Guid tenantId, Guid userId, CancellationToken ct);

    /// <summary>
    /// Níveis de várias pessoas de uma vez — para o card do pátio, a timeline da ordem e qualquer
    /// lista. Existe para não haver uma chamada por linha (o mesmo N+1 que API §25 proíbe no selo do
    /// cliente). Quem não tem nível simplesmente não aparece no dicionário.
    /// </summary>
    Task<IReadOnlyDictionary<Guid, NivelDaEquipe>> NiveisAsync(
        Guid tenantId, IReadOnlyCollection<Guid> userIds, CancellationToken ct);

    /// <summary>
    /// Efeitos do nível da pessoa (NIVEIS §3.3), já resolvidos. Nunca devolve <c>null</c>: sem
    /// nível, sem módulo ou com a flag desligada, vem <see cref="EfeitosDoNivel.Neutro"/>, que não
    /// concede nada. Quem chama não precisa checar flag nenhuma.
    /// </summary>
    Task<EfeitosDoNivel> EfeitosAsync(Guid tenantId, Guid userId, CancellationToken ct);

    /// <summary>Efeitos de várias pessoas de uma vez (sugestão de atribuição percorre a equipe inteira).</summary>
    Task<IReadOnlyDictionary<Guid, EfeitosDoNivel>> EfeitosAsync(
        Guid tenantId, IReadOnlyCollection<Guid> userIds, CancellationToken ct);
}

/// <summary>O selo do nível de alguém: o mínimo para desenhar a etiqueta e ordenar.</summary>
/// <param name="Pontos">Pontuação 0–100 do último cálculo (NIVEIS §3.1, <c>Points</c>).</param>
/// <param name="Desde">Desde quando está neste nível.</param>
public sealed record NivelDaEquipe(Guid NivelId, string Nome, string? Cor, int Ordem, int Pontos, DateTime? Desde);

/// <summary>
/// Os efeitos de NIVEIS §3.3, do jeito que o consumidor precisa deles.
///
/// <para>
/// <see cref="ComissaoPercentual"/> <b>soma</b> ao percentual do serviço (não substitui) e só vale
/// com o módulo financeiro ligado — quem decide isso é o <c>financeiro</c>, que já conhece a própria
/// flag; esta porta entrega o número e não finge saber se o financeiro está no ar.
/// </para>
/// </summary>
/// <param name="ComissaoPercentual">Pontos percentuais somados à comissão do serviço; <c>null</c> = sem acréscimo.</param>
/// <param name="LimiteDeDesconto">Desconto máximo (%) que a pessoa pode dar sem aprovação; <c>null</c> = usa o limite geral da oficina.</param>
/// <param name="PodeMarcarProntoSemConferencia">Pode marcar "Pronto" sem a conferência de outra pessoa.</param>
/// <param name="PesoNaAtribuicao">Peso na sugestão de atribuição: maior aparece primeiro. 0 = sem preferência.</param>
public sealed record EfeitosDoNivel(
    decimal? ComissaoPercentual,
    decimal? LimiteDeDesconto,
    bool PodeMarcarProntoSemConferencia,
    int PesoNaAtribuicao)
{
    /// <summary>Nada concedido. É o que vale sem nível, sem módulo ou com a flag desligada.</summary>
    public static readonly EfeitosDoNivel Neutro = new(null, null, false, 0);

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.Never,
    };

    /// <summary>
    /// Lê <c>TeamLevel.EffectsJson</c>. JSON vazio, nulo ou ilegível vira <see cref="Neutro"/> e
    /// NUNCA lança: um efeito gravado torto não pode derrubar o orçamento nem a entrega.
    /// </summary>
    public static EfeitosDoNivel Ler(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return Neutro;
        try
        {
            return JsonSerializer.Deserialize<EfeitosDoNivel>(json, Json) ?? Neutro;
        }
        catch (JsonException)
        {
            return Neutro;
        }
    }

    public static string Gravar(EfeitosDoNivel efeitos) => JsonSerializer.Serialize(efeitos, Json);
}

/// <summary>
/// Implementação NEUTRA de <see cref="ITeamLevelReader"/>: a que vale quando o lado equipe do módulo
/// <c>niveis</c> não está registrado. Registre com <c>TryAddScoped</c> no <c>Add&lt;Modulo&gt;()</c> de
/// quem consome — a real (<see cref="TeamLevelReader"/>), registrada por
/// <c>AddNiveisEquipe()</c> com <c>AddScoped</c>, vence sem precisar remover nada.
///
/// <para>
/// Degrada em SILÊNCIO, e isto é decisão: sem níveis, a oficina não deixa de faturar nem de
/// entregar. Um erro explícito aqui (como a porta da agenda faz para a OS) seria errado — ninguém
/// pediu um nível, o sistema é que foi consultar.
/// </para>
/// </summary>
public sealed class TeamLevelReaderNeutro : ITeamLevelReader
{
    public bool Disponivel => false;

    public Task<NivelDaEquipe?> NivelAsync(Guid tenantId, Guid userId, CancellationToken ct) =>
        Task.FromResult<NivelDaEquipe?>(null);

    public Task<IReadOnlyDictionary<Guid, NivelDaEquipe>> NiveisAsync(
        Guid tenantId, IReadOnlyCollection<Guid> userIds, CancellationToken ct) =>
        Task.FromResult<IReadOnlyDictionary<Guid, NivelDaEquipe>>(new Dictionary<Guid, NivelDaEquipe>());

    public Task<EfeitosDoNivel> EfeitosAsync(Guid tenantId, Guid userId, CancellationToken ct) =>
        Task.FromResult(EfeitosDoNivel.Neutro);

    public Task<IReadOnlyDictionary<Guid, EfeitosDoNivel>> EfeitosAsync(
        Guid tenantId, IReadOnlyCollection<Guid> userIds, CancellationToken ct) =>
        Task.FromResult<IReadOnlyDictionary<Guid, EfeitosDoNivel>>(new Dictionary<Guid, EfeitosDoNivel>());
}
