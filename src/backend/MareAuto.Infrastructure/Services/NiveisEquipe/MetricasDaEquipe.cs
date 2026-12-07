using System.Globalization;
using MareAuto.Domain.Enums;
using MareAuto.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace MareAuto.Infrastructure.Services.NiveisEquipe;

/// <summary>
/// As seis métricas do nível da equipe (NIVEIS §3.2), numa janela de <b>90 dias</b>, calculadas para
/// a equipe TODA de uma vez (sete consultas no total, não sete por pessoa).
///
/// <para>
/// <b>Só o que a pessoa controla.</b> É a decisão que mais pesa aqui, e é por exclusão: peça que
/// atrasou, cliente que sumiu e orçamento recusado NÃO entram. Medir o que a pessoa não controla
/// transforma o nível em sorteio, e um número que a equipe não reconhece como seu é pior do que
/// nenhum número. Por isso o prazo cumprido desconta o tempo em "aguardando peças", o retorno em
/// garantia é atribuído a quem fez o serviço ORIGINAL (não a quem pegou o retorno) e métrica sem
/// dado fica <c>null</c> em vez de zero — silêncio do cliente na pesquisa não é nota baixa.
/// </para>
///
/// <para>
/// <b>Aderência ao tempo padrão é FAIXA, não corrida</b> (NIVEIS §3.2 e §5.5). O número é
/// "apontado ÷ catálogo × 100", e o alvo é <b>100</b>, com a faixa saudável de
/// <see cref="FaixaDeAderencia"/>. Quem fecha a 60% não é duas vezes melhor: é alguém que não fez o
/// serviço inteiro. Premiar "quanto menor, melhor" paga serviço mal feito, então a pontuação cai dos
/// DOIS lados da faixa, e <c>alvo</c> + <c>faixa</c> vão no DTO para a tela mostrar a faixa em vez
/// de uma seta para baixo.
/// </para>
///
/// <para>
/// Lê DbSets de outros módulos (<c>os</c>, <c>orcamento</c>, <c>execucao</c>, <c>pesquisa</c>) — o
/// mesmo que o módulo <c>relatorios</c> faz, e o que NIVEIS §4 ("Depende de") autoriza. Leitura só:
/// nada aqui escreve em entidade de outro dono.
/// </para>
/// </summary>
public sealed class MetricasDaEquipe
{
    /// <summary>Janela móvel das métricas, em dias (NIVEIS §3.2).</summary>
    public const int JanelaEmDias = 90;

    /// <summary>Ordens em 90 dias que valem nota cheia em "ordens concluídas".</summary>
    public const int OrdensDeReferencia = 20;

    /// <summary>Faixa saudável da aderência ao tempo padrão, em percentual do tempo de catálogo.</summary>
    public static readonly FaixaSaudavel FaixaDeAderencia = new(85m, 115m);

    /// <summary>Distância (em pontos percentuais) fora da faixa de aderência que zera a nota da métrica.</summary>
    public const decimal ToleranciaDeAderencia = 50m;

    /// <summary>Percentual de retorno em garantia que zera a nota da métrica.</summary>
    public const decimal RetornoQueZeraANota = 20m;

    /// <summary>Nota de pesquisa a partir da qual a métrica começa a pontuar (abaixo disso, zero).</summary>
    public const decimal NpsQueZeraANota = 6m;

    private static readonly CultureInfo Ptbr = CultureInfo.GetCultureInfo("pt-BR");

    private readonly AppDbContext _db;

    public MetricasDaEquipe(AppDbContext db) => _db = db;

    // ───────────────────────── Catálogo de campos ─────────────────────────

    /// <summary>Chaves de métrica aceitas em <c>RequirementsJson</c>. Nome errado aqui é regra que nunca bate.</summary>
    public static class Campos
    {
        public const string OrdensConcluidas = "ordensConcluidas";
        public const string AderenciaTempoPadrao = "aderenciaTempoPadrao";
        public const string RetornoGarantia = "retornoGarantia";
        public const string ChecklistsCompletos = "checklistsCompletos";
        public const string NpsMedio = "npsMedio";
        public const string PrazoCumprido = "prazoCumprido";
    }

    /// <summary>Faixa saudável de uma métrica: nem abaixo de <paramref name="De"/>, nem acima de <paramref name="Ate"/>.</summary>
    public sealed record FaixaSaudavel(decimal De, decimal Ate)
    {
        public bool Contem(decimal valor) => valor >= De && valor <= Ate;

