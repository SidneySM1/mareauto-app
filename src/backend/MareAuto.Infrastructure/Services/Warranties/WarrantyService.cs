using MareAuto.Domain.Abstractions;
using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;
using MareAuto.Domain.Events;
using MareAuto.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace MareAuto.Infrastructure.Services.Warranties;

/// <summary>
/// Garantia por item (GAR-01/GAR-02; RN-27/RN-28). Quatro responsabilidades, nesta ordem de
/// importância para a oficina:
/// <list type="number">
///   <item><b>Gerar na entrega</b> — na T26, cada item aprovado e feito vira uma
///   <c>ServiceWarranty</c> com prazo e km próprios. É o registro que a recepção consulta quando o
///   cliente liga dizendo "o barulho voltou";</item>
///   <item><b>Acionar</b> — o retorno em garantia liga a garantia original à OS nova e avisa a
///   gerência e o mecânico que fez o serviço (<c>warranty.claimed</c>);</item>
///   <item><b>Expirar</b> — por data OU por km, o que vier primeiro;</item>
///   <item><b>Editar e anular</b> — prazo, km, termos, e a anulação com motivo obrigatório.</item>
/// </list>
///
/// NADA AQUI DÁ COMMIT (ver <see cref="IWarrantyService"/>): os métodos mexem no contexto e
/// enfileiram eventos; quem chama persiste. É isso que permite a geração acontecer DENTRO da
/// transação da entrega — se a entrega voltar atrás, a garantia volta com ela.
/// </summary>
public sealed class WarrantyService : IWarrantyService
{
    /// <summary>Dias padrão quando nem o item nem o tenant definem (o mesmo de <c>TenantSettings</c>).</summary>
    public const int DiasPadraoDeSeguranca = 90;

    /// <summary>
    /// Janela de "expirando": 15 dias (NOTIFICACOES §3 <c>warranty.expiring</c>; REQUISITOS LEM-01).
    /// É a mesma para a aba Expirando de TELAS §3.21 e para o lembrete — se fossem diferentes, a
    /// oficina veria na tela um aviso que o cliente não recebeu, ou o contrário.
    /// </summary>
    public const int JanelaDeAvisoEmDias = 15;

    /// <summary>Teto por varredura do job de expiração: uma oficina não tem mais que isto vencendo junto.</summary>
    private const int TetoPorVarredura = 500;

    private readonly AppDbContext _db;
    private readonly IActivityLogger _log;
    private readonly IGarantiaQuotePort _orcamento;
    private readonly ILogger<WarrantyService> _logger;

    /// <summary>
    /// O relógio, INJETADO — e isso não é zelo teórico.
    ///
    /// <para>
    /// <c>AVencerAsync</c> usava <c>DateTime.UtcNow</c> direto enquanto o job que a chama
    /// (<c>WarrantyExpiringJob</c>) respeitava um <c>TimeProvider</c>. O teste fixava o tempo em
    /// 06/12/2026 e criava uma garantia vencendo em 15/12: o job via o tempo falso, o serviço via
    /// o de verdade, e os dois concordavam enquanto o mundo estivesse antes de 15/12.
    /// </para>
    ///
    /// <para>
    /// Em 21/12/2026 o teste começou a falhar SOZINHO, sem ninguém tocar no código — para o
    /// relógio real a garantia já tinha vencido e <c>EndsAt &gt;= hoje</c> a excluía. Teste que
    /// quebra com a passagem do tempo não aponta para o defeito; ele parece defeito de quem mexeu
    /// por último.
    /// </para>
    /// </summary>
    private readonly TimeProvider _relogio;

    public WarrantyService(AppDbContext db, IActivityLogger log, IGarantiaQuotePort orcamento,
        ILogger<WarrantyService> logger, TimeProvider? relogio = null)
    {
        _db = db;
        _log = log;
        _orcamento = orcamento;
        _logger = logger;
        _relogio = relogio ?? TimeProvider.System;
    }

    /// <summary>Hoje, pelo relógio injetado.</summary>
    private DateOnly Hoje() => DateOnly.FromDateTime(_relogio.GetUtcNow().UtcDateTime);

