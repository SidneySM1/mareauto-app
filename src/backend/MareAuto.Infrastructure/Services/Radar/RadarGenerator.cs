using MareAuto.Domain.Abstractions;
using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;
using MareAuto.Domain.Events;
using MareAuto.Infrastructure.Data;
using MareAuto.Infrastructure.Services.Common;
using MareAuto.Infrastructure.Services.Maintenance;
using MareAuto.Infrastructure.Services.Niveis;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace MareAuto.Infrastructure.Services.Radar;

/// <summary>
/// O LOTE do Radar (IA.md §9 passos 3 a 9): recalcula o plano preventivo, monta o universo, avalia
/// as 23 regras, pontua, seleciona, escreve o texto e grava a fila — tudo numa passada, por tenant.
///
/// É chamado de três lugares, e a diferença entre eles é só "usa IA?" e "quantas?":
/// <list type="bullet">
///   <item><c>RadarWorker</c> às <c>RadarBatchHour</c> (03:00): lote completo, com IA;</item>
///   <item><c>POST /api/radar/gerar</c> ("Gerar mais agora", até 3×/dia): lote curto, com IA;</item>
///   <item>refil de <c>GET /api/radar/fila</c> quando a fila cai abaixo de 10: SEM IA, porque tem
///   uma pessoa esperando a tela abrir — o texto nasce do fallback e o worker melhora depois
///   (<see cref="MelhorarTextosAsync"/>). Uma fila cheia com texto de template é melhor que uma
///   tela vazia esperando o KyLLM.</item>
/// </list>
/// </summary>
public sealed class RadarGenerator
{
    /// <summary>Piso da fila visível que dispara o refil (DOMINIO §5.4 item 4).</summary>
    public const int MinimoNaFila = 10;

    /// <summary>Quantas sugestões o refil cria de uma vez.</summary>
    public const int TamanhoDoRefil = 10;

    /// <summary>Quantos textos de fallback o worker troca por texto de IA em cada passada.</summary>
    public const int TextosPorPassada = 10;

    /// <summary>Quantos lotes manuais por dia (RAD-01: "Gerar mais agora" até 3×/dia).</summary>
    public const int GeracoesManuaisPorDia = 3;

    /// <summary>
    /// Quantos veículos avaliar por sugestão pedida. O universo tem muito mais candidato do que
    /// sugestão (a maioria não tem sinal nenhum), então pedir 30 exige olhar bem mais que 30.
    /// </summary>
    public const int VeiculosPorVaga = 8;

    private readonly AppDbContext _db;
    private readonly RadarDataLoader _dados;
    private readonly RadarSignalEvaluator _avaliador;
    private readonly RadarScorer _pontuador;
    private readonly RadarSelector _seletor;
    private readonly RadarTextService _textos;
    private readonly IMaintenancePlanCalculator _plano;
    private readonly IUnitOfWork _uow;
    private readonly IActivityLogger _log;
    private readonly ILogger<RadarGenerator> _logger;
    private readonly TimeProvider _relogio;
    private readonly ITierReader _niveis;

    public RadarGenerator(AppDbContext db, RadarDataLoader dados, RadarSignalEvaluator avaliador,
        RadarScorer pontuador, RadarSelector seletor, RadarTextService textos,
        IMaintenancePlanCalculator plano, IUnitOfWork uow, IActivityLogger log,
        ILogger<RadarGenerator> logger, TimeProvider? relogio = null, ITierReader? niveis = null)
    {
        _db = db;
        _dados = dados;
        _avaliador = avaliador;
        _pontuador = pontuador;
        _seletor = seletor;
        _textos = textos;
        _plano = plano;
        _uow = uow;
        _log = log;
        _logger = logger;
        _relogio = relogio ?? TimeProvider.System;
        // Porta de leitura dos níveis, parâmetro OPCIONAL de propósito: o container injeta a
        // implementação real quando o módulo `niveis` está na árvore e, sem ele, o valor padrão
        // (`null`) vira a porta NEUTRA, que não concede nada. É por isso que o `Add<Modulo>()` que
        // registra este serviço NÃO chama `AddNiveisClienteNeutro()`/`AddNiveisEquipeNeutro()`: o
        // `Add` do módulo de níveis roda DEPOIS no Program.cs, e um `TryAdd` da neutra aqui entraria
        // primeiro e venceria (no lado cliente a porta real também entra com `TryAdd`), desligando o
        // efeito sem erro nenhum — o pior tipo de falha.
        _niveis = niveis ?? new TierReaderNeutro();
    }

