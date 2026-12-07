using MareAuto.Domain.Entities;
using MareAuto.Infrastructure.Data;
using MareAuto.Infrastructure.Data.Seed;
using MareAuto.Infrastructure.Services.Niveis;
using MareAuto.Infrastructure.Services.NiveisEquipe;
using Microsoft.EntityFrameworkCore;

namespace MareAuto.Tests.EfeitosDeNivel;

/// <summary>
/// Monta os níveis numa oficina de teste <b>pelo caminho do provisionamento REAL</b>:
/// <see cref="ProvisionarAsync"/> chama o mesmo <see cref="SeedData.SeedNiveisAsync"/> que roda no
/// arranque, e não uma escada inventada aqui.
///
/// <para>
/// Isso não é preciosismo. A escada padrão se adapta às flags de módulo da oficina (sem Financeiro
/// não há condição de inadimplência; sem Pesquisa não há NPS), o degrau base é o único sem regra, e a
/// marca Cliente+ nasce DESLIGADA e MANUAL. Uma fixture que criasse "um degrau com 10% de desconto"
/// na mão testaria um sistema que não existe — foi assim que um defeito passou por quase dois mil
/// testes nesta base.
/// </para>
///
/// <para>
/// As flags continuam DESLIGADAS depois de provisionar, exatamente como em produção (semear a régua é
/// dar o que configurar, não ligar a feature). Quem quer o efeito ligado chama
/// <see cref="LigarAsync"/>.
/// </para>
/// </summary>
internal static class NiveisDeTeste
{
    /// <summary>
    /// A régua dos dois lados, como no provisionamento. Chame com um contexto SEM recorte de tenant
    /// (o seed roda fora de requisição).
    /// </summary>
    public static Task ProvisionarAsync(AppDbContext db, Guid tenantId) =>
        SeedData.SeedNiveisAsync(db, tenantId, default);

    /// <summary>
    /// Liga o módulo na oficina (o que o dono faz em Configurações › Módulos). <paramref name="vip"/>
    /// liga a marca Cliente+, que tem chave própria.
    /// </summary>
    public static async Task LigarAsync(AppDbContext db, Guid tenantId, bool cliente = true,
        bool equipe = true, bool vip = false)
    {
        var settings = await db.TenantSettings.IgnoreQueryFilters().FirstAsync(s => s.TenantId == tenantId);
        settings.TiersEnabled = true;
        settings.CustomerTiersEnabled = cliente;
        settings.TeamLevelsEnabled = equipe;

        if (vip)
        {
            var marca = await db.CustomerVipSettings.IgnoreQueryFilters().FirstAsync(v => v.TenantId == tenantId);
            marca.Enabled = true;
        }

        await db.SaveChangesAsync();
    }

    /// <summary>Um degrau da escada pelo nome ("Cliente Ouro"), como a oficina o vê na tela.</summary>
    public static Task<CustomerTier> DegrauAsync(AppDbContext db, Guid tenantId, string nome) =>
        db.CustomerTiers.IgnoreQueryFilters().FirstAsync(t => t.TenantId == tenantId && t.Name == nome);

    /// <summary>Troca os benefícios de um degrau (é o que a tela de Níveis faz ao salvar).</summary>
    public static async Task AjustarBeneficiosAsync(AppDbContext db, Guid tenantId, string nomeDoDegrau,
        BeneficiosDeNivel beneficios)
    {
        var degrau = await DegrauAsync(db, tenantId, nomeDoDegrau);
        degrau.BenefitsJson = BeneficiosDeNivel.Gravar(beneficios.Normalizar());
        await db.SaveChangesAsync();
    }

    /// <summary>Benefícios da marca Cliente+ (fonte "vip" do melhor-dos-dois).</summary>
    public static async Task AjustarBeneficiosDoVipAsync(AppDbContext db, Guid tenantId, BeneficiosDeNivel beneficios)
    {
        var marca = await db.CustomerVipSettings.IgnoreQueryFilters().FirstAsync(v => v.TenantId == tenantId);
        marca.BenefitsJson = BeneficiosDeNivel.Gravar(beneficios.Normalizar());
        await db.SaveChangesAsync();
    }

    /// <summary>
    /// Põe o cliente num degrau (o que o worker grava em <c>CustomerTierState</c>) e, opcionalmente,
    /// marca Cliente+ na mão, como o dono faz.
    /// </summary>
    public static async Task ClassificarAsync(AppDbContext db, Guid tenantId, Guid clienteId,
        string? nomeDoDegrau = null, bool vip = false)
    {
        Guid? tierId = nomeDoDegrau is null ? null : (await DegrauAsync(db, tenantId, nomeDoDegrau)).Id;

        var estado = await db.CustomerTierStates.IgnoreQueryFilters()
            .FirstOrDefaultAsync(e => e.TenantId == tenantId && e.CustomerId == clienteId);

        if (estado is null)
        {
            estado = new CustomerTierState { TenantId = tenantId, CustomerId = clienteId };
            db.CustomerTierStates.Add(estado);
        }

        estado.TierId = tierId;
        estado.TierSince = DateTime.UtcNow;
        estado.IsVip = vip;
        estado.VipManual = vip ? true : null;
        estado.VipSince = vip ? DateTime.UtcNow : null;
        estado.CalculatedAt = DateTime.UtcNow;

        await db.SaveChangesAsync();
    }

    /// <summary>Um degrau da equipe pelo nome ("Mecânico II").</summary>
    public static Task<TeamLevel> NivelDaEquipeAsync(AppDbContext db, Guid tenantId, string nome) =>
        db.TeamLevels.IgnoreQueryFilters().FirstAsync(n => n.TenantId == tenantId && n.Name == nome);

    /// <summary>Troca os efeitos de um degrau da equipe (o que a tela de Níveis › Equipe salva).</summary>
    public static async Task AjustarEfeitosAsync(AppDbContext db, Guid tenantId, string nomeDoNivel,
        EfeitosDoNivel efeitos)
    {
        var nivel = await NivelDaEquipeAsync(db, tenantId, nomeDoNivel);
        nivel.EffectsJson = EfeitosDoNivel.Gravar(efeitos);
        await db.SaveChangesAsync();
    }

    /// <summary>Põe a pessoa num degrau da equipe (o que o worker grava em <c>TeamMemberProfile</c>).</summary>
    public static async Task PromoverAsync(AppDbContext db, Guid tenantId, Guid userId, string nomeDoNivel)
    {
        var nivel = await NivelDaEquipeAsync(db, tenantId, nomeDoNivel);

        var perfil = await db.TeamMemberProfiles.IgnoreQueryFilters()
            .FirstOrDefaultAsync(p => p.TenantId == tenantId && p.UserId == userId);

        if (perfil is null)
        {
            perfil = new TeamMemberProfile { TenantId = tenantId, UserId = userId };
            db.TeamMemberProfiles.Add(perfil);
        }

        perfil.TeamLevelId = nivel.Id;
        perfil.LevelSince = DateTime.UtcNow;
        perfil.CalculatedAt = DateTime.UtcNow;

        await db.SaveChangesAsync();
    }
}