    // ═════════════════════════════ 1. Geração em T26 ═════════════════════════════

    public async Task<IReadOnlyList<ServiceWarranty>> GerarDaEntregaAsync(Guid tenantId, Guid osId,
        Guid? atorId, string? atorNome, CancellationToken ct)
    {
        var os = await _db.ServiceOrders.IgnoreQueryFilters()
            .FirstOrDefaultAsync(o => o.Id == osId && o.TenantId == tenantId, ct);
        if (os is null) return [];

        // Entregue é pré-requisito: a garantia começa a contar da entrega, e sem DeliveredAt não há
        // data de início. Chamada antes da hora (OS em execução) devolve vazio em vez de inventar.
        if (os.DeliveredAt is null) return [];

        var itens = await _orcamento.ItensParaGarantiaAsync(tenantId, osId, ct);
        if (itens.Count == 0)
        {
            if (!_orcamento.OrcamentoDisponivel)
                _logger.LogWarning("OS {OsId} entregue sem gerar garantia: as tabelas do módulo orcamento não existem.", osId);
            return [];
        }

        var settings = await SettingsAsync(tenantId, ct);
        var veiculo = await _db.Vehicles.IgnoreQueryFilters()
            .FirstOrDefaultAsync(v => v.Id == os.VehicleId && v.TenantId == tenantId, ct);

        var inicio = DateOnly.FromDateTime(os.DeliveredAt.Value);
        var kmInicial = os.MileageOut ?? veiculo?.CurrentMileage ?? 0;

        var idsDosItens = itens.Select(i => i.QuoteItemId).ToList();
        var existentes = await _db.ServiceWarranties.IgnoreQueryFilters()
            .Where(g => g.TenantId == tenantId && idsDosItens.Contains(g.QuoteItemId))
            .ToListAsync(ct);

        var resultado = new List<ServiceWarranty>();
        var criadas = 0;

        foreach (var item in itens)
        {
            var dias = item.WarrantyDays ?? settings.DefaultWarrantyDays;
            var km = item.WarrantyKm ?? settings.DefaultWarrantyKm;

            // Zero em dias E em km = item sem garantia (peça trazida pelo cliente, por exemplo).
            // Não se cria registro vazio: a lista de garantias é o que a oficina HONRA.
            if (dias <= 0 && km <= 0) continue;

            var garantia = existentes.FirstOrDefault(g => g.QuoteItemId == item.QuoteItemId);
            if (garantia is null)
            {
                garantia = new ServiceWarranty
                {
                    TenantId = tenantId,
                    ServiceOrderId = os.Id,
                    QuoteItemId = item.QuoteItemId,
                    VehicleId = os.VehicleId,
                    CustomerId = os.CustomerId,
                    Status = WarrantyStatus.Active,
                };
                _db.ServiceWarranties.Add(garantia);
                criadas++;
            }
            // Garantia anulada pela oficina ou já acionada é decisão tomada: a reentrega (T28) não a
            // desfaz. Só o prazo/km de uma garantia viva é recalculado.
            else if (garantia.Status is WarrantyStatus.Void or WarrantyStatus.Claimed)
            {
                resultado.Add(garantia);
                continue;
            }

            garantia.Description = Corta(item.Descricao, 200) ?? "Serviço";
            garantia.StartsAt = inicio;
            garantia.StartKm = kmInicial;
            garantia.EndsAt = dias > 0 ? inicio.AddDays(dias) : null;
            garantia.EndKm = km > 0 ? kmInicial + km : null;
            garantia.Status = WarrantyStatus.Active;
            // Prazo novo é aviso novo: reentregar e estender têm de poder avisar o cliente de novo.
            garantia.ExpiringNotifiedAt = null;

            resultado.Add(garantia);
        }

        if (resultado.Count > 0)
        {
            _log.Log(tenantId, atorId, atorNome ?? "Sistema", GarantiaEventKeys.EntidadeGarantia, os.Id, "garantia.gerada",
                new
                {
                    osId = os.Id,
                    osNumero = os.Number,
                    quantidade = resultado.Count,
                    criadas,
                    atualizadas = resultado.Count - criadas,
                    inicio,
                    kmInicial,
                });
        }

        return resultado;
    }