        /// <summary>Quanto o valor está FORA da faixa (0 quando está dentro).</summary>
        public decimal Distancia(decimal valor) =>
            valor < De ? De - valor : valor > Ate ? valor - Ate : 0m;
    }

    /// <summary>
    /// Um campo do editor de regra (API §25.1: a tela monta o editor a partir deste catálogo, sem
    /// lista fixa no front).
    /// </summary>
    /// <param name="Tipo"><c>inteiro</c>, <c>percentual</c> ou <c>nota</c>.</param>
    /// <param name="Peso">Quanto a métrica vale na pontuação (a soma dos pesos é 100).</param>
    /// <param name="Invertido">Verdadeiro quando MENOS é melhor (retorno em garantia).</param>
    public sealed record CampoDeMetrica(
        string Campo,
        string Rotulo,
        string Tipo,
        string? Unidade,
        decimal? Alvo,
        FaixaSaudavel? Faixa,
        int Peso,
        bool Invertido);

    /// <summary>
    /// As seis de NIVEIS §3.2, na ordem em que a tela mostra. Os pesos somam 100 e dizem o que a
    /// oficina valoriza: fazer certo (aderência, garantia, NPS) pesa mais que fazer muito.
    /// </summary>
    public static readonly IReadOnlyList<CampoDeMetrica> Catalogo =
    [
        new(Campos.OrdensConcluidas, "Ordens concluídas", "inteiro", "ordens", OrdensDeReferencia, null, 15, false),
        new(Campos.AderenciaTempoPadrao, "Aderência ao tempo padrão", "percentual", "%", 100m, FaixaDeAderencia, 20, false),
        new(Campos.RetornoGarantia, "Retorno em garantia", "percentual", "%", 0m, new FaixaSaudavel(0m, 5m), 20, true),
        new(Campos.ChecklistsCompletos, "Checklists completos", "percentual", "%", 100m, new FaixaSaudavel(90m, 100m), 15, false),
        new(Campos.NpsMedio, "Nota do cliente", "nota", "0–10", 9m, new FaixaSaudavel(9m, 10m), 20, false),
        new(Campos.PrazoCumprido, "Prazo cumprido", "percentual", "%", 95m, new FaixaSaudavel(90m, 100m), 10, false),
    ];

    /// <summary>Campos que o <c>RegrasDeNivel.Conferir</c> aceita no requisito da equipe.</summary>
    public static readonly IReadOnlyList<string> CamposValidos = Catalogo.Select(c => c.Campo).ToList();

    /// <summary>Campo → rótulo, para o <c>RegrasDeNivel.Descrever</c> gerar o motivo em português.</summary>
    public static readonly IReadOnlyDictionary<string, string> Rotulos =
        Catalogo.ToDictionary(c => c.Campo, c => c.Rotulo, StringComparer.Ordinal);

    // ───────────────────────── Resultado ─────────────────────────

