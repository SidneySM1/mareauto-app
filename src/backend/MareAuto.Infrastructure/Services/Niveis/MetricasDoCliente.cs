using MareAuto.Domain.Enums;
using MareAuto.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace MareAuto.Infrastructure.Services.Niveis;

/// <summary>
/// Um campo do editor de regra (API §25.1 devolve a lista em <c>metricas</c>, e a tela monta o editor
/// a partir dela — sem lista fixa no front, que viraria a segunda verdade na primeira métrica nova).
/// </summary>
/// <param name="Campo">Chave usada em <c>RulesJson</c> (<c>servicos12m</c>).</param>
/// <param name="Rotulo">Como a tela escreve ("Serviços em 12 meses").</param>
/// <param name="Tipo"><c>numero</c>, <c>dinheiro</c>, <c>percentual</c> ou <c>booleano</c> — decide o controle do editor.</param>
/// <param name="Unidade">Sufixo do campo ("meses", "%"); nulo quando não tem.</param>
public sealed record MetricaDeNivel(string Campo, string Rotulo, string Tipo, string? Unidade);

/// <summary>
/// As métricas de UM cliente na janela móvel de 12 meses (NIVEIS §1.2). Tudo sai de dados que já
/// existem: nenhum campo aqui é digitado por alguém.
/// </summary>
public sealed record MetricasDeCliente(
    decimal ValorGasto12m,
    int Servicos12m,
    int TempoDeCasaMeses,
    int VeiculosAtivos,
    int? AderenciaPreventiva,
    decimal? NpsMedio,
    int IndicacoesConvertidas,
    bool Inadimplente)
{
    public static readonly MetricasDeCliente Vazias = new(0m, 0, 0, 0, null, null, 0, false);

    /// <summary>
    /// O dicionário que o <c>RegrasDeNivel</c> avalia. Duas regras, as duas de propósito:
    /// <list type="number">
    ///   <item>campo de MÓDULO DESLIGADO não entra (NIVEIS §1.2) — e o avaliador trata campo ausente
    ///     como condição falsa, não como erro, então desligar o Financeiro não derruba o cálculo;</item>
    ///   <item>campo SEM DADO (<c>null</c>) também não entra: cliente sem plano preventivo não tem
    ///     aderência 0% nem 100%, e cliente sem pesquisa respondida não tem NPS. Entrar como zero
    ///     reprovaria em "aderência ≥ 70%" quem simplesmente não foi medido.</item>
    /// </list>
    /// </summary>
    public IReadOnlyDictionary<string, object?> ParaRegra(bool financeiro, bool pesquisa)
    {
        var d = new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            [CamposDeMetrica.ValorGasto12m] = ValorGasto12m,
            [CamposDeMetrica.Servicos12m] = Servicos12m,
            [CamposDeMetrica.TempoDeCasaMeses] = TempoDeCasaMeses,
            [CamposDeMetrica.VeiculosAtivos] = VeiculosAtivos,
            [CamposDeMetrica.IndicacoesConvertidas] = IndicacoesConvertidas,
        };

        if (AderenciaPreventiva is { } aderencia) d[CamposDeMetrica.AderenciaPreventiva] = aderencia;
        if (pesquisa && NpsMedio is { } nps) d[CamposDeMetrica.NpsMedio] = nps;
        if (financeiro) d[CamposDeMetrica.Inadimplente] = Inadimplente;

        return d;
    }

    /// <summary>
    /// Pontuação só para ORDENAR relatórios ("quem são os melhores clientes"). <b>Não decide
    /// degrau</b>: quem decide é a regra, que a oficina escreveu e consegue explicar. Um número
    /// opaco mandando no selo seria exatamente o "favor no olho" que o módulo existe para substituir.
    /// </summary>
    public int Score
    {
        get
        {
            var total = (Servicos12m * 10)
                        + (int)Math.Min(ValorGasto12m / 100m, 500m)
                        + Math.Min(TempoDeCasaMeses, 120)
                        + (VeiculosAtivos * 5)
                        + ((AderenciaPreventiva ?? 0) / 2)
                        + (int)((NpsMedio ?? 0m) * 2m)
                        + (IndicacoesConvertidas * 15)
                        - (Inadimplente ? 50 : 0);
            return Math.Max(0, total);
        }
    }
}