    // ═════════════════════════════ 2. Acionamento (RN-28) ═════════════════════════════

    public async Task<(IReadOnlyList<ServiceWarranty> Garantias, GarantiaErro? Erro)> RegistrarRetornoAsync(
        Guid tenantId, Guid osDeRetornoId, IReadOnlyCollection<Guid>? garantiaIds,
        Guid? atorId, string? atorNome, CancellationToken ct)
    {
        var retorno = await _db.ServiceOrders.IgnoreQueryFilters().AsNoTracking()
            .FirstOrDefaultAsync(o => o.Id == osDeRetornoId && o.TenantId == tenantId, ct);
        if (retorno is null)
            return ([], new GarantiaErro(CodigosDeGarantia.NaoEncontrado, "OS de retorno não encontrada."));

        if (retorno.WarrantyOfServiceOrderId is not { } originalId)
            return ([], new GarantiaErro(CodigosDeGarantia.OperacaoInvalida,
                "Esta OS não é um retorno em garantia. Abra o retorno pela OS original, em Garantias."));

        var original = await _db.ServiceOrders.IgnoreQueryFilters().AsNoTracking()
            .FirstOrDefaultAsync(o => o.Id == originalId && o.TenantId == tenantId, ct);

        var candidatas = await _db.ServiceWarranties
            .Where(g => g.TenantId == tenantId && g.ServiceOrderId == originalId)
            .OrderBy(g => g.EndsAt)
            .ToListAsync(ct);

        if (garantiaIds is { Count: > 0 })
        {
            var pedidas = garantiaIds.ToHashSet();
            var desconhecida = pedidas.Except(candidatas.Select(g => g.Id)).Any();
            if (desconhecida)
                return ([], new GarantiaErro(CodigosDeGarantia.Validacao,
                    "Selecione garantias da OS original deste retorno."));
            candidatas = candidatas.Where(g => pedidas.Contains(g.Id)).ToList();
        }

        // Só garantia VIGENTE e SEM retorno em andamento é acionável: expirada, anulada, já acionada
        // ou já apontando para outro retorno aberto não entra — e se nada sobrar, o certo é dizer
        // isso, não gravar um retorno sem garantia por trás.
        var acionaveis = candidatas
            .Where(g => g.Status == WarrantyStatus.Active && g.ClaimedInServiceOrderId is null)
            .ToList();

        var jaLigadas = candidatas.Where(g => g.ClaimedInServiceOrderId == osDeRetornoId).ToList();
        if (acionaveis.Count == 0)
            return (jaLigadas, jaLigadas.Count > 0
                ? null // idempotente: já estava acionada por este mesmo retorno
                : new GarantiaErro(CodigosDeGarantia.OperacaoInvalida,
                    "Nenhuma garantia vigente para acionar nesta OS. Confira a lista em Garantias — pode ter vencido, " +
                    "sido anulada ou já estar com outro retorno em andamento."));

        foreach (var garantia in acionaveis)
        {
            garantia.ClaimedInServiceOrderId = osDeRetornoId;
            _log.Log(tenantId, atorId, atorNome ?? "Sistema", GarantiaEventKeys.EntidadeGarantia, garantia.Id,
                "garantia.acionada",
                new
                {
                    osOriginalId = originalId,
                    osOriginalNumero = original?.Number,
                    osDeRetornoId,
                    osDeRetornoNumero = retorno.Number,
                    item = garantia.Description,
                },
                highlight: true);
        }

        // UM evento por acionamento, e não um por garantia: o canal de `warranty.claimed` é só o sino
        // (NOTIFICACOES §3) e o texto fala da OS, não do item — três itens cobertos virariam três
        // avisos idênticos. O dedupe "1×/garantia" continua valendo, ancorado na garantia que vence
        // primeiro; as demais ficam marcadas e o job não republica.
        var veiculo = await _db.Vehicles.IgnoreQueryFilters().AsNoTracking()
            .FirstOrDefaultAsync(v => v.Id == retorno.VehicleId && v.TenantId == tenantId, ct);

        _db.AddEvent(new WarrantyClaimedEvent(
            acionaveis[0],
            osDeRetornoNumero: retorno.Number,
            osOriginalNumero: original?.Number ?? 0,
            veiculo: DescricaoDoVeiculo(veiculo),
            mecanicoOriginalId: original?.LeadMechanicId));

        return ([.. acionaveis, .. jaLigadas], null);
    }