    /// <summary>
    /// As métricas de uma pessoa na janela, com os CONTADORES CRUS ao lado de cada percentual. Os
    /// contadores existem para a "conta aberta" de NIVEIS §3.4: "82% no prazo" não explica nada;
    /// "9 de 11 ordens, descontando 14 h de espera por peça" explica.
    /// </summary>
    public sealed record MetricasDePessoa(
        Guid UserId,
        int OrdensConcluidas,
        decimal? AderenciaTempoPadrao,
        int MinutosApontados,
        int MinutosDeCatalogo,
        int ItensComparados,
        decimal? RetornoGarantia,
        int Retornos,
        decimal? ChecklistsCompletos,
        int ChecklistsFechados,
        int OrdensComChecklist,
        decimal? NpsMedio,
        int RespostasDeNps,
        decimal? PrazoCumprido,
        int OrdensNoPrazo,
        int OrdensComPrazo,
        int MinutosEsperandoPeca,
        int Pontos)
    {
        /// <summary>Pessoa sem nada na janela (entrou agora, ou passou o trimestre de férias).</summary>
        public static MetricasDePessoa Vazia(Guid userId) =>
            new(userId, 0, null, 0, 0, 0, null, 0, null, 0, 0, null, 0, null, 0, 0, 0, 0);

        /// <summary>
        /// O dicionário que o <c>RegrasDeNivel</c> consome. Métrica sem dado NÃO entra: campo ausente
        /// é condição falsa no avaliador, que é exatamente o certo — ninguém sobe de nível por uma
        /// nota de cliente que nunca chegou.
        /// </summary>
        public IReadOnlyDictionary<string, object?> ParaRegra()
        {
            var d = new Dictionary<string, object?>(StringComparer.Ordinal)
            {
                [Campos.OrdensConcluidas] = OrdensConcluidas,
            };
            if (AderenciaTempoPadrao is { } a) d[Campos.AderenciaTempoPadrao] = a;
            if (RetornoGarantia is { } g) d[Campos.RetornoGarantia] = g;
            if (ChecklistsCompletos is { } c) d[Campos.ChecklistsCompletos] = c;
            if (NpsMedio is { } n) d[Campos.NpsMedio] = n;
            if (PrazoCumprido is { } p) d[Campos.PrazoCumprido] = p;
            return d;
        }

        public decimal? Valor(string campo) => campo switch
        {
            Campos.OrdensConcluidas => OrdensConcluidas,
            Campos.AderenciaTempoPadrao => AderenciaTempoPadrao,
            Campos.RetornoGarantia => RetornoGarantia,
            Campos.ChecklistsCompletos => ChecklistsCompletos,
            Campos.NpsMedio => NpsMedio,
            Campos.PrazoCumprido => PrazoCumprido,
            _ => null,
        };
    }

    /// <summary>Uma linha da conta aberta (API §25.3: <c>{campo, rotulo, valor, alvo, faixa, peso, conta}</c>).</summary>
    public sealed record LinhaDeMetrica(
        string Campo,
        string Rotulo,
        decimal? Valor,
        string Tipo,
        string? Unidade,
        decimal? Alvo,
        FaixaSaudavel? Faixa,
        int Peso,
        bool Invertido,
        string Conta);

    // ───────────────────────── Cálculo ─────────────────────────

