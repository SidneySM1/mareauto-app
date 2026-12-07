using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;
using MareAuto.Infrastructure.Services.Warranties;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace MareAuto.Infrastructure.Data.Seed;

/// <summary>
/// Seed do módulo garantia (PLANO §4.1: "garantias (algumas expirando)"). Só no tenant demo — uma
/// oficina nova nasce sem garantia nenhuma, e é isso que está certo: garantia é consequência de
/// entrega.
///
/// IDEMPOTENTE (o hook <c>Demo</c> roda a CADA arranque com <c>Seed:Demo=true</c>): se o tenant já
/// tem alguma <c>ServiceWarranty</c>, sai sem tocar em nada.
///
/// A garantia é por ITEM do orçamento, e o <c>orcamento</c> é outro módulo. Então o hook tenta ler os
/// itens reais pela <see cref="IGarantiaQuotePort"/> e, quando as tabelas não existem (ou as OS demo
/// nasceram sem itens — <c>SeedData.Os</c> não semeia <c>QuoteItem</c>, por ser de outro dono),
/// cai num plano B: uma garantia por OS com <c>QuoteItemId</c> próprio. O id sintético não quebra
/// nada — não há FK entre módulos (PLANO §3) e a unicidade é por <c>(TenantId, QuoteItemId)</c> —, e
/// é o que faz a tela <c>/garantias</c> e a aba Garantias da OS abrirem com conteúdo no primeiro
/// acesso, que é o ponto da demonstração.
/// </summary>
public static partial class SeedData
{
    /// <summary>Registrado em <c>AddGarantia()</c>; guarda contra registro duplicado.</summary>
    private static bool _hooksGarantiaRegistrados;

    public static void RegistrarHooksGarantia()
    {
        if (_hooksGarantiaRegistrados) return;
        _hooksGarantiaRegistrados = true;
        Demo.Add(SeedGarantiaDemoAsync);
    }

    /// <summary>Quantas OS entregues (as mais recentes) ganham garantia na demonstração.</summary>
    public const int OsComGarantiaDemo = 14;

    /// <summary>
    /// Dias até vencer das garantias "expirando" — alimentam a aba Expirando de TELAS §3.21 e o
    /// <c>warranty.expiring</c> do módulo <c>lembretes</c> no primeiro dia de uso.
    /// </summary>
    private static readonly int[] DiasParaVencerDemo = [4, 9, 14];

    /// <summary>Plano B: serviços com garantia típica de balcão (descrição, dias, km).</summary>
    private static readonly (string Descricao, int Dias, int Km)[] GarantiasDemo =
    [
        ("Troca das pastilhas de freio", 90, 10_000),
        ("Troca de óleo e filtro", 90, 5_000),
        ("Troca dos amortecedores dianteiros", 180, 20_000),
        ("Troca da correia dentada", 365, 50_000),
        ("Troca da bateria", 365, 0),
        ("Troca dos discos de freio", 90, 10_000),
        ("Alinhamento de direção", 30, 2_000),
        ("Higienização do ar-condicionado", 90, 0),
    ];

    public static async Task SeedGarantiaDemoAsync(AppDbContext db, Guid tenantId, CancellationToken ct)
    {
        var jaTem = await db.ServiceWarranties.IgnoreQueryFilters().AnyAsync(g => g.TenantId == tenantId, ct);
        if (jaTem) return;

        var entregues = await db.ServiceOrders.IgnoreQueryFilters().AsNoTracking()
            .Where(o => o.TenantId == tenantId && o.Status == ServiceOrderStatus.Delivered && o.DeliveredAt != null)
            .OrderByDescending(o => o.DeliveredAt)
            .Take(OsComGarantiaDemo)
            .Select(o => new { o.Id, o.CustomerId, o.VehicleId, o.DeliveredAt, o.MileageOut, o.Number })
            .ToListAsync(ct);
        if (entregues.Count == 0) return;

        var porta = new GarantiaQuotePort(db, NullLogger<GarantiaQuotePort>.Instance);
        var hoje = DateOnly.FromDateTime(DateTime.UtcNow);
        var novas = new List<ServiceWarranty>();

        for (var i = 0; i < entregues.Count; i++)
        {
            var os = entregues[i];
            var inicio = DateOnly.FromDateTime(os.DeliveredAt!.Value);
            var kmInicial = os.MileageOut ?? 0;

            // Itens reais do orçamento, quando o módulo já está integrado e a OS tem itens feitos.
            var itens = await porta.ItensParaGarantiaAsync(tenantId, os.Id, ct);
            var linhas = itens.Count > 0
                ? itens.Select(it => (
                    ItemId: it.QuoteItemId,
                    Descricao: it.Descricao,
                    Dias: it.WarrantyDays ?? 90,
                    Km: it.WarrantyKm ?? 5_000)).ToList()
                : [(ItemId: Guid.CreateVersion7(),
                    GarantiasDemo[i % GarantiasDemo.Length].Descricao,
                    GarantiasDemo[i % GarantiasDemo.Length].Dias,
                    GarantiasDemo[i % GarantiasDemo.Length].Km)];

            foreach (var (itemId, descricao, dias, km) in linhas)
            {
                var garantia = new ServiceWarranty
                {
                    TenantId = tenantId,
                    ServiceOrderId = os.Id,
                    QuoteItemId = itemId,
                    VehicleId = os.VehicleId,
                    CustomerId = os.CustomerId,
                    Description = descricao,
                    StartsAt = inicio,
                    StartKm = kmInicial,
                    EndsAt = dias > 0 ? inicio.AddDays(dias) : null,
                    EndKm = km > 0 ? kmInicial + km : null,
                    Status = WarrantyStatus.Active,
                    CreatedAt = os.DeliveredAt.Value,
                };

                // As três primeiras viram "expirando": a tela e o lembrete precisam de material hoje,
                // e as OS demo são históricas (prazo de 90 dias já venceu há meses).
                //
                // Sem limite de km, de propósito: o veículo demo já rodou desde aquela entrega, então
                // um `kmInicial + 10.000` cairia abaixo do odômetro atual e o job de expiração as
                // derrubaria por km no primeiro tick — justamente o que estas três existem para evitar.
                if (novas.Count < DiasParaVencerDemo.Length)
                {
                    garantia.EndsAt = hoje.AddDays(DiasParaVencerDemo[novas.Count]);
                    garantia.EndKm = null;
                }
                else if (garantia.EndsAt is { } fim && hoje > fim)
                {
                    // Já venceu pelo prazo original: nasce Expired, como o job deixaria.
                    garantia.Status = WarrantyStatus.Expired;
                }

                novas.Add(garantia);
            }
        }

        // Uma anulada com motivo, para a tela mostrar o estado e o VoidReason (API §12) sem que
        // alguém precise anular na mão antes de ver como fica.
        var paraAnular = novas.FirstOrDefault(g => g.Status == WarrantyStatus.Expired);
        if (paraAnular is not null)
        {
            paraAnular.Status = WarrantyStatus.Void;
            paraAnular.VoidReason = "Peça fornecida pelo cliente, sem nota fiscal.";
        }

        db.ServiceWarranties.AddRange(novas);
        await db.SaveChangesAsync(ct);
    }
}