    public async Task<int> ConcluirAcionamentosAsync(Guid tenantId, CancellationToken ct)
    {
        var pendentes = await _db.ServiceWarranties
            .Where(g => g.TenantId == tenantId
                        && g.Status == WarrantyStatus.Active
                        && g.ClaimedInServiceOrderId != null)
            .Take(TetoPorVarredura)
            .ToListAsync(ct);
        if (pendentes.Count == 0) return 0;

        var osIds = pendentes.Select(g => g.ClaimedInServiceOrderId!.Value).Distinct().ToList();
        var entregues = await _db.ServiceOrders.IgnoreQueryFilters().AsNoTracking()
            .Where(o => o.TenantId == tenantId && osIds.Contains(o.Id) && o.Status == ServiceOrderStatus.Delivered)
            .Select(o => o.Id)
            .ToListAsync(ct);
        if (entregues.Count == 0) return 0;

        var mudadas = 0;
        foreach (var garantia in pendentes.Where(g => entregues.Contains(g.ClaimedInServiceOrderId!.Value)))
        {
            garantia.Status = WarrantyStatus.Claimed;
            mudadas++;
        }
        return mudadas;
    }

    // ═════════════════════════════ 3. Edição e anulação (API §12) ═════════════════════════════

    public async Task<(ServiceWarranty? Garantia, GarantiaErro? Erro)> AtualizarAsync(
        PedidoDeEdicaoDeGarantia pedido, CancellationToken ct)
    {
        var garantia = await _db.ServiceWarranties
            .FirstOrDefaultAsync(g => g.Id == pedido.GarantiaId && g.TenantId == pedido.TenantId, ct);
        if (garantia is null)
            return (null, new GarantiaErro(CodigosDeGarantia.NaoEncontrado, "Garantia não encontrada."));

        if (pedido.RowVersion is { } esperada && RowVersion(garantia) is { } atual && atual != esperada)
            return (null, new GarantiaErro(CodigosDeGarantia.ConflitoEdicao,
                "Esta garantia foi alterada por outra pessoa. Recarregue a página e tente de novo."));

        // ── Anulação: o único status que a mão humana define (API §12) ───────────
        if (pedido.Status is { } novoStatus)
        {
            if (novoStatus != WarrantyStatus.Void)
                return (null, new GarantiaErro(CodigosDeGarantia.Validacao,
                    "Só é possível anular a garantia por aqui. Prazo e km são alterados nos campos de validade."));

            var motivo = Corta(pedido.Motivo, 120);
            if (string.IsNullOrWhiteSpace(motivo))
                return (null, new GarantiaErro(CodigosDeGarantia.Validacao,
                    "Informe o motivo da anulação — ele fica no histórico e é o que a oficina mostra ao cliente."));

            if (garantia.Status == WarrantyStatus.Claimed)
                return (null, new GarantiaErro(CodigosDeGarantia.OperacaoInvalida,
                    "Esta garantia já foi acionada em uma OS de retorno e não pode ser anulada."));

            var anterior = garantia.Status;
            garantia.Status = WarrantyStatus.Void;
            garantia.VoidReason = motivo;

            _log.Log(pedido.TenantId, pedido.AtorId, pedido.AtorNome ?? "Usuário",
                GarantiaEventKeys.EntidadeGarantia, garantia.Id, "garantia.anulada",
                new { de = anterior.ToString(), para = nameof(WarrantyStatus.Void), motivo, item = garantia.Description },
                highlight: true);

            return (garantia, null);
        }

        // ── Prazo, km e termos ───────────────────────────────────────────────────
        var antes = new { ateData = garantia.EndsAt, ateKm = garantia.EndKm, termos = garantia.Terms };

        if (pedido.LimparAteData) garantia.EndsAt = null;
        else if (pedido.AteData is { } ate)
        {
            if (ate < garantia.StartsAt)
                return (null, new GarantiaErro(CodigosDeGarantia.Validacao,
                    $"A validade não pode ser anterior à entrega ({garantia.StartsAt:dd/MM/yyyy})."));
            garantia.EndsAt = ate;
        }

        if (pedido.LimparAteKm) garantia.EndKm = null;
        else if (pedido.AteKm is { } ateKm)
        {
            if (ateKm < garantia.StartKm)
                return (null, new GarantiaErro(CodigosDeGarantia.Validacao,
                    $"O km de validade não pode ser menor que o km da entrega ({garantia.StartKm})."));
            garantia.EndKm = ateKm;
        }

        if (pedido.Termos is not null)
            garantia.Terms = Corta(pedido.Termos, 2000);

        if (garantia.EndsAt is null && garantia.EndKm is null)
            return (null, new GarantiaErro(CodigosDeGarantia.Validacao,
                "A garantia precisa de um limite: prazo, km, ou os dois."));

        // Estender revive: uma garantia que venceu e ganhou prazo novo volta a valer — é justamente
        // para isso que o gerente edita. Anulada e acionada não voltam (são decisão, não prazo).
        if (garantia.Status == WarrantyStatus.Expired)
        {
            var veiculo = await _db.Vehicles.IgnoreQueryFilters().AsNoTracking()
                .FirstOrDefaultAsync(v => v.Id == garantia.VehicleId && v.TenantId == pedido.TenantId, ct);
            if (!garantia.VenceuPorData(Hoje()) && !garantia.VenceuPorKm(veiculo?.CurrentMileage))
            {
                garantia.Status = WarrantyStatus.Active;
                garantia.ExpiringNotifiedAt = null;
            }
        }

        _log.Log(pedido.TenantId, pedido.AtorId, pedido.AtorNome ?? "Usuário",
            GarantiaEventKeys.EntidadeGarantia, garantia.Id, "garantia.editada",
            new
            {
                antes,
                depois = new { ateData = garantia.EndsAt, ateKm = garantia.EndKm, termos = garantia.Terms },
                status = garantia.Status.ToString(),
            },
            highlight: true);

        return (garantia, null);
    }