    /// <summary>
    /// Métricas de todos os <paramref name="usuarioIds"/> na janela que termina em
    /// <paramref name="agoraUtc"/>. Quem não tem movimento aparece com <see cref="MetricasDePessoa.Vazia"/>
    /// (e não ausente): a lista da equipe mostra todo mundo, inclusive quem acabou de entrar.
    /// </summary>
    public async Task<IReadOnlyDictionary<Guid, MetricasDePessoa>> CalcularAsync(
        Guid tenantId, IReadOnlyCollection<Guid> usuarioIds, DateTime agoraUtc, CancellationToken ct)
    {
        var ids = usuarioIds.Distinct().ToArray();
        if (ids.Length == 0) return new Dictionary<Guid, MetricasDePessoa>();

        var inicio = agoraUtc.AddDays(-JanelaEmDias);

        // ── 1. Ordens entregues em que a pessoa foi a responsável ──────────────────
        //
        // Conta TODAS as entregues, inclusive retorno em garantia, de propósito: é o mesmo número
        // que o relatório de produtividade mostra (ReportsService.MecanicosAsync). Dois valores
        // diferentes para "ordens concluídas" em duas telas do mesmo sistema é suporte eterno — e o
        // retrabalho já é penalizado na própria métrica de retorno em garantia.
        var ordens = await _db.ServiceOrders.AsNoTracking()
            .Where(o => o.TenantId == tenantId
                        && o.LeadMechanicId != null && ids.Contains(o.LeadMechanicId.Value)
                        && o.DeliveredAt != null && o.DeliveredAt >= inicio && o.DeliveredAt < agoraUtc)
            .Select(o => new OrdemDaPessoa(o.Id, o.LeadMechanicId!.Value, o.DeliveredAt!.Value, o.PromisedAt))
            .ToListAsync(ct);

        var ordensPorPessoa = ordens.GroupBy(o => o.UsuarioId).ToDictionary(g => g.Key, g => g.ToList());

        // ── 2. Retorno em garantia, atribuído a quem fez o serviço ORIGINAL ────────
        var retornos = await ContarRetornosAsync(tenantId, ids, inicio, agoraUtc, ct);

        // ── 3. Aderência ao tempo padrão: apontado × catálogo, item por item ───────
        var aderencia = await MedirAderenciaAsync(tenantId, ids, inicio, agoraUtc, ct);

        // ── 4. Checklists completos ───────────────────────────────────────────────
        var checklists = await MedirChecklistsAsync(tenantId, ordens, ct);

        // ── 5. Nota do cliente ────────────────────────────────────────────────────
        var notas = await _db.SatisfactionSurveys.AsNoTracking()
            .Where(s => s.TenantId == tenantId
                        && s.MechanicId != null && ids.Contains(s.MechanicId.Value)
                        && s.Score != null
                        && s.AnsweredAt != null && s.AnsweredAt >= inicio && s.AnsweredAt < agoraUtc)
            .Select(s => new { UsuarioId = s.MechanicId!.Value, Nota = (int)s.Score!.Value })
            .ToListAsync(ct);

        var notasPorPessoa = notas.GroupBy(n => n.UsuarioId)
            .ToDictionary(g => g.Key, g => (Soma: g.Sum(x => x.Nota), Qtd: g.Count()));

        // ── 6. Prazo cumprido, descontando "aguardando peças" ─────────────────────
        var prazos = await MedirPrazoAsync(tenantId, ordens, ct);

        var saida = new Dictionary<Guid, MetricasDePessoa>();
        foreach (var userId in ids)
        {
            List<OrdemDaPessoa> minhas = ordensPorPessoa.TryGetValue(userId, out var lista) ? lista : [];
            var qtdOrdens = minhas.Count;

            var ader = aderencia.TryGetValue(userId, out var ad) ? ad : new Aderencia(0, 0, 0);
            var aderPercentual = ader.ItensComparados > 0 && ader.MinutosDeCatalogo > 0
                ? Arredondar(ader.MinutosApontados * 100m / ader.MinutosDeCatalogo)
                : (decimal?)null;

            var qtdRetornos = retornos.TryGetValue(userId, out var r) ? r : 0;
            var retornoPercentual = qtdOrdens > 0 ? Arredondar(qtdRetornos * 100m / qtdOrdens) : (decimal?)null;

            var chk = checklists.TryGetValue(userId, out var c) ? c : new Checklists(0, 0);
            var chkPercentual = chk.ComChecklist > 0 ? Arredondar(chk.Fechados * 100m / chk.ComChecklist) : (decimal?)null;

            var nps = notasPorPessoa.TryGetValue(userId, out var n) ? n : (Soma: 0, Qtd: 0);
            var npsMedio = nps.Qtd > 0 ? Arredondar(nps.Soma / (decimal)nps.Qtd) : (decimal?)null;

            var prz = prazos.TryGetValue(userId, out var p) ? p : new Prazo(0, 0, 0);
            var przPercentual = prz.ComPrazo > 0 ? Arredondar(prz.NoPrazo * 100m / prz.ComPrazo) : (decimal?)null;

            var metricas = new MetricasDePessoa(
                userId,
                qtdOrdens,
                aderPercentual, ader.MinutosApontados, ader.MinutosDeCatalogo, ader.ItensComparados,
                retornoPercentual, qtdRetornos,
                chkPercentual, chk.Fechados, chk.ComChecklist,
                npsMedio, nps.Qtd,
                przPercentual, prz.NoPrazo, prz.ComPrazo, prz.MinutosEsperandoPeca,
                Pontos: 0);

            saida[userId] = metricas with { Pontos = Pontuar(metricas) };
        }

        return saida;
    }

    // ───────────────────────── Pontuação ─────────────────────────

    /// <summary>
    /// Pontos de 0 a 100: a média das notas das métricas, pelos pesos do <see cref="Catalogo"/>.
    ///
    /// <para>
    /// Métrica sem dado <b>não zera, sai da conta</b>, e o peso dela é redistribuído entre as
    /// demais. É a mesma regra de "só o que a pessoa controla": quem atendeu seis clientes que não
    /// responderam a pesquisa não pode perder 20 pontos por isso.
    /// </para>
    /// </summary>
    public static int Pontuar(MetricasDePessoa m)
    {
        var soma = 0m;
        var pesos = 0;

        foreach (var campo in Catalogo)
        {
            var nota = Nota(campo, m);
            if (nota is null) continue;
            soma += nota.Value * campo.Peso;
            pesos += campo.Peso;
        }

        if (pesos == 0) return 0;
        return (int)Math.Round(soma / pesos * 100m, MidpointRounding.AwayFromZero);
    }