    /// <summary>
    /// Gera um lote. <paramref name="recalcularPlano"/> é verdadeiro no lote da madrugada (passo 3
    /// do pipeline) e falso no refil, que não pode pagar o recálculo do tenant inteiro com uma
    /// pessoa esperando.
    /// </summary>
    public async Task<RadarLoteGerado> GerarAsync(Guid tenantId, int limite, bool usarIa,
        Guid? atorId = null, string? atorNome = null, bool recalcularPlano = true, CancellationToken ct = default)
    {
        var agora = _relogio.GetUtcNow().UtcDateTime;
        var batchId = Guid.CreateVersion7();

        var tenant = await _db.Tenants.IgnoreQueryFilters().AsNoTracking()
            .FirstOrDefaultAsync(t => t.Id == tenantId, ct);
        var settings = await _db.TenantSettings.IgnoreQueryFilters().AsNoTracking()
            .FirstOrDefaultAsync(s => s.TenantId == tenantId, ct) ?? new TenantSettings { TenantId = tenantId };

        if (!settings.RadarEnabled) return RadarLoteGerado.Desligado(batchId);

        var fuso = tenant?.Timezone;
        var hoje = DateOnly.FromDateTime(FusoHorario.ParaLocal(agora, fuso));
        var oficina = tenant?.NomeExibicao ?? "a oficina";
        var alvo = Math.Clamp(limite, 1, 100);

        if (recalcularPlano)
        {
            // Passo 3 do pipeline: sem isto, um item que venceu pelo CALENDÁRIO (e não por km)
            // continuaria "Ok" e o Radar nasceria cego para ele.
            try { await _plano.RecalcularTenantAsync(tenantId, ct); }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.LogWarning(ex, "Radar: recálculo do plano preventivo falhou no tenant {TenantId}; seguindo com o plano atual.", tenantId);
            }
        }

        var contextos = await _dados.CarregarAsync(tenantId, hoje, settings, alvo * VeiculosPorVaga, ct);
        if (contextos.Count == 0)
        {
            _logger.LogInformation("Radar: nenhum veículo elegível no tenant {TenantId}.", tenantId);
            return RadarLoteGerado.Vazio(batchId);
        }

        var catalogo = await CatalogoPorTipoAsync(tenantId, ct);

        // Peso do nível por CLIENTE (NIVEIS §1.4), resolvido antes de pontuar: é a pontuação que
        // decide quem entra no lote, então o peso tem de existir aqui e não depois.
        var pesosDeNivel = new PesosDeNivel(_niveis, tenantId);

        var candidatos = new List<RadarCandidato>(contextos.Count);
        foreach (var ctx in contextos)
        {
            ct.ThrowIfCancellationRequested();

            var sinais = _avaliador.Avaliar(ctx);
            if (sinais.Count == 0) continue;

            var servicos = ServicosDosSinais(sinais, catalogo);
            var peso = await pesosDeNivel.DeAsync(ctx.Cliente.Id, ct);
            var pontuacao = _pontuador.Pontuar(ctx, sinais, servicos.Sum(s => s.Preco), batchId, peso);
            candidatos.Add(new RadarCandidato(ctx, sinais, pontuacao, servicos));
        }

        if (candidatos.Count == 0)
        {
            _logger.LogInformation("Radar: {Veiculos} veículos elegíveis no tenant {TenantId}, nenhum com sinal.", contextos.Count, tenantId);
            return RadarLoteGerado.Vazio(batchId);
        }

        var selecionados = _seletor.Selecionar(candidatos, alvo, batchId);
        var novas = new List<RadarSuggestion>(selecionados.Count);
        var modelo = usarIa ? await _textos.ModeloAsync(tenantId, ct) : null;
        var primeira = true;

        foreach (var candidato in selecionados)
        {
            ct.ThrowIfCancellationRequested();

            // Em série com 1 s entre chamadas (IA.md §0: o limite de 30/min é do workspace inteiro).
            if (usarIa && candidato.Contexto.Enviavel && !primeira)
                await Task.Delay(RadarTextService.IntervaloDoLote, _relogio, ct);
            primeira = false;

            var texto = await _textos.GerarAsync(candidato, tenantId, oficina, usarIa, ct);
            novas.Add(Montar(candidato, texto, tenantId, batchId, agora, settings, texto.Fallback ? null : modelo));
        }

