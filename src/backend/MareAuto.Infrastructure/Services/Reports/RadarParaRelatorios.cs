using MareAuto.Infrastructure.Data;
using Microsoft.Extensions.Logging;

namespace MareAuto.Infrastructure.Services.Reports;

/// <summary>Contadores do cartão do Radar no Início (TELAS §3.2: "12 sugestões novas · 3 matches hoje").</summary>
/// <param name="Disponivel">
/// Falso quando o módulo <c>radar</c> não está na árvore ou a tabela ainda não existe. O cartão
/// então aparece com "ligue o Radar para ver" — NUNCA com zero, que seria mentira: zero sugestão é
/// uma informação (o Radar rodou e não achou nada), e "não sei" é outra.
/// </param>
public sealed record TeaserDoRadar(bool Disponivel, int NovasHoje, int MatchesHoje, int NaFila)
{
    public static readonly TeaserDoRadar Indisponivel = new(false, 0, 0, 0);
}

/// <summary>
/// Funil do Radar (API §20 <c>/api/relatorios/radar</c>; TELAS §3.24): geradas → exibidas → match →
/// respondidas → agendadas → entregues → receita.
/// </summary>
/// <param name="PorUsuario">Matches por quem decidiu — é o ranking do Comercial.</param>
public sealed record FunilDoRadar(
    bool Disponivel,
    int Geradas,
    int Exibidas,
    int Matches,
    int Respondidas,
    int Agendadas,
    int Entregues,
    decimal Receita,
    IReadOnlyList<MatchesPorUsuario> PorUsuario)
{
    public static readonly FunilDoRadar Indisponivel = new(false, 0, 0, 0, 0, 0, 0, 0m, []);

    /// <summary>Quantos por cento das geradas viraram match (0 quando não houve geração).</summary>
    public decimal TaxaDeMatch => Geradas == 0 ? 0m : Math.Round(Matches * 100m / Geradas, 1);

    /// <summary>Quantos por cento dos matches terminaram em carro entregue.</summary>
    public decimal TaxaDeConversao => Matches == 0 ? 0m : Math.Round(Entregues * 100m / Matches, 1);
}

public sealed record MatchesPorUsuario(Guid UsuarioId, string Nome, int Matches, int Entregues, decimal Receita);

/// <summary>Ids das OS que nasceram de um match, para o lado tipado do funil somar.</summary>
public sealed record MatchesDoRadar(bool Disponivel, int Geradas, int Exibidas, IReadOnlyList<(Guid OsId, Guid? DecididoPor)> Matches)
{
    public static readonly MatchesDoRadar Indisponivel = new(false, 0, 0, []);
}

/// <summary>
/// Leitura de <c>radar_suggestions</c> (DOMINIO §2.13) pelo módulo <c>relatorios</c>, codificada
/// contra o DOCUMENTO e não contra a classe — o módulo <c>radar</c> está sendo escrito em paralelo
/// e pode não existir quando isto rodar (ver <see cref="LeitorDeTabelaOpcional"/>).
///
/// Divisão de trabalho deliberada: aqui só sai o que SÓ a tabela do Radar sabe (quantas foram
/// geradas, exibidas, quais viraram match e por quem). O resto do funil — respondeu, agendou,
/// entregou, quanto rendeu — é somado em LINQ tipado sobre <c>service_orders</c>, que existe e é
/// do módulo <c>os</c>. Assim o SQL solto fica no menor pedaço possível.
/// </summary>
public sealed class RadarParaRelatorios
{
    /// <summary>Nome da entidade do módulo <c>radar</c> (DOMINIO §2.13).</summary>
    public const string Entidade = "RadarSuggestion";

    private const string StatusMatched = "Matched";
    private const string StatusQueued = "Queued";

    private readonly LeitorDeTabelaOpcional _leitor;

    public RadarParaRelatorios(AppDbContext db, ILogger<RadarParaRelatorios> log) =>
        _leitor = new LeitorDeTabelaOpcional(db, log);

    /// <summary>O módulo está na árvore? (O Início usa para escolher entre cartão e convite.)</summary>
    public bool Disponivel => _leitor.Existe(Entidade);

