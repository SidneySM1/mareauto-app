using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;
using MareAuto.Infrastructure.Data;
using MareAuto.Infrastructure.Services.Maintenance;
using Microsoft.EntityFrameworkCore;

namespace MareAuto.Infrastructure.Services.Radar;

/// <summary>
/// O UNIVERSO do Radar (DOMINIO §5.1 e IA.md §9 passos 4–5): quais veículos podem ser sugeridos
/// hoje e, para os que podem, todos os dados que as 23 regras precisam — carregados em consultas
/// POR LOTE, não uma por veículo.
///
/// As sete exclusões de §5.1 são feitas em SQL, antes de carregar qualquer detalhe, porque é aí que
/// a conta fica grande: numa oficina com 3.000 veículos, quase todos estão excluídos por cooldown
/// ou por já terem sugestão ativa, e trazer o histórico de todos para descartar em memória seria
/// desperdício puro. As exclusões 1 a 5 e o teto de marketing viram <c>WHERE NOT EXISTS</c>; a 6
/// (sinal com "não se aplica" recente) é por SINAL e entra como lista de códigos descartados; a 7
/// (um veículo por cliente) é da seleção.
/// </summary>
public sealed class RadarDataLoader
{
    /// <summary>
    /// Teto de veículos avaliados num lote. Protege o tick da madrugada numa base grande sem
    /// prejudicar ninguém: a ordem é "quem está há mais tempo sem sugestão primeiro", então o resto
    /// entra nos lotes dos dias seguintes em vez de nunca aparecer.
    /// </summary>
    public const int MaximoDeVeiculosPorLote = 1_200;

    /// <summary>Cooldown por SINAL do "não se aplica" (DOMINIO §5.1 item 6).</summary>
    public const int DiasDeSinalDescartado = 180;

    /// <summary>Janela de "cliente não respondeu ao marketing" da penalidade de §5.3.</summary>
    public const int DiasDeMarketingSemResposta = 90;

    /// <summary>Janela do NPS recente (penalidade e pedido de avaliação).</summary>
    public const int DiasDeNpsRecente = 60;

    private readonly AppDbContext _db;
    private readonly IMaintenancePlanCalculator _plano;
    private readonly TimeProvider _relogio;

    /// <summary>
    /// O relógio vem de fora como no resto do Radar. Ler <c>DateTime.UtcNow</c> aqui dentro
    /// furava a costura: o gerador recebia um relógio fixo e o carregador continuava no relógio
    /// real, então as janelas (cooldown, teto semanal de marketing) eram medidas contra OUTRA
    /// hora. O teste do teto semanal passou dois dias e quebrou no terceiro, sem nada mudar no
    /// código — que é como esse tipo de furo aparece.
    /// </summary>
    public RadarDataLoader(AppDbContext db, IMaintenancePlanCalculator plano, TimeProvider? relogio = null)
    {
        _db = db;
        _plano = plano;
        _relogio = relogio ?? TimeProvider.System;
    }