        // ÚLTIMA CONFERÊNCIA, IMEDIATAMENTE ANTES DE GRAVAR.
        //
        // A lista de elegíveis foi calculada lá no começo, e entre lá e aqui passaram SEGUNDOS: a
        // geração de texto é serializada (1 s entre chamadas de IA), então um lote de 25 cartões
        // leva mais de 13 s. Nesse intervalo outro pedido pode ter ocupado os mesmos carros — um
        // segundo clique em "Gerar mais", o refil da fila, o job das 03:00.
        //
        // Sem isto, quem recebia a conta era o índice `ux_radar_viva_por_veiculo`, e o usuário via
        // "Erro interno no servidor" por ter clicado duas vezes (medido em 12/12/2026). O índice
        // continua lá como última linha de defesa, e o middleware agora traduz o que escapar em
        // 409; esta conferência é o que faz o caso normal nem chegar perto dele.
        //
        // `Add` devolvendo false serve a dois propósitos de uma vez: descarta quem já tem sugestão
        // viva no banco E qualquer repetição dentro do próprio lote.
        var ocupados = (await _db.RadarSuggestions.AsNoTracking()
                .Where(s => s.Status == RadarSuggestionStatus.Queued || s.Status == RadarSuggestionStatus.Snoozed)
                .Select(s => s.VehicleId)
                .ToListAsync(ct))
            .ToHashSet();

        var descartadas = novas.RemoveAll(s => !ocupados.Add(s.VehicleId));
        if (descartadas > 0)
            _logger.LogInformation(
                "Radar: {Descartadas} sugestão(ões) do lote {Lote} descartadas — o veículo ganhou sugestão viva enquanto o lote era montado.",
                descartadas, batchId);

        if (novas.Count == 0) return RadarLoteGerado.Vazio(batchId);

        _db.RadarSuggestions.AddRange(novas);

        var criticas = novas.Count(s => s.Priority == RadarPriority.Critical);
        _db.AddEvent(new RadarQueueReadyEvent(tenantId, batchId, novas.Count, criticas));

        _log.Log(tenantId, atorId, atorNome ?? ActivityLogger.AtorSistema, RadarEventKeys.EntidadeLote, batchId,
            "radar.lote_gerado",
            new
            {
                sugestoes = novas.Count,
                criticas,
                avaliados = contextos.Count,
                comSinal = candidatos.Count,
                comIa = novas.Count(s => !s.AiFallback),
                // Quantas subiram por peso de nível: é o que explica, depois, por que o cartão de um
                // cliente Ouro apareceu antes do de outro com o mesmo sinal.
                comPesoDeNivel = selecionados.Count(c => c.Pontuacao.PesoDoNivel > 0),
            });

        await _uow.CommitAsync(ct);

        _logger.LogInformation(
            "Radar: lote {Lote} do tenant {TenantId} com {Sugestoes} sugestões ({Criticas} críticas, {ComIa} com IA) de {Avaliados} veículos avaliados.",
            batchId, tenantId, novas.Count, criticas, novas.Count(s => !s.AiFallback), contextos.Count);

