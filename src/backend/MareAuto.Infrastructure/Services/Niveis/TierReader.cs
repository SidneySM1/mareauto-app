using MareAuto.Domain.Entities;
using MareAuto.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace MareAuto.Infrastructure.Services.Niveis;

/// <summary>
/// A implementação REAL de <see cref="ITierReader"/>: lê a escada, o estado do cliente e a marca
/// Cliente+ e devolve o selo e os benefícios já resolvidos.
///
/// Três cuidados, cada um pago por um defeito conhecido desta base:
/// <list type="number">
///   <item><b>O selo em LOTE numa consulta</b> (<see cref="SelosAsync"/>): a lista de OS do pátio tem
///     dezenas de linhas e a recepção abre no celular. Uma consulta por linha seria N+1 exatamente
///     onde dói.</item>
///   <item><b>A escada por tenant em memória de requisição</b>: dentro de uma resposta a escada é a
///     mesma para todas as linhas, e relê-la por cliente seria a mesma N+1 por outro caminho. O cache
///     é do ESCOPO (o serviço é <c>Scoped</c>), não estático — cache estático de dado por tenant é
///     como se vaza oficina na oficina do vizinho.</item>
///   <item><b>Módulo desligado devolve vazio, não erro</b>: quem consome não precisa conhecer a flag.</item>
/// </list>
/// </summary>
public sealed class TierReader : ITierReader
{
    private readonly AppDbContext _db;

    /// <summary>Escada e marca da oficina, memorizadas pelo tempo de vida do escopo (uma requisição).</summary>
    private readonly Dictionary<Guid, Regua> _reguas = [];

    public TierReader(AppDbContext db) => _db = db;

    private sealed record Regua(bool Ligado, Dictionary<Guid, CustomerTier> Degraus, CustomerVipSettings? Vip);

    public async Task<bool> LigadoAsync(Guid tenantId, CancellationToken ct) =>
        (await ReguaAsync(tenantId, ct)).Ligado;

    public async Task<SeloDoCliente?> SeloAsync(Guid tenantId, Guid clienteId, CancellationToken ct)
    {
        var selos = await SelosAsync(tenantId, [clienteId], ct);
        return selos.GetValueOrDefault(clienteId);
    }

    public async Task<IReadOnlyDictionary<Guid, SeloDoCliente>> SelosAsync(
        Guid tenantId, IReadOnlyCollection<Guid> clienteIds, CancellationToken ct)
    {
        if (clienteIds.Count == 0) return new Dictionary<Guid, SeloDoCliente>();

        var regua = await ReguaAsync(tenantId, ct);
        if (!regua.Ligado) return new Dictionary<Guid, SeloDoCliente>();

        var ids = clienteIds.Distinct().ToArray();
        var agora = DateTime.UtcNow;

        var estados = await _db.CustomerTierStates.IgnoreQueryFilters().AsNoTracking()
            .Where(e => e.TenantId == tenantId && ids.Contains(e.CustomerId))
            .Select(e => new { e.CustomerId, e.TierId, e.ManualTierId, e.ManualUntil, e.IsVip })
            .ToListAsync(ct);

        var marcaLigada = regua.Vip is { Enabled: true };
        var saida = new Dictionary<Guid, SeloDoCliente>(estados.Count);

        foreach (var e in estados)
        {
            var manual = e.ManualTierId is not null && (e.ManualUntil is null || e.ManualUntil > agora);
            var efetivo = manual ? e.ManualTierId : e.TierId;
            var degrau = efetivo is { } id && regua.Degraus.TryGetValue(id, out var t)
                ? new DegrauDoSelo(t.Id, t.Name, t.Color, t.Order)
                : null;

            var vip = marcaLigada && e.IsVip;
            if (degrau is null && !vip) continue;

            saida[e.CustomerId] = new SeloDoCliente(
                degrau, manual && degrau is not null, vip,
                vip ? regua.Vip!.Name : null,
                vip ? regua.Vip!.Color : null);
        }

        return saida;
    }

    public async Task<BeneficiosEfetivos> BeneficiosAsync(Guid tenantId, Guid clienteId, CancellationToken ct)
    {
        var regua = await ReguaAsync(tenantId, ct);
        if (!regua.Ligado) return BeneficiosEfetivos.Nenhum;

        var agora = DateTime.UtcNow;
        var estado = await _db.CustomerTierStates.IgnoreQueryFilters().AsNoTracking()
            .Where(e => e.TenantId == tenantId && e.CustomerId == clienteId)
            .Select(e => new { e.TierId, e.ManualTierId, e.ManualUntil, e.IsVip })
            .FirstOrDefaultAsync(ct);

        if (estado is null) return BeneficiosEfetivos.Nenhum;

        var efetivo = estado.ManualTierId is not null && (estado.ManualUntil is null || estado.ManualUntil > agora)
            ? estado.ManualTierId
            : estado.TierId;

        var doDegrau = efetivo is { } id && regua.Degraus.TryGetValue(id, out var t)
            ? BeneficiosDeNivel.Ler(t.BenefitsJson)
            : null;

        var doVip = regua.Vip is { Enabled: true } && estado.IsVip
            ? BeneficiosDeNivel.Ler(regua.Vip.BenefitsJson)
            : null;

        // Aqui está o melhor-dos-dois (NIVEIS §2.4). Quem consome NÃO soma — nem tem como: a porta
        // devolve o valor já resolvido, com a fonte de cada linha.
        return BeneficiosDeNivel.Resolver(doDegrau, doVip);
    }

    private async Task<Regua> ReguaAsync(Guid tenantId, CancellationToken ct)
    {
        if (_reguas.TryGetValue(tenantId, out var cacheada)) return cacheada;

        var flags = await _db.TenantSettings.IgnoreQueryFilters().AsNoTracking()
            .Where(s => s.TenantId == tenantId)
            .Select(s => new { s.TiersEnabled, s.CustomerTiersEnabled })
            .FirstOrDefaultAsync(ct);

        var ligado = flags is { TiersEnabled: true, CustomerTiersEnabled: true };
        if (!ligado)
        {
            // Nem lê a escada: com o módulo desligado ninguém tem selo, e a consulta seria paga em
            // toda lista de OS do pátio.
            var vazia = new Regua(false, [], null);
            _reguas[tenantId] = vazia;
            return vazia;
        }

        var degraus = await _db.CustomerTiers.IgnoreQueryFilters().AsNoTracking()
            .Where(t => t.TenantId == tenantId)
            .ToDictionaryAsync(t => t.Id, ct);

        var vip = await _db.CustomerVipSettings.IgnoreQueryFilters().AsNoTracking()
            .FirstOrDefaultAsync(v => v.TenantId == tenantId, ct);

        var regua = new Regua(true, degraus, vip);
        _reguas[tenantId] = regua;
        return regua;
    }
}