    /// <summary>
    /// Candidatos elegíveis com todo o contexto carregado. <paramref name="limiteDeVeiculos"/>
    /// recorta o trabalho (refil pede poucos).
    /// </summary>
    public async Task<IReadOnlyList<RadarVeiculoContexto>> CarregarAsync(Guid tenantId, DateOnly hoje,
        TenantSettings settings, int limiteDeVeiculos, CancellationToken ct)
    {
        var agora = _relogio.GetUtcNow().UtcDateTime;
        var elegiveis = await IdsElegiveisAsync(tenantId, hoje, settings, agora, limiteDeVeiculos, ct);
        if (elegiveis.Count == 0) return [];

        var veiculos = await _db.Vehicles.AsNoTracking()
            .Where(v => elegiveis.Contains(v.Id))
            .ToListAsync(ct);

        var clienteIds = veiculos.Select(v => v.CustomerId).Distinct().ToList();
        var clientes = await _db.Customers.AsNoTracking()
            .Where(c => clienteIds.Contains(c.Id))
            .ToDictionaryAsync(c => c.Id, ct);

        var planos = await PlanosAsync(tenantId, elegiveis, ct);
        var checklists = await ChecklistsAsync(tenantId, elegiveis, ct);
        var recusados = await RecusadosAsync(tenantId, elegiveis, hoje, ct);
        var garantias = await GarantiasAsync(elegiveis, hoje, ct);
        var registros = await RegistrosAsync(elegiveis, ct);
        var ordens = await OrdensEntreguesAsync(elegiveis, ct);
        var descartados = await SinaisDescartadosAsync(elegiveis, agora, ct);
        var contatos = await UltimoContatoAsync(clienteIds, ct);
        var pesquisas = await PesquisasAsync(clienteIds, agora, ct);
        var semResposta = await MarketingSemRespostaAsync(clienteIds, agora, ct);

        var googleConfigurado = !string.IsNullOrWhiteSpace(settings.GoogleReviewUrl);
        var contextos = new List<RadarVeiculoContexto>(veiculos.Count);

        foreach (var veiculo in veiculos)
        {
            ct.ThrowIfCancellationRequested();
            if (!clientes.TryGetValue(veiculo.CustomerId, out var cliente)) continue;

            var projecao = await _plano.ProjetarAsync(tenantId, veiculo.Id, ct);
            var pesquisa = pesquisas.GetValueOrDefault(cliente.Id);

            contextos.Add(new RadarVeiculoContexto(
                veiculo,
                cliente,
                hoje,
                projecao.KmProjetado > 0 ? projecao.KmProjetado : veiculo.CurrentMileage,
                // "cerca de" só quando a projeção andou além do odômetro gravado.
                projecao.KmProjetado > veiculo.CurrentMileage,
                planos.GetValueOrDefault(veiculo.Id) ?? [],
                checklists.GetValueOrDefault(veiculo.Id) ?? [],
                recusados.GetValueOrDefault(veiculo.Id) ?? [],
                garantias.GetValueOrDefault(veiculo.Id) ?? [],
                registros.GetValueOrDefault(veiculo.Id) ?? [],
                ordens.GetValueOrDefault(veiculo.Id) ?? [],
                // TryGetValue, e NÃO GetValueOrDefault: `DateOnly` é tipo de VALOR, e o default dele
                // é 01/01/0001. Com GetValueOrDefault, todo cliente sem histórico de mensagem virava
                // "sem contato há 2025 anos" e ganhava um `relationship_touch` — sugestão errada para
                // a base inteira de uma oficina nova. O teste do lote sem sinal é o que pegou isso.
                contatos.TryGetValue(cliente.Id, out var ultimoContato) ? ultimoContato : null,
                pesquisa?.Nota,
                pesquisa?.AvaliacaoPendente ?? false,
                googleConfigurado,
                semResposta.GetValueOrDefault(cliente.Id),
                descartados.GetValueOrDefault(veiculo.Id) ?? new HashSet<string>(StringComparer.Ordinal),
                settings,
                projecao.MediaDiariaKm,
                projecao.MediaEstimada));
        }

        return contextos;
    }