    /// <summary>Nota 0–1 de uma métrica; <c>null</c> quando não há dado para medir.</summary>
    private static decimal? Nota(CampoDeMetrica campo, MetricasDePessoa m) => campo.Campo switch
    {
        // Ordens: nota cheia a partir da referência. Sem teto a conta viraria "quem pega mais OS
        // ganha", e OS pequena rende mais que serviço difícil.
        Campos.OrdensConcluidas =>
            Math.Min(1m, m.OrdensConcluidas / (decimal)OrdensDeReferencia),

        // Aderência: a FAIXA vale 1, e a nota cai dos dois lados. Rápido demais perde nota igual a
        // devagar demais — é o ponto de NIVEIS §3.2.
        Campos.AderenciaTempoPadrao when m.AderenciaTempoPadrao is { } a =>
            1m - Math.Min(1m, FaixaDeAderencia.Distancia(a) / ToleranciaDeAderencia),

        Campos.RetornoGarantia when m.RetornoGarantia is { } g =>
            1m - Math.Min(1m, g / RetornoQueZeraANota),

        Campos.ChecklistsCompletos when m.ChecklistsCompletos is { } c =>
            Math.Clamp(c / 100m, 0m, 1m),

        Campos.NpsMedio when m.NpsMedio is { } n =>
            Math.Clamp((n - NpsQueZeraANota) / (10m - NpsQueZeraANota), 0m, 1m),

        Campos.PrazoCumprido when m.PrazoCumprido is { } p =>
            Math.Clamp(p / 100m, 0m, 1m),

        _ => null,
    };

    // ───────────────────────── Conta aberta ─────────────────────────

    /// <summary>
    /// As seis linhas com <c>alvo</c>, <c>faixa</c>, <c>peso</c> e a CONTA em português. É o que
    /// NIVEIS §3.4 chama de "a conta aberta de como o número saiu", e é o que cada pessoa sempre vê
    /// do próprio número — inclusive quando o número é ruim.
    /// </summary>
    public static IReadOnlyList<LinhaDeMetrica> Linhas(MetricasDePessoa m) =>
        Catalogo.Select(c => new LinhaDeMetrica(
            c.Campo, c.Rotulo, m.Valor(c.Campo), c.Tipo, c.Unidade, c.Alvo, c.Faixa, c.Peso, c.Invertido,
            Conta(c.Campo, m))).ToList();

    private static string Conta(string campo, MetricasDePessoa m) => campo switch
    {
        Campos.OrdensConcluidas =>
            $"{m.OrdensConcluidas} {(m.OrdensConcluidas == 1 ? "ordem entregue" : "ordens entregues")} nos últimos {JanelaEmDias} dias.",

        Campos.AderenciaTempoPadrao when m.ItensComparados == 0 =>
            "Nenhum serviço com tempo de catálogo e apontamento para comparar nos últimos 90 dias.",
        Campos.AderenciaTempoPadrao =>
            $"{Minutos(m.MinutosApontados)} apontados contra {Minutos(m.MinutosDeCatalogo)} de catálogo " +
            $"em {m.ItensComparados} {(m.ItensComparados == 1 ? "serviço" : "serviços")}. " +
            $"A faixa saudável vai de {Num(FaixaDeAderencia.De)}% a {Num(FaixaDeAderencia.Ate)}% — não é corrida: " +
            "muito abaixo do padrão costuma ser serviço apressado.",

        Campos.RetornoGarantia when m.OrdensConcluidas == 0 =>
            "Sem ordem entregue na janela, não há base para medir retorno.",
        Campos.RetornoGarantia =>
            $"{m.Retornos} {(m.Retornos == 1 ? "retorno" : "retornos")} em garantia " +
            $"sobre {m.OrdensConcluidas} {(m.OrdensConcluidas == 1 ? "ordem" : "ordens")} " +
            "(o retorno conta para quem fez o serviço original, não para quem pegou o retorno).",

        Campos.ChecklistsCompletos when m.OrdensComChecklist == 0 =>
            "Nenhuma das ordens tinha checklist para preencher.",
        Campos.ChecklistsCompletos =>
            $"{m.ChecklistsFechados} de {m.OrdensComChecklist} " +
            $"{(m.OrdensComChecklist == 1 ? "ordem" : "ordens")} com o checklist inteiro respondido.",

        Campos.NpsMedio when m.RespostasDeNps == 0 =>
            "Nenhum cliente respondeu a pesquisa das suas ordens. Sem resposta não é nota baixa: a métrica fica de fora da pontuação.",
        Campos.NpsMedio =>
            $"Média {Num(m.NpsMedio ?? 0m)} em {m.RespostasDeNps} " +
            $"{(m.RespostasDeNps == 1 ? "resposta" : "respostas")} de pesquisa.",

        Campos.PrazoCumprido when m.OrdensComPrazo == 0 =>
            "Nenhuma ordem sua tinha prazo prometido na janela.",
        Campos.PrazoCumprido =>
            $"{m.OrdensNoPrazo} de {m.OrdensComPrazo} " +
            $"{(m.OrdensComPrazo == 1 ? "ordem" : "ordens")} com prazo entregues em dia" +
            (m.MinutosEsperandoPeca > 0
                ? $", descontando {Minutos(m.MinutosEsperandoPeca)} em \"aguardando peças\" (que não é culpa sua)."
                : " (o tempo em \"aguardando peças\" é descontado quando houver)."),

        _ => string.Empty,
    };