    // ═════════════════════════════ 4. Expiração (RN-27) ═════════════════════════════

    public async Task<int> ExpirarVencidasAsync(Guid tenantId, DateOnly hoje, CancellationToken ct)
    {
        // Candidatas: vigentes com algum limite já atingido por DATA, mais as que têm limite de km
        // (essas precisam do odômetro do veículo, que é comparado em memória).
        var vigentes = await _db.ServiceWarranties
            .Where(g => g.TenantId == tenantId
                        && g.Status == WarrantyStatus.Active
                        && ((g.EndsAt != null && g.EndsAt < hoje) || g.EndKm != null))
            .OrderBy(g => g.EndsAt)
            .Take(TetoPorVarredura)
            .ToListAsync(ct);
        if (vigentes.Count == 0) return 0;

        var veiculoIds = vigentes.Where(g => g.EndKm != null).Select(g => g.VehicleId).Distinct().ToList();
        var km = veiculoIds.Count == 0
            ? new Dictionary<Guid, int>()
            : await _db.Vehicles.IgnoreQueryFilters().AsNoTracking()
                .Where(v => v.TenantId == tenantId && veiculoIds.Contains(v.Id))
                .Select(v => new { v.Id, v.CurrentMileage })
                .ToDictionaryAsync(v => v.Id, v => v.CurrentMileage, ct);

        var expiradas = 0;
        foreach (var garantia in vigentes)
        {
            var kmAtual = km.TryGetValue(garantia.VehicleId, out var valor) ? valor : (int?)null;
            if (!garantia.DeveExpirar(hoje, kmAtual)) continue;

            garantia.Status = WarrantyStatus.Expired;
            expiradas++;
        }

        return expiradas;
    }