    /// <summary>
    /// Carrega o contexto de UM veículo, ignorando as exclusões — é o que o Match usa para
    /// regenerar texto e o que a revalidação usa para conferir os fatos.
    /// </summary>
    public async Task<RadarVeiculoContexto?> CarregarUmAsync(Guid tenantId, Guid vehicleId, DateOnly hoje,
        TenantSettings settings, CancellationToken ct)
    {
        var veiculo = await _db.Vehicles.AsNoTracking().FirstOrDefaultAsync(v => v.Id == vehicleId, ct);
        if (veiculo is null) return null;

        var cliente = await _db.Customers.AsNoTracking().FirstOrDefaultAsync(c => c.Id == veiculo.CustomerId, ct);
        if (cliente is null) return null;

        var ids = new List<Guid> { vehicleId };
        var agora = _relogio.GetUtcNow().UtcDateTime;
        var projecao = await _plano.ProjetarAsync(tenantId, vehicleId, ct);
        var pesquisas = await PesquisasAsync([cliente.Id], agora, ct);
        var pesquisa = pesquisas.GetValueOrDefault(cliente.Id);

        return new RadarVeiculoContexto(
            veiculo,
            cliente,
            hoje,
            projecao.KmProjetado > 0 ? projecao.KmProjetado : veiculo.CurrentMileage,
            projecao.KmProjetado > veiculo.CurrentMileage,
            (await PlanosAsync(tenantId, ids, ct)).GetValueOrDefault(vehicleId) ?? [],
            (await ChecklistsAsync(tenantId, ids, ct)).GetValueOrDefault(vehicleId) ?? [],
            (await RecusadosAsync(tenantId, ids, hoje, ct)).GetValueOrDefault(vehicleId) ?? [],
            (await GarantiasAsync(ids, hoje, ct)).GetValueOrDefault(vehicleId) ?? [],
            (await RegistrosAsync(ids, ct)).GetValueOrDefault(vehicleId) ?? [],
            (await OrdensEntreguesAsync(ids, ct)).GetValueOrDefault(vehicleId) ?? [],
            (await UltimoContatoAsync([cliente.Id], ct)).TryGetValue(cliente.Id, out var contato) ? contato : null,
            pesquisa?.Nota,
            pesquisa?.AvaliacaoPendente ?? false,
            !string.IsNullOrWhiteSpace(settings.GoogleReviewUrl),
            (await MarketingSemRespostaAsync([cliente.Id], agora, ct)).GetValueOrDefault(cliente.Id),
            (await SinaisDescartadosAsync(ids, agora, ct)).GetValueOrDefault(vehicleId) ?? new HashSet<string>(StringComparer.Ordinal),
            settings,
            projecao.MediaDiariaKm,
            projecao.MediaEstimada);
    }

    // ───────────────────────── Universo e exclusões (§5.1) ─────────────────────────

    /// <summary>
    /// Os ids que passam pelas exclusões 1 a 5 e pelos limites de marketing, na ordem "há mais
    /// tempo sem sugestão primeiro".
    /// </summary>
    public async Task<List<Guid>> IdsElegiveisAsync(Guid tenantId, DateOnly hoje, TenantSettings settings,
        DateTime agora, int limite, CancellationToken ct)
    {
        var limiteMatch = agora.AddDays(-Math.Max(settings.RadarVehicleCooldownDays, 0));
        var limiteReentrada = agora.AddDays(-Math.Max(settings.RadarReentryAfterExpireDays, 0));
        var limiteCliente = agora.AddDays(-Math.Max(settings.RadarCustomerCooldownDays, 0));
        var inicioDaSemana = agora.AddDays(-7);
        var tetoSemanal = Math.Max(settings.MarketingMaxPerCustomerPerWeek, 0);

        var consulta =
            from v in _db.Vehicles.AsNoTracking()
            join c in _db.Customers.AsNoTracking() on v.CustomerId equals c.Id
            where v.Status == VehicleStatus.Active
                  && !v.RadarExcluded
                  && c.IsActive
                  && c.Phone != string.Empty
                  // 1. OS aberta ou agendamento futuro: o cliente já está em atendimento.
                  && !_db.ServiceOrders.Any(o => o.VehicleId == v.Id
                                                 && o.Status != ServiceOrderStatus.Delivered
                                                 && o.Status != ServiceOrderStatus.Cancelled)
                  && !_db.Appointments.Any(a => a.VehicleId == v.Id
                                                && a.Date >= hoje
                                                && (a.Status == AppointmentStatus.Scheduled || a.Status == AppointmentStatus.Confirmed))
                  // 2. Match recente para o veículo (RadarVehicleCooldownDays).
                  && !_db.RadarSuggestions.Any(s => s.VehicleId == v.Id
                                                    && s.Status == RadarSuggestionStatus.Matched
                                                    && s.DecidedAt != null && s.DecidedAt > limiteMatch)
                  // 4. Já existe sugestão ativa (Queued/Snoozed) para o veículo.
                  && !_db.RadarSuggestions.Any(s => s.VehicleId == v.Id
                                                    && (s.Status == RadarSuggestionStatus.Queued || s.Status == RadarSuggestionStatus.Snoozed))
                  // 5. Expirou sem match há pouco tempo (RadarReentryAfterExpireDays).
                  && !_db.RadarSuggestions.Any(s => s.VehicleId == v.Id
                                                    && s.Status == RadarSuggestionStatus.Expired
                                                    && s.ExpiresAt > limiteReentrada)
                  // 3. Cooldown de marketing do CLIENTE e teto semanal (DOMINIO §5.1 item 3).
                  && !_db.OutboxMessages.Any(m => m.CustomerId == v.CustomerId
                                                  && m.IsMarketing
                                                  && m.Status != OutboxStatus.Suppressed
                                                  && m.Status != OutboxStatus.Cancelled
                                                  && m.CreatedAt > limiteCliente)
                  && _db.OutboxMessages.Count(m => m.CustomerId == v.CustomerId
                                                   && m.IsMarketing
                                                   && m.Status != OutboxStatus.Suppressed
                                                   && m.Status != OutboxStatus.Cancelled
                                                   && m.CreatedAt > inicioDaSemana) < tetoSemanal
            select new
            {
                v.Id,
                UltimaSugestao = _db.RadarSuggestions
                    .Where(s => s.VehicleId == v.Id)
                    .Max(s => (DateTime?)s.GeneratedAt),
            };

        var candidatos = await consulta.ToListAsync(ct);

        return candidatos
            // Nunca sugerido primeiro, depois quem está sem sugestão há mais tempo: é o que mantém a
            // base girando em vez de o deck repetir os mesmos carros de sempre.
            .OrderBy(x => x.UltimaSugestao ?? DateTime.MinValue)
            .ThenBy(x => x.Id)
            .Take(Math.Clamp(limite, 1, MaximoDeVeiculosPorLote))
            .Select(x => x.Id)
            .ToList();
    }