/// <summary>Nomes dos campos de regra num lugar só — a tela, o seed e o avaliador leem daqui.</summary>
public static class CamposDeMetrica
{
    public const string ValorGasto12m = "valorGasto12m";
    public const string Servicos12m = "servicos12m";
    public const string TempoDeCasaMeses = "tempoDeCasaMeses";
    public const string VeiculosAtivos = "veiculosAtivos";
    public const string AderenciaPreventiva = "aderenciaPreventiva";
    public const string NpsMedio = "npsMedio";
    public const string IndicacoesConvertidas = "indicacoesConvertidas";
    public const string Inadimplente = "inadimplente";
}

/// <summary>
/// Calcula as métricas de NIVEIS §1.2 para a oficina inteira numa passada, em agregações no banco.
/// É o que o job das 02:00 e o <c>POST /recalcular</c> usam, e também a simulação "quantos clientes
/// cairiam em cada degrau" antes de salvar a régua (NIVEIS decisão 7).
///
/// <b>Janela móvel de 12 meses</b> para gasto, serviços e NPS; <b>tempo de casa</b> conta desde a
/// primeira ordem entregue de todas (não é janela — é quanto tempo a pessoa é da casa).
///
/// Tudo com <c>IgnoreQueryFilters()</c> e <c>TenantId</c> na mão: o mesmo código atende a rota
/// autenticada (filtro ligado) e o worker (filtro desligado), e no segundo caso um <c>Where</c>
/// esquecido varreria o banco de todas as oficinas.
/// </summary>
public sealed class CalculadoraDeMetricas
{
    /// <summary>Janela móvel de NIVEIS §1.2.</summary>
    public const int JanelaEmMeses = 12;

    /// <summary>
    /// Itens do plano preventivo que contam como "em dia": dentro do intervalo
    /// (<see cref="PlanStatus.Ok"/>) e os que estão PERTO de vencer sem ter vencido
    /// (<see cref="PlanStatus.DueSoon"/>). <c>Overdue</c> está atrasado e <c>NoRecord</c> nunca foi
    /// medido — nenhum dos dois é "em dia".
    /// </summary>
    private static readonly PlanStatus[] EmDia = [PlanStatus.Ok, PlanStatus.DueSoon];

    private readonly AppDbContext _db;

    public CalculadoraDeMetricas(AppDbContext db) => _db = db;

    /// <summary>Catálogo completo de campos (API §25.1, <c>metricas</c>).</summary>
    public static readonly IReadOnlyList<MetricaDeNivel> Catalogo =
    [
        new(CamposDeMetrica.Servicos12m, "Serviços em 12 meses", "numero", "serviços"),
        new(CamposDeMetrica.ValorGasto12m, "Gasto em 12 meses", "dinheiro", "R$"),
        new(CamposDeMetrica.TempoDeCasaMeses, "Tempo de casa", "numero", "meses"),
        new(CamposDeMetrica.VeiculosAtivos, "Veículos ativos", "numero", "veículos"),
        new(CamposDeMetrica.AderenciaPreventiva, "Aderência ao plano preventivo", "percentual", "%"),
        new(CamposDeMetrica.NpsMedio, "Nota média da pesquisa", "numero", "de 0 a 10"),
        new(CamposDeMetrica.IndicacoesConvertidas, "Indicações que viraram cliente", "numero", "indicações"),
        new(CamposDeMetrica.Inadimplente, "Inadimplente", "booleano", null),
    ];

    /// <summary>Rótulos para o <c>RegrasDeNivel.Descrever</c> escrever o motivo do histórico em português.</summary>
    public static readonly IReadOnlyDictionary<string, string> Rotulos =
        Catalogo.ToDictionary(m => m.Campo, m => m.Rotulo, StringComparer.Ordinal);

    /// <summary>
    /// Campos que a oficina pode usar na regra DESTA oficina: o catálogo menos o que depende de
    /// módulo desligado. É o que vai para o <c>RegrasDeNivel.Conferir</c> — assim "inadimplente"
    /// numa oficina sem Financeiro é recusado no PUT (<c>400 regra_invalida</c>) em vez de virar
    /// condição eternamente falsa que ninguém entende.
    /// </summary>
    public static IReadOnlyList<MetricaDeNivel> CatalogoDe(bool financeiro, bool pesquisa) =>
        Catalogo.Where(m => m.Campo switch
        {
            CamposDeMetrica.Inadimplente => financeiro,
            CamposDeMetrica.NpsMedio => pesquisa,
            _ => true,
        }).ToList();

