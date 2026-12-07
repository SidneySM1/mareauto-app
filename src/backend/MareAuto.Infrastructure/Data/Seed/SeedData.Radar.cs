using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;
using MareAuto.Infrastructure.Services.Radar;
using Microsoft.EntityFrameworkCore;

namespace MareAuto.Infrastructure.Data.Seed;

/// <summary>
/// Seed do módulo radar (PLANO §4.1). Só no tenant demo: uma oficina nova nasce com o deck VAZIO, e
/// está certo — sugestão é consequência de histórico, e o lote das 03:00 começa a produzir no
/// primeiro dia de uso.
///
/// Mas a demonstração precisa abrir com cartões, senão quem sobe o sistema vê "Você viu tudo por
/// hoje" e conclui que a feature principal não funciona. Este hook monta a fila que o
/// <c>RadarGenerator</c> montaria, usando as MESMAS regras: <see cref="RadarSignalEvaluator"/> (os
/// 23 sinais), <see cref="RadarScorer"/> (a pontuação de §5.3) e <see cref="RadarFallbackTexts"/>
/// (o texto determinístico, com <c>AiFallback=true</c> e o chip "Sugestão automática"). Nada de
/// texto inventado à mão: se a regra mudar, o demo muda com ela.
///
/// Registrado em <see cref="SeedData.DemoAposPlano"/>, e não em <c>Demo</c>: TODO sinal de plano
/// preventivo (óleo vencido, correia sem registro, pastilha vencida) depende de
/// <c>MaintenancePlan.Status</c>, que é DERIVADO pelo recálculo que roda depois de toda a fila
/// <c>Demo</c>. Na fila comum, o avaliador veria todo item como "Ok" e o deck demo nasceria com
/// zero cartão — sem erro e sem segunda chance, porque a guarda de idempotência já teria marcado o
/// seed como feito.
///
/// IDEMPOTENTE (o hook roda a CADA arranque com <c>Seed:Demo=true</c>): se o tenant já tem
/// <c>RadarSuggestion</c>, sai sem tocar em nada.
/// </summary>
public static partial class SeedData
{
    /// <summary>Registrado em <c>AddRadar()</c>; guarda contra registro duplicado.</summary>
    private static bool _hooksRadarRegistrados;

    public static void RegistrarHooksRadar()
    {
        if (_hooksRadarRegistrados) return;
        _hooksRadarRegistrados = true;

        DemoAposPlano.Add(SeedRadarDemoAsync);
    }

    /// <summary>Quantos cartões a demonstração deixa na fila (o suficiente para rolar o deck).</summary>
    public const int SugestoesDemo = 12;

    /// <summary>Validade dos cartões do demo (igual ao padrão de <c>RadarSuggestionTtlDays</c>).</summary>
    public const int DiasDeValidadeDoDemo = 7;