    // ───────────────────────── Dados por lote ─────────────────────────

    private async Task<Dictionary<Guid, List<RadarPlanoDoVeiculo>>> PlanosAsync(Guid tenantId,
        IReadOnlyList<Guid> veiculos, CancellationToken ct)
    {
        var tipos = await _db.MaintenanceTypes.AsNoTracking()
            .Where(t => t.TenantId == tenantId)
            .ToDictionaryAsync(t => t.Id, ct);

        var planos = await _db.MaintenancePlans.AsNoTracking()
            .Where(p => veiculos.Contains(p.VehicleId))
            .ToListAsync(ct);

        var mapa = new Dictionary<Guid, List<RadarPlanoDoVeiculo>>();
        foreach (var plano in planos)
        {
            if (!tipos.TryGetValue(plano.MaintenanceTypeId, out var tipo)) continue;
            if (!tipo.IsActive) continue;

            var lista = mapa.TryGetValue(plano.VehicleId, out var existente)
                ? existente
                : mapa[plano.VehicleId] = [];

            lista.Add(new RadarPlanoDoVeiculo(
                plano.Id, tipo.Id, tipo.Code, tipo.Name, tipo.Criticality, plano.Status,
                plano.LastDoneAt, plano.LastDoneKm, plano.NextDueKm, plano.NextDueAt,
                plano.IntervaloKmEfetivo(tipo), plano.IntervaloMesesEfetivo(tipo)));
        }

        return mapa;
    }