        return new RadarLoteGerado(batchId, novas.Count, criticas, contextos.Count, candidatos.Count, true);
    }

    /// <summary>
    /// Refil de DOMINIO §5.4 item 4: a fila visível caiu abaixo de <see cref="MinimoNaFila"/> e tem
    /// alguém com a tela aberta. Regras síncronas, texto de fallback, sem IA e sem recálculo.
    /// </summary>
    public Task<RadarLoteGerado> RefilarAsync(Guid tenantId, CancellationToken ct = default) =>
        GerarAsync(tenantId, TamanhoDoRefil, usarIa: false, recalcularPlano: false, ct: ct);

    /// <summary>
    /// Troca o texto de fallback por texto de IA nas sugestões que ainda estão na fila (passo 8 do
    /// pipeline, "IA em background substitui"). Roda no <c>RadarWorker</c>, fora do caminho da tela.
    /// </summary>
    public async Task<int> MelhorarTextosAsync(Guid tenantId, int maximo = TextosPorPassada, CancellationToken ct = default)
    {
        if (!_textos.IaDisponivel(tenantId)) return 0;

        var agora = _relogio.GetUtcNow().UtcDateTime;

        var tenant = await _db.Tenants.IgnoreQueryFilters().AsNoTracking().FirstOrDefaultAsync(t => t.Id == tenantId, ct);
        var settings = await _db.TenantSettings.IgnoreQueryFilters().AsNoTracking()
            .FirstOrDefaultAsync(s => s.TenantId == tenantId, ct) ?? new TenantSettings { TenantId = tenantId };
        if (!settings.RadarEnabled) return 0;

        var pendentes = await _db.RadarSuggestions
            .Where(s => s.Status == RadarSuggestionStatus.Queued && s.AiFallback && s.Sendable && s.ExpiresAt > agora)
            .OrderByDescending(s => s.Priority == RadarPriority.Critical)
            .ThenByDescending(s => s.Score)
            .Take(Math.Clamp(maximo, 1, 50))
            .ToListAsync(ct);

        if (pendentes.Count == 0) return 0;

        var hoje = DateOnly.FromDateTime(FusoHorario.ParaLocal(agora, tenant?.Timezone));
        var oficina = tenant?.NomeExibicao ?? "a oficina";
        var catalogo = await CatalogoPorTipoAsync(tenantId, ct);
        var modelo = await _textos.ModeloAsync(tenantId, ct);
        var pesos = new PesosDeNivel(_niveis, tenantId);
        var trocados = 0;

        foreach (var sugestao in pendentes)
        {
            ct.ThrowIfCancellationRequested();

            var ctx = await _dados.CarregarUmAsync(tenantId, sugestao.VehicleId, hoje, settings, ct);
            if (ctx is null) continue;

            var sinais = sugestao.Sinais();
            if (sinais.Count == 0) continue;

            var candidato = new RadarCandidato(ctx, sinais,
                _pontuador.Pontuar(ctx, sinais, 0m, sugestao.BatchId, await pesos.DeAsync(ctx.Cliente.Id, ct)),
                ServicosDosSinais(sinais, catalogo));

            var texto = await _textos.GerarAsync(candidato, tenantId, oficina, usarIa: true, ct);
            if (texto.Fallback) continue;

            sugestao.Headline = Cortar(texto.Headline, RadarSuggestion.TamanhoHeadline);
            sugestao.Body = texto.Body;
            sugestao.MessagePreview = texto.MessagePreview;
            if (texto.ServicoIds.Length > 0) sugestao.SuggestedServiceIds = texto.ServicoIds;
            sugestao.AiFallback = false;
            sugestao.AiModel = modelo;
            sugestao.AiTokens = texto.Tokens;
            trocados++;

            await Task.Delay(RadarTextService.IntervaloDoLote, _relogio, ct);
        }

        if (trocados > 0) await _db.SaveChangesAsync(ct);
        return trocados;
    }

    /// <summary>Quantos lotes manuais o tenant já pediu hoje (teto de 3×/dia de RAD-01).</summary>
    public async Task<int> GeracoesManuaisDeHojeAsync(Guid tenantId, DateTime inicioDoDiaUtc, CancellationToken ct)
    {
        var lotes = await _db.ActivityLogs.AsNoTracking()
            .Where(a => a.TenantId == tenantId && a.Action == "radar.lote_gerado"
                        && a.ActorId != null && a.At >= inicioDoDiaUtc)
            .CountAsync(ct);
        return lotes;
    }

    /// <summary>Serviços do catálogo ligados aos tipos de manutenção dos sinais (sem repetir).</summary>
    public static List<RadarServicoSugerido> ServicosDosSinais(IReadOnlyList<RadarSignal> sinais,
        IReadOnlyDictionary<Guid, RadarServicoSugerido> catalogoPorTipo)
    {
        var servicos = new List<RadarServicoSugerido>();
        foreach (var sinal in sinais)
        {
            if (sinal.MaintenanceTypeId is not { } tipoId) continue;
            if (!catalogoPorTipo.TryGetValue(tipoId, out var servico)) continue;
            if (servicos.Any(s => s.Id == servico.Id)) continue;
            servicos.Add(servico);
        }
        return servicos;
    }

    /// <summary>
    /// Um serviço por tipo de manutenção: o mais usado (<c>UsageCount</c>) entre os ativos. É o que
    /// a oficina de fato vende para aquele item, e não o primeiro da ordem alfabética.
    /// </summary>
    public async Task<Dictionary<Guid, RadarServicoSugerido>> CatalogoPorTipoAsync(Guid tenantId, CancellationToken ct)
    {
        var itens = await _db.ServiceCatalogItems.AsNoTracking()
            .Where(s => s.TenantId == tenantId && s.IsActive && s.MaintenanceTypeId != null)
            .Select(s => new { s.Id, s.Name, s.Price, s.MaintenanceTypeId, s.UsageCount })
            .ToListAsync(ct);

        return itens
            .GroupBy(s => s.MaintenanceTypeId!.Value)
            .ToDictionary(
                g => g.Key,
                g =>
                {
                    var melhor = g.OrderByDescending(s => s.UsageCount).ThenBy(s => s.Name).First();
                    return new RadarServicoSugerido(melhor.Id, melhor.Name, melhor.Price, g.Key);
                });
    }

    private static RadarSuggestion Montar(RadarCandidato candidato, RadarTexto texto, Guid tenantId,
        Guid batchId, DateTime agora, TenantSettings settings, string? modelo)
    {
        var ctx = candidato.Contexto;
        var sugestao = new RadarSuggestion
        {
            TenantId = tenantId,
            VehicleId = ctx.Veiculo.Id,
            CustomerId = ctx.Cliente.Id,
            BatchId = batchId,
            GeneratedAt = agora,
            Score = candidato.Pontuacao.Total,
            Headline = Cortar(texto.Headline, RadarSuggestion.TamanhoHeadline),
            Body = texto.Body,
            MessagePreview = texto.MessagePreview,
            SuggestedServiceIds = texto.ServicoIds.Length > 0
                ? texto.ServicoIds
                : candidato.ServicosSugeridos.Select(s => s.Id).ToArray(),
            EstimatedKm = ctx.KmProjetado,
            KmEstimated = ctx.KmEstimado,
            Sendable = ctx.Enviavel,
            AiModel = modelo,
            AiTokens = texto.Tokens,
            AiFallback = texto.Fallback,
            Status = RadarSuggestionStatus.Queued,
            ExpiresAt = agora.AddDays(Math.Max(settings.RadarSuggestionTtlDays, 1)),
        };

        // DefinirSinais também deriva Priority (maior faixa) — é o único lugar que escreve a faixa.
        sugestao.DefinirSinais(candidato.Sinais);
        return sugestao;
    }

    private static string Cortar(string texto, int limite) =>
        texto.Length <= limite ? texto : texto[..(limite - 1)].TrimEnd() + "…";
}

