using MareAuto.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace MareAuto.Infrastructure.Services.NiveisEquipe;

/// <summary>
/// Implementação real de <see cref="ITeamLevelReader"/>: lê <c>team_member_profiles</c> +
/// <c>team_levels</c> e devolve selo e efeitos. Registrada em <c>AddNiveisEquipe()</c>.
///
/// <para>
/// <b>Respeita as flags aqui dentro</b>, e não no consumidor. Com <c>TiersEnabled</c> ou
/// <c>TeamLevelsEnabled</c> desligado, a resposta é a mesma da implementação neutra: sem nível, sem
/// efeito. Isso tira dos módulos <c>orcamento</c>/<c>financeiro</c>/<c>execucao</c> a obrigação de
/// conhecer uma flag de outro módulo — se cada um conferisse por conta, bastaria um esquecer para a
/// oficina com níveis desligados ganhar um limite de desconto que ninguém configurou.
/// </para>
///
/// <para>
/// Escopo (nunca singleton): resolve <c>AppDbContext</c>.
/// </para>
/// </summary>
public sealed class TeamLevelReader : ITeamLevelReader
{
    private readonly AppDbContext _db;

    public TeamLevelReader(AppDbContext db) => _db = db;

    /// <summary>
    /// Verdadeiro porque o módulo ESTÁ na árvore. O estado das flags é por oficina e assíncrono, então
    /// não cabe nesta propriedade — quem precisa do estado real consulta <see cref="EfeitosAsync"/>,
    /// que já degrada, ou <see cref="NivelAsync"/>, que devolve <c>null</c>.
    /// </summary>
    public bool Disponivel => true;

    public async Task<NivelDaEquipe?> NivelAsync(Guid tenantId, Guid userId, CancellationToken ct)
    {
        var niveis = await NiveisAsync(tenantId, [userId], ct);
        return niveis.TryGetValue(userId, out var nivel) ? nivel : null;
    }

    public async Task<IReadOnlyDictionary<Guid, NivelDaEquipe>> NiveisAsync(
        Guid tenantId, IReadOnlyCollection<Guid> userIds, CancellationToken ct)
    {
        var vazio = new Dictionary<Guid, NivelDaEquipe>();

        var ids = userIds.Distinct().ToArray();
        if (ids.Length == 0) return vazio;
        if (!await LigadoAsync(tenantId, ct)) return vazio;

        var perfis = await _db.TeamMemberProfiles.AsNoTracking()
            .Where(p => p.TenantId == tenantId && ids.Contains(p.UserId) && p.TeamLevelId != null)
            .Select(p => new { p.UserId, NivelId = p.TeamLevelId!.Value, p.Points, p.LevelSince })
            .ToListAsync(ct);

        if (perfis.Count == 0) return vazio;

        var nivelIds = perfis.Select(p => p.NivelId).Distinct().ToArray();
        var niveis = await _db.TeamLevels.AsNoTracking()
            .Where(n => n.TenantId == tenantId && nivelIds.Contains(n.Id))
            .Select(n => new { n.Id, n.Name, n.Color, n.Order })
            .ToDictionaryAsync(n => n.Id, ct);

        var saida = new Dictionary<Guid, NivelDaEquipe>();
        foreach (var perfil in perfis)
        {
            // Nível apagado depois de atribuído: o perfil fica sem selo em vez de quebrar a tela.
            if (!niveis.TryGetValue(perfil.NivelId, out var nivel)) continue;
            saida[perfil.UserId] = new NivelDaEquipe(
                nivel.Id, nivel.Name, nivel.Color, nivel.Order, perfil.Points, perfil.LevelSince);
        }

        return saida;
    }

    public async Task<EfeitosDoNivel> EfeitosAsync(Guid tenantId, Guid userId, CancellationToken ct)
    {
        var efeitos = await EfeitosAsync(tenantId, (IReadOnlyCollection<Guid>)new[] { userId }, ct);
        return efeitos.TryGetValue(userId, out var e) ? e : EfeitosDoNivel.Neutro;
    }

    public async Task<IReadOnlyDictionary<Guid, EfeitosDoNivel>> EfeitosAsync(
        Guid tenantId, IReadOnlyCollection<Guid> userIds, CancellationToken ct)
    {
        var vazio = new Dictionary<Guid, EfeitosDoNivel>();

        var ids = userIds.Distinct().ToArray();
        if (ids.Length == 0) return vazio;
        if (!await LigadoAsync(tenantId, ct)) return vazio;

        var perfis = await _db.TeamMemberProfiles.AsNoTracking()
            .Where(p => p.TenantId == tenantId && ids.Contains(p.UserId) && p.TeamLevelId != null)
            .Select(p => new { p.UserId, NivelId = p.TeamLevelId!.Value })
            .ToListAsync(ct);

        if (perfis.Count == 0) return vazio;

        var nivelIds = perfis.Select(p => p.NivelId).Distinct().ToArray();
        var efeitosPorNivel = await _db.TeamLevels.AsNoTracking()
            .Where(n => n.TenantId == tenantId && nivelIds.Contains(n.Id))
            .Select(n => new { n.Id, n.EffectsJson })
            .ToDictionaryAsync(n => n.Id, n => EfeitosDoNivel.Ler(n.EffectsJson), ct);

        var saida = new Dictionary<Guid, EfeitosDoNivel>();
        foreach (var perfil in perfis)
            saida[perfil.UserId] = efeitosPorNivel.TryGetValue(perfil.NivelId, out var e) ? e : EfeitosDoNivel.Neutro;

        return saida;
    }

    /// <summary>As duas flags de NIVEIS §4: a geral do módulo e a do lado equipe.</summary>
    private async Task<bool> LigadoAsync(Guid tenantId, CancellationToken ct) =>
        await _db.TenantSettings.AsNoTracking()
            .Where(s => s.TenantId == tenantId)
            .Select(s => s.TiersEnabled && s.TeamLevelsEnabled)
            .FirstOrDefaultAsync(ct);
}