    private async Task<Dictionary<Guid, List<RadarChecklistDoVeiculo>>> ChecklistsAsync(Guid tenantId,
        IReadOnlyList<Guid> veiculos, CancellationToken ct)
    {
        var tipos = await _db.MaintenanceTypes.AsNoTracking()
            .Where(t => t.TenantId == tenantId)
            .Select(t => new { t.Id, t.Code, t.Criticality })
            .ToListAsync(ct);
        var porTipo = tipos.ToDictionary(t => t.Id);

        var consulta =
            from r in _db.ChecklistResults.AsNoTracking()
            join os in _db.ServiceOrders.AsNoTracking() on r.ServiceOrderId equals os.Id
            join item in _db.ChecklistItems.AsNoTracking() on r.ChecklistItemId equals item.Id
            where veiculos.Contains(os.VehicleId)
                  && (r.State == ChecklistState.Attention || r.State == ChecklistState.Replace || r.TwiOk == false)
            select new
            {
                os.VehicleId,
                r.Id,
                r.State,
                r.TwiOk,
                r.CheckedAt,
                r.CheckedById,
                item.Label,
                item.MaintenanceTypeId,
                OsId = os.Id,
                OsNumero = os.Number,
            };

        var resultados = await consulta.ToListAsync(ct);
        if (resultados.Count == 0) return [];

        var autores = await _db.AppUsers.AsNoTracking()
            .Where(u => u.TenantId == tenantId)
            .Select(u => new { u.Id, u.Name })
            .ToDictionaryAsync(u => u.Id, u => u.Name, ct);

        var mapa = new Dictionary<Guid, List<RadarChecklistDoVeiculo>>();
        foreach (var r in resultados.OrderByDescending(x => x.CheckedAt))
        {
            var tipo = r.MaintenanceTypeId is { } id && porTipo.TryGetValue(id, out var t) ? t : null;

            var lista = mapa.TryGetValue(r.VehicleId, out var existente)
                ? existente
                : mapa[r.VehicleId] = [];

            lista.Add(new RadarChecklistDoVeiculo(
                r.Id, r.MaintenanceTypeId, tipo?.Code, tipo?.Criticality, r.Label, r.State, r.TwiOk,
                r.OsId, r.OsNumero, DateOnly.FromDateTime(r.CheckedAt),
                r.CheckedById is { } autor ? autores.GetValueOrDefault(autor) : null));
        }

        return mapa;
    }

    private async Task<Dictionary<Guid, List<RadarItemRecusado>>> RecusadosAsync(Guid tenantId,
        IReadOnlyList<Guid> veiculos, DateOnly hoje, CancellationToken ct)
    {
        // Um ano de histórico é o bastante: recusa mais antiga que isso perdeu o contexto do preço e
        // do diagnóstico, e insistir nela soa a cobrança.
        var limite = hoje.AddYears(-1);

        var consulta =
            from i in _db.QuoteItems.AsNoTracking()
            join q in _db.Quotes.AsNoTracking() on i.QuoteId equals q.Id
            join os in _db.ServiceOrders.AsNoTracking() on q.ServiceOrderId equals os.Id
            where veiculos.Contains(os.VehicleId)
                  && (i.ApprovalStatus == ApprovalStatus.Rejected
                      || i.ApprovalStatus == ApprovalStatus.Deferred
                      || i.ExecutionStatus == ExecutionStatus.Skipped)
                  && i.Urgency != Urgency.Optional
            select new
            {
                os.VehicleId,
                i.Id,
                i.MaintenanceTypeId,
                i.Description,
                i.Urgency,
                i.ApprovalStatus,
                i.ServiceCatalogItemId,
                Decidido = i.ApprovalAt ?? q.DecidedAt ?? q.SentAt ?? os.DeliveredAt ?? q.CreatedAt,
                OsId = os.Id,
                OsNumero = os.Number,
            };

        var itens = await consulta.ToListAsync(ct);

        var mapa = new Dictionary<Guid, List<RadarItemRecusado>>();
        foreach (var item in itens)
        {
            var data = DateOnly.FromDateTime(item.Decidido);
            if (data < limite) continue;

            var lista = mapa.TryGetValue(item.VehicleId, out var existente)
                ? existente
                : mapa[item.VehicleId] = [];

            lista.Add(new RadarItemRecusado(
                item.Id, item.MaintenanceTypeId, item.Description, item.Urgency,
                item.ApprovalStatus == ApprovalStatus.Rejected ? ApprovalStatus.Rejected : ApprovalStatus.Deferred,
                item.OsId, item.OsNumero, data, item.ServiceCatalogItemId));
        }

        return mapa;
    }

    private async Task<Dictionary<Guid, List<RadarGarantiaDoVeiculo>>> GarantiasAsync(IReadOnlyList<Guid> veiculos,
        DateOnly hoje, CancellationToken ct)
    {
        var garantias = await _db.ServiceWarranties.AsNoTracking()
            .Where(g => veiculos.Contains(g.VehicleId) && g.Status == WarrantyStatus.Active && g.EndsAt != null)
            .Select(g => new { g.Id, g.VehicleId, g.Description, g.EndsAt })
            .ToListAsync(ct);

        var mapa = new Dictionary<Guid, List<RadarGarantiaDoVeiculo>>();
        foreach (var g in garantias)
        {
            var lista = mapa.TryGetValue(g.VehicleId, out var existente)
                ? existente
                : mapa[g.VehicleId] = [];

            var dias = g.EndsAt!.Value.DayNumber - hoje.DayNumber;
            lista.Add(new RadarGarantiaDoVeiculo(g.Id, g.Description, g.EndsAt, dias));
        }

        return mapa;
    }