/// <summary>
/// O que o lote produziu. <paramref name="Rodou"/> é falso quando o módulo está desligado — quem
/// chamou precisa distinguir "não gerou nada" de "não deveria ter rodado".
/// </summary>
/// <param name="BatchId">Lote.</param>
/// <param name="Geradas">Sugestões criadas.</param>
/// <param name="Criticas">Quantas são Críticas.</param>
/// <param name="Avaliados">Veículos elegíveis avaliados.</param>
/// <param name="ComSinal">Quantos tinham ao menos um sinal.</param>
/// <param name="Rodou">O lote foi executado.</param>
public sealed record RadarLoteGerado(Guid BatchId, int Geradas, int Criticas, int Avaliados, int ComSinal, bool Rodou)
{
    public static RadarLoteGerado Vazio(Guid batchId) => new(batchId, 0, 0, 0, 0, true);
    public static RadarLoteGerado Desligado(Guid batchId) => new(batchId, 0, 0, 0, 0, false);
}

/// <summary>
/// "Peso no Radar" por cliente, lido UMA vez por cliente dentro de um lote (NIVEIS §1.4).
///
/// <para>
/// Existe por causa de duas coisas desta base:
/// <list type="number">
///   <item><b>O lote avalia o universo inteiro</b> — <c>alvo × 8</c> veículos — e vários veículos são
///     do mesmo cliente. Sem memória, a frota de oito carros pagaria oito leituras iguais.</item>
///   <item><b><c>ITierReader</c> não tem sobrecarga de lista para BENEFÍCIOS</b> (só para o selo), e a
///     porta é de outro dono. Então o melhor possível aqui é "uma leitura por cliente distinto, e
///     ZERO quando o módulo está desligado" — que é o caso comum, porque o módulo nasce desligado.
///     A sobrecarga em lote está pedida no relatório de entrega.</item>
/// </list>
/// </para>
/// </summary>
internal sealed class PesosDeNivel
{
    private readonly ITierReader _niveis;
    private readonly Guid _tenantId;
    private readonly Dictionary<Guid, int> _cache = [];
    private bool? _ligado;

    public PesosDeNivel(ITierReader niveis, Guid tenantId)
    {
        _niveis = niveis;
        _tenantId = tenantId;
    }

    public async Task<int> DeAsync(Guid clienteId, CancellationToken ct)
    {
        _ligado ??= await _niveis.LigadoAsync(_tenantId, ct);
        if (_ligado is false) return 0;

        if (_cache.TryGetValue(clienteId, out var peso)) return peso;

        var beneficios = await _niveis.BeneficiosAsync(_tenantId, clienteId, ct);
        _cache[clienteId] = beneficios.PesoRadar;
        return beneficios.PesoRadar;
    }
}