    /// <summary>Contadores do dia local da oficina (janela já convertida para UTC por quem chama).</summary>
    public async Task<TeaserDoRadar> TeaserAsync(Guid tenantId, DateTime inicioDoDiaUtc, DateTime fimDoDiaUtc, CancellationToken ct)
    {
        var tabela = _leitor.Resolver(Entidade);
        if (tabela is null) return TeaserDoRadar.Indisponivel;

        var novas = 0;
        var matches = 0;
        var fila = 0;

        // Uma consulta só, com três somas condicionais: o Início tem orçamento de milissegundos e
        // três SELECTs na mesma tabela seriam três idas ao banco por carregamento de tela.
        var sql = $"""
            SELECT
              SUM(CASE WHEN {tabela.Coluna("GeneratedAt")} >= @inicio AND {tabela.Coluna("GeneratedAt")} < @fim THEN 1 ELSE 0 END),
              SUM(CASE WHEN {tabela.Coluna("Status")} = @matched AND {tabela.Coluna("DecidedAt")} >= @inicio AND {tabela.Coluna("DecidedAt")} < @fim THEN 1 ELSE 0 END),
              SUM(CASE WHEN {tabela.Coluna("Status")} = @queued THEN 1 ELSE 0 END)
            FROM {tabela.NomeSql}
            WHERE {tabela.Coluna("TenantId")} = @tenant
            """;

        var ok = await _leitor.LerAsync(sql,
            cmd =>
            {
                LeitorDeTabelaOpcional.Parametro(cmd, "@tenant", tenantId);
                LeitorDeTabelaOpcional.Parametro(cmd, "@inicio", inicioDoDiaUtc);
                LeitorDeTabelaOpcional.Parametro(cmd, "@fim", fimDoDiaUtc);
                LeitorDeTabelaOpcional.Parametro(cmd, "@matched", StatusMatched);
                LeitorDeTabelaOpcional.Parametro(cmd, "@queued", StatusQueued);
            },
            leitor =>
            {
                novas = LeitorDeTabelaOpcional.Inteiro(leitor, 0);
                matches = LeitorDeTabelaOpcional.Inteiro(leitor, 1);
                fila = LeitorDeTabelaOpcional.Inteiro(leitor, 2);
            },
            "radar", ct);

        return ok ? new TeaserDoRadar(true, novas, matches, fila) : TeaserDoRadar.Indisponivel;
    }

    /// <summary>
    /// Topo do funil no período + as OS que saíram de match. <c>Geradas</c> conta por
    /// <c>GeneratedAt</c>; <c>Exibidas</c>, as que alguém realmente viu (<c>ShownCount &gt; 0</c>).
    /// </summary>
    public async Task<MatchesDoRadar> MatchesAsync(Guid tenantId, PeriodoDeRelatorio periodo, CancellationToken ct)
    {
        var tabela = _leitor.Resolver(Entidade);
        if (tabela is null) return MatchesDoRadar.Indisponivel;

        var geradas = 0;
        var exibidas = 0;

        var sqlTopo = $"""
            SELECT COUNT(*), SUM(CASE WHEN {tabela.Coluna("ShownCount")} > 0 THEN 1 ELSE 0 END)
            FROM {tabela.NomeSql}
            WHERE {tabela.Coluna("TenantId")} = @tenant
              AND {tabela.Coluna("GeneratedAt")} >= @inicio AND {tabela.Coluna("GeneratedAt")} < @fim
            """;

        var ok = await _leitor.LerAsync(sqlTopo,
            cmd => Janela(cmd, tenantId, periodo),
            leitor =>
            {
                geradas = LeitorDeTabelaOpcional.Inteiro(leitor, 0);
                exibidas = LeitorDeTabelaOpcional.Inteiro(leitor, 1);
            },
            "radar", ct);

        if (!ok) return MatchesDoRadar.Indisponivel;

        // Matches COM OS: é por `service_order_id` que o funil continua do outro lado (quem
        // respondeu, agendou, entregou). Match sem OS não existe no fluxo (o match cria a OS em
        // Contato), mas a condição está aqui para não trazer linha que o LINQ depois ignoraria.
        var matches = new List<(Guid, Guid?)>();
        var sqlMatches = $"""
            SELECT {tabela.Coluna("ServiceOrderId")}, {tabela.Coluna("DecidedById")}
            FROM {tabela.NomeSql}
            WHERE {tabela.Coluna("TenantId")} = @tenant
              AND {tabela.Coluna("Status")} = @matched
              AND {tabela.Coluna("ServiceOrderId")} IS NOT NULL
              AND {tabela.Coluna("DecidedAt")} >= @inicio AND {tabela.Coluna("DecidedAt")} < @fim
            """;

        await _leitor.LerAsync(sqlMatches,
            cmd =>
            {
                Janela(cmd, tenantId, periodo);
                LeitorDeTabelaOpcional.Parametro(cmd, "@matched", StatusMatched);
            },
            leitor => matches.Add((leitor.GetGuid(0), leitor.IsDBNull(1) ? null : leitor.GetGuid(1))),
            "radar", ct);

        return new MatchesDoRadar(true, geradas, exibidas, matches);
    }

    private static void Janela(System.Data.Common.DbCommand cmd, Guid tenantId, PeriodoDeRelatorio periodo)
    {
        LeitorDeTabelaOpcional.Parametro(cmd, "@tenant", tenantId);
        LeitorDeTabelaOpcional.Parametro(cmd, "@inicio", periodo.InicioUtc);
        LeitorDeTabelaOpcional.Parametro(cmd, "@fim", periodo.FimUtc);
    }
}