    private async Task<Dictionary<Guid, List<RadarRegistroDeManutencao>>> RegistrosAsync(IReadOnlyList<Guid> veiculos,
        CancellationToken ct)
    {
        var registros = await _db.MaintenanceRecords.AsNoTracking()
            .Where(r => veiculos.Contains(r.VehicleId))
            .Select(r => new { r.VehicleId, r.MaintenanceTypeId, r.PerformedAt, r.Mileage })
            .ToListAsync(ct);

        var mapa = new Dictionary<Guid, List<RadarRegistroDeManutencao>>();
        foreach (var r in registros)
        {
            var lista = mapa.TryGetValue(r.VehicleId, out var existente)
                ? existente
                : mapa[r.VehicleId] = [];
            lista.Add(new RadarRegistroDeManutencao(r.MaintenanceTypeId, r.PerformedAt, r.Mileage));
        }

        return mapa;
    }

    private async Task<Dictionary<Guid, List<RadarOsEntregue>>> OrdensEntreguesAsync(IReadOnlyList<Guid> veiculos,
        CancellationToken ct)
    {
        var ordens = await _db.ServiceOrders.AsNoTracking()
            .Where(o => veiculos.Contains(o.VehicleId) && o.Status == ServiceOrderStatus.Delivered && o.DeliveredAt != null)
            .Select(o => new { o.Id, o.VehicleId, o.Number, o.DeliveredAt, o.MileageOut })
            .ToListAsync(ct);

        var mapa = new Dictionary<Guid, List<RadarOsEntregue>>();
        foreach (var o in ordens.OrderByDescending(x => x.DeliveredAt))
        {
            var lista = mapa.TryGetValue(o.VehicleId, out var existente)
                ? existente
                : mapa[o.VehicleId] = [];
            lista.Add(new RadarOsEntregue(o.Id, o.Number, DateOnly.FromDateTime(o.DeliveredAt!.Value), o.MileageOut));
        }

        return mapa;
    }

    /// <summary>
    /// Exclusão 6 de §5.1, por SINAL: códigos marcados como "não se aplica" para aquele veículo nos
    /// últimos 180 dias. O sinal é descartado, mas os OUTROS sinais do mesmo veículo seguem valendo.
    /// </summary>
    private async Task<Dictionary<Guid, HashSet<string>>> SinaisDescartadosAsync(IReadOnlyList<Guid> veiculos,
        DateTime agora, CancellationToken ct)
    {
        var limite = agora.AddDays(-DiasDeSinalDescartado);

        var sugestoes = await _db.RadarSuggestions.AsNoTracking()
            .Where(s => veiculos.Contains(s.VehicleId)
                        && s.Status == RadarSuggestionStatus.NotApplicable
                        && s.DecidedAt != null && s.DecidedAt > limite)
            .Select(s => new { s.VehicleId, s.SignalsJson })
            .ToListAsync(ct);

        var mapa = new Dictionary<Guid, HashSet<string>>();
        foreach (var s in sugestoes)
        {
            var conjunto = mapa.TryGetValue(s.VehicleId, out var existente)
                ? existente
                : mapa[s.VehicleId] = new HashSet<string>(StringComparer.Ordinal);

            foreach (var codigo in new RadarSuggestion { SignalsJson = s.SignalsJson }.CodigosDeSinal())
                conjunto.Add(codigo);
        }

        return mapa;
    }