    // ───────────────────────── Consultas de apoio ─────────────────────────

    private sealed record OrdemDaPessoa(Guid Id, Guid UsuarioId, DateTime EntregueEm, DateTime? PrazoPrometido);

    private sealed record Aderencia(int MinutosApontados, int MinutosDeCatalogo, int ItensComparados);

    private sealed record Checklists(int Fechados, int ComChecklist);

    private sealed record Prazo(int NoPrazo, int ComPrazo, int MinutosEsperandoPeca);

    /// <summary>
    /// Retornos em garantia na janela, atribuídos ao responsável da ordem ORIGINAL.
    ///
    /// <para>
    /// Esta é a diferença que importa em relação ao relatório de produtividade, que conta o retorno
    /// para quem lidera o retorno. Para um indicador de NÍVEL isso estaria errado dos dois lados:
    /// puniria quem consertou o problema de outra pessoa e isentaria quem o causou.
    /// </para>
    /// </summary>
    private async Task<Dictionary<Guid, int>> ContarRetornosAsync(
        Guid tenantId, Guid[] ids, DateTime inicio, DateTime fim, CancellationToken ct)
    {
        var originais = await _db.ServiceOrders.AsNoTracking()
            .Where(r => r.TenantId == tenantId && r.WarrantyOfServiceOrderId != null
                        && r.CreatedAt >= inicio && r.CreatedAt < fim)
            .Select(r => r.WarrantyOfServiceOrderId!.Value)
            .ToListAsync(ct);

        if (originais.Count == 0) return new();

        var distintas = originais.Distinct().ToArray();
        var donos = await _db.ServiceOrders.AsNoTracking()
            .Where(o => o.TenantId == tenantId && distintas.Contains(o.Id)
                        && o.LeadMechanicId != null && ids.Contains(o.LeadMechanicId.Value))
            .Select(o => new { o.Id, UsuarioId = o.LeadMechanicId!.Value })
            .ToListAsync(ct);

        var donoPorOs = donos.ToDictionary(d => d.Id, d => d.UsuarioId);

        var conta = new Dictionary<Guid, int>();
        // Percorre a lista COM repetição: duas voltas da mesma ordem são dois retornos.
        foreach (var originalId in originais)
        {
            if (!donoPorOs.TryGetValue(originalId, out var dono)) continue;
            conta[dono] = conta.TryGetValue(dono, out var q) ? q + 1 : 1;
        }

        return conta;
    }

