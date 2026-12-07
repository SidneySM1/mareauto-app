using MareAuto.Infrastructure.Data;
using Microsoft.Extensions.Logging;

namespace MareAuto.Infrastructure.Services.Reports;

/// <summary>Última saída e giro de uma peça, do módulo <c>estoque</c> (quando ele existir).</summary>
public sealed record GiroDePeca(Guid PecaId, DateTime? UltimaSaida, decimal QuantidadeSaida);

/// <summary>
/// O que o relatório de estoque consegue dizer, e com que confiança.
/// </summary>
/// <param name="MovimentosDisponiveis">
/// Falso quando o módulo <c>estoque</c> não está na árvore. "Abaixo do mínimo" continua valendo (a
/// peça e o mínimo são do CATÁLOGO, que sempre existe); "parado há N dias" e "giro" não — e a tela
/// diz isso em vez de mostrar tudo como parado, que é o que um `UltimaSaida = null` pareceria.
/// </param>
public sealed record MovimentosDeEstoque(bool MovimentosDisponiveis, IReadOnlyDictionary<Guid, GiroDePeca> PorPeca)
{
    public static readonly MovimentosDeEstoque Indisponivel = new(false, new Dictionary<Guid, GiroDePeca>());
}

/// <summary>
/// Leitura de <c>stock_movements</c> (DOMINIO §2.16) pelo módulo <c>relatorios</c>. Mesmo contrato
/// do <see cref="RadarParaRelatorios"/>: codificado contra o documento, degradando quando o módulo
/// opcional não está presente (ver <see cref="LeitorDeTabelaOpcional"/>).
///
/// Só precisa de duas coisas da tabela: a última SAÍDA de cada peça (é o que define "parado há N
/// dias" — entrada de compra não é giro) e quanto saiu no período (é o giro). O resto do relatório
/// de estoque sai de <c>parts</c>, que é do catálogo.
/// </summary>
public sealed class EstoqueParaRelatorios
{
    /// <summary>Nome da entidade do módulo <c>estoque</c> (DOMINIO §2.16).</summary>
    public const string Entidade = "StockMovement";

    /// <summary>Tipos que contam como consumo (<c>StockMovementType</c>): reserva não é saída.</summary>
    private const string TipoSaida = "Out";

    private readonly LeitorDeTabelaOpcional _leitor;

    public EstoqueParaRelatorios(AppDbContext db, ILogger<EstoqueParaRelatorios> log) =>
        _leitor = new LeitorDeTabelaOpcional(db, log);

    public bool Disponivel => _leitor.Existe(Entidade);

    /// <summary>
    /// Última saída (de sempre — "parado há 400 dias" precisa olhar além do período) e quantidade
    /// que saiu DENTRO do período, por peça.
    /// </summary>
    public async Task<MovimentosDeEstoque> GiroAsync(Guid tenantId, PeriodoDeRelatorio periodo, CancellationToken ct)
    {
        var tabela = _leitor.Resolver(Entidade);
        if (tabela is null) return MovimentosDeEstoque.Indisponivel;

        var porPeca = new Dictionary<Guid, GiroDePeca>();

        // `ABS` na quantidade: DOMINIO §2.16 diz que o sinal vem do tipo, então uma saída pode estar
        // gravada como -2. Giro é volume, não saldo.
        var sql = $"""
            SELECT {tabela.Coluna("PartId")},
                   MAX({tabela.Coluna("CreatedAt")}),
                   SUM(CASE WHEN {tabela.Coluna("CreatedAt")} >= @inicio AND {tabela.Coluna("CreatedAt")} < @fim
                            THEN ABS({tabela.Coluna("Quantity")}) ELSE 0 END)
            FROM {tabela.NomeSql}
            WHERE {tabela.Coluna("TenantId")} = @tenant AND {tabela.Coluna("Type")} = @saida
            GROUP BY {tabela.Coluna("PartId")}
            """;

        var ok = await _leitor.LerAsync(sql,
            cmd =>
            {
                LeitorDeTabelaOpcional.Parametro(cmd, "@tenant", tenantId);
                LeitorDeTabelaOpcional.Parametro(cmd, "@inicio", periodo.InicioUtc);
                LeitorDeTabelaOpcional.Parametro(cmd, "@fim", periodo.FimUtc);
                LeitorDeTabelaOpcional.Parametro(cmd, "@saida", TipoSaida);
            },
            leitor =>
            {
                var pecaId = leitor.GetGuid(0);
                var ultima = leitor.IsDBNull(1) ? (DateTime?)null : DateTime.SpecifyKind(leitor.GetDateTime(1), DateTimeKind.Utc);
                porPeca[pecaId] = new GiroDePeca(pecaId, ultima, LeitorDeTabelaOpcional.Decimal(leitor, 2));
            },
            "estoque", ct);

        return ok ? new MovimentosDeEstoque(true, porPeca) : MovimentosDeEstoque.Indisponivel;
    }
}