    /// <summary>Último contato com o cliente: mensagem enviada ou OS, o que for mais recente.</summary>
    private async Task<Dictionary<Guid, DateOnly>> UltimoContatoAsync(IReadOnlyList<Guid> clientes, CancellationToken ct)
    {
        var mensagens = await _db.OutboxMessages.AsNoTracking()
            .Where(m => m.CustomerId != null && clientes.Contains(m.CustomerId!.Value) && m.Status == OutboxStatus.Sent)
            .GroupBy(m => m.CustomerId!.Value)
            .Select(g => new { ClienteId = g.Key, Quando = g.Max(m => m.SentAt ?? m.CreatedAt) })
            .ToListAsync(ct);

        var ordens = await _db.ServiceOrders.AsNoTracking()
            .Where(o => clientes.Contains(o.CustomerId))
            .GroupBy(o => o.CustomerId)
            .Select(g => new { ClienteId = g.Key, Quando = g.Max(o => o.DeliveredAt ?? o.CreatedAt) })
            .ToListAsync(ct);

        var mapa = new Dictionary<Guid, DateOnly>();
        foreach (var item in mensagens.Concat(ordens))
        {
            var dia = DateOnly.FromDateTime(item.Quando);
            if (!mapa.TryGetValue(item.ClienteId, out var atual) || dia > atual)
                mapa[item.ClienteId] = dia;
        }

        return mapa;
    }

    /// <summary>NPS recente e pedido de avaliação pendente (penalidade de §5.3 e sinal <c>review_request</c>).</summary>
    private async Task<Dictionary<Guid, PesquisaRecente>> PesquisasAsync(IReadOnlyList<Guid> clientes,
        DateTime agora, CancellationToken ct)
    {
        var limite = agora.AddDays(-DiasDeNpsRecente);

        var respostas = await _db.SatisfactionSurveys.AsNoTracking()
            .Where(p => clientes.Contains(p.CustomerId) && p.AnsweredAt != null && p.AnsweredAt > limite && p.Score != null)
            .Select(p => new { p.CustomerId, p.Score, p.AnsweredAt, p.ReviewLinkShownAt })
            .ToListAsync(ct);

        var mapa = new Dictionary<Guid, PesquisaRecente>();
        foreach (var grupo in respostas.GroupBy(r => r.CustomerId))
        {
            var ultima = grupo.OrderByDescending(r => r.AnsweredAt).First();
            var pendente = grupo.Any(r => r.Score >= 9 && r.ReviewLinkShownAt is null);
            mapa[grupo.Key] = new PesquisaRecente(ultima.Score, pendente);
        }

        return mapa;
    }

    /// <summary>
    /// Mensagens de marketing sem resposta nos últimos 90 dias (penalidade −15 de §5.3). "Sem
    /// resposta" = nenhuma mensagem de ENTRADA do cliente depois da última de marketing enviada.
    /// </summary>
    private async Task<Dictionary<Guid, int>> MarketingSemRespostaAsync(IReadOnlyList<Guid> clientes,
        DateTime agora, CancellationToken ct)
    {
        var limite = agora.AddDays(-DiasDeMarketingSemResposta);

        var enviadas = await _db.OutboxMessages.AsNoTracking()
            .Where(m => m.CustomerId != null && clientes.Contains(m.CustomerId!.Value)
                        && m.IsMarketing && m.Status == OutboxStatus.Sent && m.CreatedAt > limite)
            .Select(m => new { ClienteId = m.CustomerId!.Value, Quando = m.SentAt ?? m.CreatedAt })
            .ToListAsync(ct);

        if (enviadas.Count == 0) return [];

        var respostas = await _db.InboundMessages.AsNoTracking()
            .Where(i => i.CustomerId != null && clientes.Contains(i.CustomerId!.Value) && i.ReceivedAt > limite)
            .Select(i => new { ClienteId = i.CustomerId!.Value, i.ReceivedAt })
            .ToListAsync(ct);

        var porCliente = respostas
            .GroupBy(r => r.ClienteId)
            .ToDictionary(g => g.Key, g => g.Select(r => r.ReceivedAt).ToList());

        var mapa = new Dictionary<Guid, int>();
        foreach (var grupo in enviadas.GroupBy(e => e.ClienteId))
        {
            var recebidas = porCliente.GetValueOrDefault(grupo.Key) ?? [];
            var semResposta = grupo.Count(e => !recebidas.Any(r => r > e.Quando));
            if (semResposta > 0) mapa[grupo.Key] = semResposta;
        }

        return mapa;
    }

    private sealed record PesquisaRecente(short? Nota, bool AvaliacaoPendente);
}