    public static async Task SeedRadarDemoAsync(AppDbContext db, Guid tenantId, CancellationToken ct)
    {
        var jaTem = await db.RadarSuggestions.IgnoreQueryFilters().AnyAsync(s => s.TenantId == tenantId, ct);
        if (jaTem) return;

        var settings = await db.TenantSettings.IgnoreQueryFilters().AsNoTracking()
            .FirstOrDefaultAsync(s => s.TenantId == tenantId, ct) ?? new TenantSettings { TenantId = tenantId };
        if (!settings.RadarEnabled) return;

        var tenant = await db.Tenants.AsNoTracking().FirstOrDefaultAsync(t => t.Id == tenantId, ct);
        var oficina = tenant?.NomeExibicao ?? "a oficina";
        var agora = DateTime.UtcNow;
        var hoje = DateOnly.FromDateTime(agora);
        var batchId = Guid.CreateVersion7();

        var veiculos = await db.Vehicles.IgnoreQueryFilters().AsNoTracking()
            .Where(v => v.TenantId == tenantId && v.Status == VehicleStatus.Active && !v.RadarExcluded)
            .ToListAsync(ct);
        if (veiculos.Count == 0) return;

        var veiculoIds = veiculos.Select(v => v.Id).ToList();
        var clienteIds = veiculos.Select(v => v.CustomerId).Distinct().ToList();

        var clientes = await db.Customers.IgnoreQueryFilters().AsNoTracking()
            .Where(c => clienteIds.Contains(c.Id))
            .ToDictionaryAsync(c => c.Id, ct);

        // Veículo com OS aberta não entra (exclusão 1 de §5.1) — o demo precisa ser coerente com a
        // regra, senão a primeira conferência manual acha um "defeito" que é só seed desalinhado.
        var comOsAberta = await db.ServiceOrders.IgnoreQueryFilters().AsNoTracking()
            .Where(o => o.TenantId == tenantId && veiculoIds.Contains(o.VehicleId)
                        && o.Status != ServiceOrderStatus.Delivered && o.Status != ServiceOrderStatus.Cancelled)
            .Select(o => o.VehicleId)
            .Distinct()
            .ToListAsync(ct);

        var tipos = await db.MaintenanceTypes.IgnoreQueryFilters().AsNoTracking()
            .Where(t => t.TenantId == tenantId)
            .ToDictionaryAsync(t => t.Id, ct);

        var planos = await db.MaintenancePlans.IgnoreQueryFilters().AsNoTracking()
            .Where(p => veiculoIds.Contains(p.VehicleId))
            .ToListAsync(ct);

        var registros = await db.MaintenanceRecords.IgnoreQueryFilters().AsNoTracking()
            .Where(r => veiculoIds.Contains(r.VehicleId))
            .Select(r => new { r.VehicleId, r.MaintenanceTypeId, r.PerformedAt, r.Mileage })
            .ToListAsync(ct);

        var entregues = await db.ServiceOrders.IgnoreQueryFilters().AsNoTracking()
            .Where(o => o.TenantId == tenantId && veiculoIds.Contains(o.VehicleId)
                        && o.Status == ServiceOrderStatus.Delivered && o.DeliveredAt != null)
            .Select(o => new { o.Id, o.VehicleId, o.Number, o.DeliveredAt, o.MileageOut })
            .ToListAsync(ct);

        var garantias = await db.ServiceWarranties.IgnoreQueryFilters().AsNoTracking()
            .Where(g => veiculoIds.Contains(g.VehicleId) && g.Status == WarrantyStatus.Active && g.EndsAt != null)
            .Select(g => new { g.Id, g.VehicleId, g.Description, g.EndsAt })
            .ToListAsync(ct);

        var catalogo = await db.ServiceCatalogItems.IgnoreQueryFilters().AsNoTracking()
            .Where(s => s.TenantId == tenantId && s.IsActive && s.MaintenanceTypeId != null)
            .Select(s => new { s.Id, s.Name, s.Price, s.MaintenanceTypeId, s.UsageCount })
            .ToListAsync(ct);

        var servicoPorTipo = catalogo
            .GroupBy(s => s.MaintenanceTypeId!.Value)
            .ToDictionary(
                g => g.Key,
                g =>
                {
                    var melhor = g.OrderByDescending(s => s.UsageCount).ThenBy(s => s.Name).First();
                    return new RadarServicoSugerido(melhor.Id, melhor.Name, melhor.Price, g.Key);
                });

        var avaliador = new RadarSignalEvaluator();
        var pontuador = new RadarScorer();
        var seletor = new RadarSelector();
        var candidatos = new List<RadarCandidato>();

        foreach (var veiculo in veiculos)
        {
            if (comOsAberta.Contains(veiculo.Id)) continue;
            if (!clientes.TryGetValue(veiculo.CustomerId, out var cliente) || !cliente.IsActive) continue;
            if (string.IsNullOrWhiteSpace(cliente.Phone)) continue;

            var planosDoVeiculo = planos
                .Where(p => p.VehicleId == veiculo.Id && tipos.ContainsKey(p.MaintenanceTypeId))
                .Select(p =>
                {
                    var tipo = tipos[p.MaintenanceTypeId];
                    return new RadarPlanoDoVeiculo(p.Id, tipo.Id, tipo.Code, tipo.Name, tipo.Criticality, p.Status,
                        p.LastDoneAt, p.LastDoneKm, p.NextDueKm, p.NextDueAt,
                        p.IntervaloKmEfetivo(tipo), p.IntervaloMesesEfetivo(tipo));
                })
                .ToList();

            var osDoVeiculo = entregues
                .Where(o => o.VehicleId == veiculo.Id)
                .OrderByDescending(o => o.DeliveredAt)
                .Select(o => new RadarOsEntregue(o.Id, o.Number, DateOnly.FromDateTime(o.DeliveredAt!.Value), o.MileageOut))
                .ToList();

            var contexto = new RadarVeiculoContexto(
                veiculo,
                cliente,
                hoje,
                veiculo.CurrentMileage,
                KmEstimado: false,
                planosDoVeiculo,
                // O demo não semeia checklist nem recusa de orçamento como sinal: o que já existe no
                // banco de demonstração é plano preventivo, OS entregue e garantia, e é com esses
                // três que as regras produzem cartão verdadeiro.
                [],
                [],
                garantias
                    .Where(g => g.VehicleId == veiculo.Id)
                    .Select(g => new RadarGarantiaDoVeiculo(g.Id, g.Description, g.EndsAt,
                        g.EndsAt!.Value.DayNumber - hoje.DayNumber))
                    .ToList(),
                registros
                    .Where(r => r.VehicleId == veiculo.Id)
                    .Select(r => new RadarRegistroDeManutencao(r.MaintenanceTypeId, r.PerformedAt, r.Mileage))
                    .ToList(),
                osDoVeiculo,
                osDoVeiculo.Count > 0 ? osDoVeiculo.Max(o => o.EntregueEm) : null,
                NotaRecente: null,
                PedidoDeAvaliacaoPendente: false,
                GoogleReviewConfigurado: !string.IsNullOrWhiteSpace(settings.GoogleReviewUrl),
                MarketingSemResposta: 0,
                new HashSet<string>(StringComparer.Ordinal),
                settings);

            var sinais = avaliador.Avaliar(contexto);
            if (sinais.Count == 0) continue;

            var servicos = RadarGenerator.ServicosDosSinais(sinais, servicoPorTipo);
            var pontuacao = pontuador.Pontuar(contexto, sinais, servicos.Sum(s => s.Preco), batchId);
            candidatos.Add(new RadarCandidato(contexto, sinais, pontuacao, servicos));
        }

        if (candidatos.Count == 0) return;

        var selecionados = seletor.Selecionar(candidatos, SugestoesDemo, batchId);
        var novas = new List<RadarSuggestion>(selecionados.Count);

        for (var i = 0; i < selecionados.Count; i++)
        {
            var candidato = selecionados[i];
            var texto = RadarTextService.Fallback(candidato, oficina);

            var sugestao = new RadarSuggestion
            {
                TenantId = tenantId,
                VehicleId = candidato.Contexto.Veiculo.Id,
                CustomerId = candidato.Contexto.Cliente.Id,
                BatchId = batchId,
                GeneratedAt = agora,
                Score = candidato.Pontuacao.Total,
                Headline = texto.Headline,
                Body = texto.Body,
                MessagePreview = texto.MessagePreview,
                SuggestedServiceIds = texto.ServicoIds,
                EstimatedKm = candidato.Contexto.Veiculo.CurrentMileage,
                KmEstimated = false,
                Sendable = candidato.Contexto.Enviavel,
                AiFallback = true,
                Status = RadarSuggestionStatus.Queued,
                ExpiresAt = agora.AddDays(DiasDeValidadeDoDemo),
                // Alguns já vistos, para a tela de métricas do demo não começar com tudo em zero.
                ShownCount = i < 3 ? 2 : 0,
                FirstShownAt = i < 3 ? agora.AddHours(-2) : null,
                LastShownAt = i < 3 ? agora.AddHours(-1) : null,
            };

            sugestao.DefinirSinais(candidato.Sinais);
            novas.Add(sugestao);
        }

        db.RadarSuggestions.AddRange(novas);
        await db.SaveChangesAsync(ct);
    }
}