    // ═════════════════════════════ 5. A vencer (para `lembretes`) ═════════════════════════════

    public async Task<IReadOnlyList<GarantiaAVencer>> AVencerAsync(Guid tenantId, int dias, CancellationToken ct)
    {
        var hoje = Hoje();
        var limite = hoje.AddDays(Math.Max(0, dias));

        var garantias = await _db.ServiceWarranties.AsNoTracking()
            .Where(g => g.TenantId == tenantId
                        && g.Status == WarrantyStatus.Active
                        && g.ExpiringNotifiedAt == null
                        && g.EndsAt != null
                        && g.EndsAt >= hoje
                        && g.EndsAt <= limite)
            .OrderBy(g => g.EndsAt)
            .Take(TetoPorVarredura)
            .ToListAsync(ct);
        if (garantias.Count == 0) return [];

        var veiculoIds = garantias.Select(g => g.VehicleId).Distinct().ToList();
        var veiculos = await _db.Vehicles.IgnoreQueryFilters().AsNoTracking()
            .Where(v => v.TenantId == tenantId && veiculoIds.Contains(v.Id))
            .Select(v => new { v.Id, v.Brand, v.ModelFamily, v.Model, v.Plate })
            .ToListAsync(ct);

        return garantias.Select(g =>
        {
            var v = veiculos.FirstOrDefault(x => x.Id == g.VehicleId);
            var familia = string.IsNullOrWhiteSpace(v?.ModelFamily) ? v?.Model : v.ModelFamily;
            return new GarantiaAVencer(
                g,
                string.IsNullOrWhiteSpace(familia) ? "seu veículo" : familia!,
                v?.Plate,
                g.DiasParaVencer(hoje) ?? 0);
        }).ToList();
    }

    public async Task<int> MarcarAvisoDeVencimentoAsync(Guid tenantId, IReadOnlyCollection<Guid> garantiaIds, CancellationToken ct)
    {
        if (garantiaIds.Count == 0) return 0;
        var ids = garantiaIds.ToList();

        var garantias = await _db.ServiceWarranties
            .Where(g => g.TenantId == tenantId && ids.Contains(g.Id) && g.ExpiringNotifiedAt == null)
            .ToListAsync(ct);

        var agora = DateTime.UtcNow;
        foreach (var garantia in garantias)
            garantia.ExpiringNotifiedAt = agora;

        return garantias.Count;
    }

    // ═════════════════════════════ Utilitários ═════════════════════════════

    public uint? RowVersion(ServiceWarranty garantia)
    {
        if (!_db.Database.IsNpgsql()) return null;
        try { return _db.Entry(garantia).Property<uint>("xmin").CurrentValue; }
        catch (InvalidOperationException) { return null; }
    }

    /// <summary>"Civic" (família) — o que o cliente chama de "meu carro"; cai no modelo completo se faltar.</summary>
    public static string DescricaoDoVeiculo(Vehicle? v)
    {
        if (v is null) return "seu veículo";
        var familia = string.IsNullOrWhiteSpace(v.ModelFamily) ? v.Model : v.ModelFamily;
        return string.IsNullOrWhiteSpace(familia) ? "seu veículo" : familia;
    }

    private async Task<TenantSettings> SettingsAsync(Guid tenantId, CancellationToken ct) =>
        await _db.TenantSettings.IgnoreQueryFilters().AsNoTracking()
            .FirstOrDefaultAsync(s => s.TenantId == tenantId, ct)
        ?? new TenantSettings { TenantId = tenantId, DefaultWarrantyDays = DiasPadraoDeSeguranca };

    private static string? Corta(string? valor, int max)
    {
        if (string.IsNullOrWhiteSpace(valor)) return null;
        var limpo = valor.Trim();
        return limpo.Length <= max ? limpo : limpo[..max];
    }
}