    /// <summary>
    /// Tempo apontado contra o tempo de catálogo, item a item.
    ///
    /// <para>
    /// A comparação é por ITEM do orçamento (que carrega <c>EstimatedMinutes</c>, herdado do
    /// <c>StandardMinutes</c> do catálogo) e não por ordem: só o item tem padrão com que comparar.
    /// Entram apenas itens concluídos, com padrão &gt; 0 e com apontamento da própria pessoa —
    /// item sem padrão ou sem cronômetro não vira "aderência 0%", sai da conta.
    /// </para>
    ///
    /// <para>
    /// Só apontamento de <see cref="WorkLogType.Work"/>: diagnóstico não tem padrão de catálogo e
    /// retrabalho já é cobrado na métrica de garantia — somá-lo aqui puniria o mesmo erro duas vezes.
    /// </para>
    /// </summary>
    private async Task<Dictionary<Guid, Aderencia>> MedirAderenciaAsync(
        Guid tenantId, Guid[] ids, DateTime inicio, DateTime fim, CancellationToken ct)
    {
        var itens = await _db.QuoteItems.AsNoTracking()
            .Where(i => i.TenantId == tenantId
                        && i.AssignedUserId != null && ids.Contains(i.AssignedUserId.Value)
                        && i.ExecutionStatus == ExecutionStatus.Done
                        && i.CompletedAt != null && i.CompletedAt >= inicio && i.CompletedAt < fim
                        && i.EstimatedMinutes != null && i.EstimatedMinutes > 0)
            .Select(i => new { i.Id, UsuarioId = i.AssignedUserId!.Value, Padrao = i.EstimatedMinutes!.Value })
            .ToListAsync(ct);

        if (itens.Count == 0) return new();

        var itemIds = itens.Select(i => i.Id).ToArray();
        var apontados = await _db.WorkLogs.AsNoTracking()
            .Where(w => w.TenantId == tenantId
                        && w.QuoteItemId != null && itemIds.Contains(w.QuoteItemId.Value)
                        && w.Type == WorkLogType.Work)
            .GroupBy(w => new { ItemId = w.QuoteItemId!.Value, w.UserId })
            .Select(g => new { g.Key.ItemId, g.Key.UserId, Minutos = g.Sum(w => w.Minutes) })
            .ToListAsync(ct);

        var porItemEUsuario = apontados.ToDictionary(a => (a.ItemId, a.UserId), a => a.Minutos);

        var saida = new Dictionary<Guid, Aderencia>();
        foreach (var item in itens)
        {
            if (!porItemEUsuario.TryGetValue((item.Id, item.UsuarioId), out var minutos) || minutos <= 0)
                continue;

            var atual = saida.TryGetValue(item.UsuarioId, out var a) ? a : new Aderencia(0, 0, 0);
            saida[item.UsuarioId] = new Aderencia(
                atual.MinutosApontados + minutos,
                atual.MinutosDeCatalogo + item.Padrao,
                atual.ItensComparados + 1);
        }

        return saida;
    }

    /// <summary>
    /// Checklist completo = todo item ATIVO de cada modelo usado na ordem foi respondido (qualquer
    /// estado menos <c>NotChecked</c>). Entram só as ordens que TINHAM checklist: ordem sem modelo
    /// vinculado não vira "checklist incompleto" — a pessoa não deixou de fazer nada.
    /// </summary>
    private async Task<Dictionary<Guid, Checklists>> MedirChecklistsAsync(
        Guid tenantId, List<OrdemDaPessoa> ordens, CancellationToken ct)
    {
        if (ordens.Count == 0) return new();

        var osIds = ordens.Select(o => o.Id).Distinct().ToArray();

        var resultados = await _db.ChecklistResults.AsNoTracking()
            .Where(r => r.TenantId == tenantId && osIds.Contains(r.ServiceOrderId))
            .Select(r => new { r.ServiceOrderId, r.ChecklistTemplateId, r.State })
            .ToListAsync(ct);

        if (resultados.Count == 0) return new();

        var itensPorModelo = await _db.ChecklistItems.AsNoTracking()
            .Where(i => i.TenantId == tenantId)
            .GroupBy(i => i.TemplateId)
            .Select(g => new { ModeloId = g.Key, Qtd = g.Count() })
            .ToDictionaryAsync(x => x.ModeloId, x => x.Qtd, ct);

        // (OS, modelo) → quantas respostas preenchidas.
        var respondidasPorModelo = resultados
            .Where(r => r.State != ChecklistState.NotChecked)
            .GroupBy(r => (r.ServiceOrderId, r.ChecklistTemplateId))
            .ToDictionary(g => g.Key, g => g.Count());

        var modelosPorOs = resultados
            .GroupBy(r => r.ServiceOrderId)
            .ToDictionary(g => g.Key, g => g.Select(r => r.ChecklistTemplateId).Distinct().ToList());

        var saida = new Dictionary<Guid, Checklists>();
        foreach (var ordem in ordens)
        {
            if (!modelosPorOs.TryGetValue(ordem.Id, out var modelos) || modelos.Count == 0) continue;

            var completa = modelos.All(modeloId =>
            {
                var esperados = itensPorModelo.TryGetValue(modeloId, out var q) ? q : 0;
                if (esperados == 0) return true; // Modelo sem item: nada a cobrar.
                var respondidas = respondidasPorModelo.TryGetValue((ordem.Id, modeloId), out var r) ? r : 0;
                return respondidas >= esperados;
            });

            var atual = saida.TryGetValue(ordem.UsuarioId, out var c) ? c : new Checklists(0, 0);
            saida[ordem.UsuarioId] = new Checklists(atual.Fechados + (completa ? 1 : 0), atual.ComChecklist + 1);
        }

        return saida;
    }