    public static IReadOnlyCollection<string> CamposValidos(bool financeiro, bool pesquisa) =>
        CatalogoDe(financeiro, pesquisa).Select(m => m.Campo).ToArray();

    /// <summary>
    /// Métricas de todos os clientes ativos da oficina (ou só dos <paramref name="clienteIds"/>
    /// pedidos). Cliente sem nenhuma ordem entregue aparece no resultado com
    /// <see cref="MetricasDeCliente.Vazias"/>: ele existe e tem de ser classificado no degrau base,
    /// não desaparecer do cálculo.
    /// </summary>
    public async Task<Dictionary<Guid, MetricasDeCliente>> CalcularAsync(
        Guid tenantId, bool financeiro, DateTime agoraUtc, IReadOnlyCollection<Guid>? clienteIds, CancellationToken ct)
    {
        var janela = agoraUtc.AddMonths(-JanelaEmMeses);
        var hoje = DateOnly.FromDateTime(agoraUtc);
        var recorte = clienteIds is { Count: > 0 } ? clienteIds.ToArray() : null;

        var consultaDeClientes = _db.Customers.IgnoreQueryFilters().AsNoTracking()
            .Where(c => c.TenantId == tenantId && c.IsActive);
        if (recorte is not null) consultaDeClientes = consultaDeClientes.Where(c => recorte.Contains(c.Id));

        var clientes = await consultaDeClientes
            .Select(c => new { c.Id, c.ReferredByCustomerId })
            .ToListAsync(ct);

        if (clientes.Count == 0) return [];

        // ── Ordens entregues: na janela (gasto e contagem) e de sempre (tempo de casa) ──
        var entregues = _db.ServiceOrders.IgnoreQueryFilters().AsNoTracking()
            .Where(o => o.TenantId == tenantId && o.Status == ServiceOrderStatus.Delivered && o.DeliveredAt != null);

        var naJanela = await entregues
            .Where(o => o.DeliveredAt >= janela)
            .GroupBy(o => o.CustomerId)
            .Select(g => new
            {
                ClienteId = g.Key,
                Servicos = g.Count(),
                Total = g.Sum(o => o.Total),
                Pago = g.Sum(o => o.PaidTotal),
            })
            .ToListAsync(ct);

        var primeiraEntrega = await entregues
            .GroupBy(o => o.CustomerId)
            .Select(g => new { ClienteId = g.Key, Primeira = g.Min(o => o.DeliveredAt) })
            .ToListAsync(ct);

        var veiculos = await _db.Vehicles.IgnoreQueryFilters().AsNoTracking()
            .Where(v => v.TenantId == tenantId && v.Status == VehicleStatus.Active)
            .GroupBy(v => v.CustomerId)
            .Select(g => new { ClienteId = g.Key, Qtd = g.Count() })
            .ToListAsync(ct);

        // Aderência preventiva: o MESMO sinal que o Radar usa (NIVEIS §1.2). O plano é do veículo, e
        // o veículo é que diz de quem é — daí o join; só veículo ATIVO conta (carro vendido não tem
        // plano a cumprir).
        var planos = await (from p in _db.MaintenancePlans.IgnoreQueryFilters().AsNoTracking()
                            join v in _db.Vehicles.IgnoreQueryFilters().AsNoTracking() on p.VehicleId equals v.Id
                            where p.TenantId == tenantId && v.TenantId == tenantId && v.Status == VehicleStatus.Active
                            group p by v.CustomerId into g
                            select new
                            {
                                ClienteId = g.Key,
                                Total = g.Count(),
                                EmDia = g.Sum(x => EmDia.Contains(x.Status) ? 1 : 0),
                            })
                           .ToListAsync(ct);

        // Média das NOTAS respondidas, em double: o SQLite dos testes não tem decimal de verdade e
        // AVG sobre decimal lá não traduz.
        var notas = await _db.SatisfactionSurveys.IgnoreQueryFilters().AsNoTracking()
            .Where(s => s.TenantId == tenantId && s.AnsweredAt != null && s.Score != null && s.AnsweredAt >= janela)
            .GroupBy(s => s.CustomerId)
            .Select(g => new { ClienteId = g.Key, Media = g.Average(s => (double?)s.Score) })
            .ToListAsync(ct);

        // Inadimplência só existe com o Financeiro ligado (NIVEIS §1.2). `Overdue` é o que o
        // ReceivableOverdueJob marca; a comparação de vencimento pega a parcela que venceu hoje e o
        // job ainda não virou.
        var inadimplentes = financeiro
            ? (await _db.Receivables.IgnoreQueryFilters().AsNoTracking()
                .Where(r => r.TenantId == tenantId
                            && (r.Status == ReceivableStatus.Overdue
                                || (r.Status == ReceivableStatus.Pending && r.DueDate < hoje)))
                .Select(r => r.CustomerId)
                .Distinct()
                .ToListAsync(ct)).ToHashSet()
            : [];

        var porJanela = naJanela.ToDictionary(x => x.ClienteId);
        var porPrimeira = primeiraEntrega.ToDictionary(x => x.ClienteId, x => x.Primeira);
        var porVeiculos = veiculos.ToDictionary(x => x.ClienteId, x => x.Qtd);
        var porPlano = planos.ToDictionary(x => x.ClienteId);
        var porNota = notas.ToDictionary(x => x.ClienteId, x => x.Media);

        // Indicação CONVERTIDA = indicado com ao menos uma ordem entregue (NIVEIS §1.2). A conta sai
        // em memória do que já foi lido: `porPrimeira` é exatamente "quem já teve ordem entregue".
        var indicacoes = new Dictionary<Guid, int>();
        foreach (var c in clientes)
        {
            if (c.ReferredByCustomerId is not { } indicador) continue;
            if (!porPrimeira.ContainsKey(c.Id)) continue;
            indicacoes[indicador] = indicacoes.GetValueOrDefault(indicador) + 1;
        }

        var saida = new Dictionary<Guid, MetricasDeCliente>(clientes.Count);
        foreach (var c in clientes)
        {
            var janelaDele = porJanela.GetValueOrDefault(c.Id);
            var planoDele = porPlano.GetValueOrDefault(c.Id);

            saida[c.Id] = new MetricasDeCliente(
                // Com o Financeiro ligado vale o que ENTROU; sem ele, o total da OS é o que existe.
                ValorGasto12m: janelaDele is null ? 0m : financeiro ? janelaDele.Pago : janelaDele.Total,
                Servicos12m: janelaDele?.Servicos ?? 0,
                TempoDeCasaMeses: porPrimeira.TryGetValue(c.Id, out var primeira) && primeira is { } p
                    ? MesesEntre(p, agoraUtc)
                    : 0,
                VeiculosAtivos: porVeiculos.GetValueOrDefault(c.Id),
                AderenciaPreventiva: planoDele is { Total: > 0 }
                    ? (int)Math.Round(planoDele.EmDia * 100.0 / planoDele.Total, MidpointRounding.AwayFromZero)
                    : null,
                NpsMedio: porNota.TryGetValue(c.Id, out var media) && media is { } m
                    ? Math.Round((decimal)m, 2, MidpointRounding.AwayFromZero)
                    : null,
                IndicacoesConvertidas: indicacoes.GetValueOrDefault(c.Id),
                Inadimplente: inadimplentes.Contains(c.Id));
        }

        return saida;
    }

    /// <summary>Métricas de um cliente só (a ficha de <c>GET /api/niveis/clientes/{id}</c>).</summary>
    public async Task<MetricasDeCliente> CalcularUmAsync(
        Guid tenantId, Guid clienteId, bool financeiro, DateTime agoraUtc, CancellationToken ct)
    {
        var todas = await CalcularAsync(tenantId, financeiro, agoraUtc, [clienteId], ct);
        return todas.GetValueOrDefault(clienteId, MetricasDeCliente.Vazias);
    }

    /// <summary>Meses CHEIOS entre a primeira entrega e agora — "tempo de casa" sem fração.</summary>
    public static int MesesEntre(DateTime primeira, DateTime agora)
    {
        if (primeira >= agora) return 0;
        var meses = ((agora.Year - primeira.Year) * 12) + agora.Month - primeira.Month;
        if (agora.Day < primeira.Day) meses--;
        return Math.Max(0, meses);
    }
}