    /// <summary>
    /// Prazo cumprido, com o tempo em <c>WaitingParts</c> DESCONTADO do prazo (NIVEIS §3.2).
    ///
    /// <para>
    /// Sem o desconto, a métrica mediria o fornecedor de peça e não a pessoa — e seria a primeira
    /// coisa que a equipe apontaria como injusta, com razão. O tempo de espera sai do
    /// <c>ServiceOrderStatusHistory</c>: cada trecho que COMEÇA em <c>WaitingParts</c> vale até a
    /// transição seguinte (ou até a entrega, quando a OS foi entregue direto da espera).
    /// </para>
    /// </summary>
    private async Task<Dictionary<Guid, Prazo>> MedirPrazoAsync(
        Guid tenantId, List<OrdemDaPessoa> ordens, CancellationToken ct)
    {
        var comPrazo = ordens.Where(o => o.PrazoPrometido is not null).ToList();
        if (comPrazo.Count == 0) return new();

        var osIds = comPrazo.Select(o => o.Id).Distinct().ToArray();

        var historico = await _db.ServiceOrderStatusHistory.AsNoTracking()
            .Where(h => h.TenantId == tenantId && osIds.Contains(h.ServiceOrderId))
            .Select(h => new { h.ServiceOrderId, h.ToStatus, h.At })
            .ToListAsync(ct);

        var porOs = historico
            .GroupBy(h => h.ServiceOrderId)
            .ToDictionary(g => g.Key, g => g.OrderBy(h => h.At).Select(h => (h.ToStatus, h.At)).ToList());

        var saida = new Dictionary<Guid, Prazo>();
        foreach (var ordem in comPrazo)
        {
            var espera = porOs.TryGetValue(ordem.Id, out var etapas)
                ? EsperandoPeca(etapas, ordem.EntregueEm)
                : TimeSpan.Zero;

            var prazoAjustado = ordem.PrazoPrometido!.Value + espera;
            var noPrazo = ordem.EntregueEm <= prazoAjustado;

            var atual = saida.TryGetValue(ordem.UsuarioId, out var p) ? p : new Prazo(0, 0, 0);
            saida[ordem.UsuarioId] = new Prazo(
                atual.NoPrazo + (noPrazo ? 1 : 0),
                atual.ComPrazo + 1,
                atual.MinutosEsperandoPeca + (int)Math.Round(espera.TotalMinutes, MidpointRounding.AwayFromZero));
        }

        return saida;
    }

    /// <summary>Soma dos trechos em que a OS esteve em "aguardando peças", já ordenados por data.</summary>
    private static TimeSpan EsperandoPeca(List<(ServiceOrderStatus Status, DateTime At)> etapas, DateTime entregueEm)
    {
        var total = TimeSpan.Zero;
        for (var i = 0; i < etapas.Count; i++)
        {
            if (etapas[i].Status != ServiceOrderStatus.WaitingParts) continue;
            var fim = i + 1 < etapas.Count ? etapas[i + 1].At : entregueEm;
            if (fim > etapas[i].At) total += fim - etapas[i].At;
        }
        return total;
    }

    // ───────────────────────── Formatação ─────────────────────────

    private static decimal Arredondar(decimal valor) => Math.Round(valor, 1, MidpointRounding.AwayFromZero);

    private static string Num(decimal valor) => valor.ToString("0.##", Ptbr);

    /// <summary>Minutos em "4 h 20 min" / "35 min" — é como a oficina lê tempo, não em 260 minutos.</summary>
    private static string Minutos(int minutos)
    {
        if (minutos < 60) return $"{minutos} min";
        var horas = minutos / 60;
        var resto = minutos % 60;
        return resto == 0 ? $"{horas} h" : $"{horas} h {resto} min";
    }
}
