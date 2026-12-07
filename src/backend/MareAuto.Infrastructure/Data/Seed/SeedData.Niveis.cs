using MareAuto.Domain.Entities;
using MareAuto.Infrastructure.Services.Niveis;
using MareAuto.Infrastructure.Services.NiveisEquipe;
using Microsoft.EntityFrameworkCore;

namespace MareAuto.Infrastructure.Data.Seed;

/// <summary>
/// Seed do módulo `niveis` (NIVEIS.md) — os DOIS lados num arquivo só, porque a ordem entre eles e a
/// ordem contra o resto do sistema é o que importa aqui, e separar em dois esconderia isso.
///
/// Duas coisas que não são óbvias e que os dois agentes dos módulos apontaram:
///
/// 1. <b>A régua do cliente depende das flags de módulo da oficina.</b> A regra padrão de NIVEIS §1.3
///    traz <c>inadimplente = false</c>, e esse dado só existe com o Financeiro ligado — que nasce
///    DESLIGADO. Semeada literalmente, Prata e Ouro nunca bateriam para ninguém e o sintoma seria "o
///    módulo não faz nada", sem erro nenhum. Por isso a escada é montada a partir das flags.
///
/// 2. <b>O recálculo do demo vai em <see cref="SeedData.DemoAposPlano"/>, não em <c>Demo</c>.</b> As
///    métricas saem de OS entregues, apontamento, garantia, NPS e plano preventivo. Rodar antes
///    deles daria aderência preventiva zerada para todo mundo e ninguém alcançaria Ouro — a demo
///    mostraria a feature funcionando errado, que é pior que não mostrar.
/// </summary>
public static partial class SeedData
{
    private static bool _hooksNiveisRegistrados;

    /// <summary>Registrado em <c>AddNiveisCliente()</c> e <c>AddNiveisEquipe()</c>; guarda contra registro duplicado.</summary>
    public static void RegistrarHooksNiveis()
    {
        if (_hooksNiveisRegistrados) return;
        _hooksNiveisRegistrados = true;
        PorTenant.Add(SeedNiveisAsync);
        DemoAposPlano.Add(SeedNiveisDemoAsync);
    }

    /// <summary>
    /// A régua padrão dos dois lados, em todo provisionamento. **As flags do módulo continuam
    /// desligadas**: semear a régua é dar o que configurar, não ligar a feature — quem liga é o dono
    /// em Configurações › Módulos.
    /// </summary>
    public static async Task SeedNiveisAsync(AppDbContext db, Guid tenantId, CancellationToken ct)
    {
        var settings = await db.TenantSettings.IgnoreQueryFilters()
            .AsNoTracking()
            .FirstOrDefaultAsync(s => s.TenantId == tenantId, ct);

        var temDegrau = await db.CustomerTiers.IgnoreQueryFilters().AnyAsync(t => t.TenantId == tenantId, ct);
        if (!temDegrau)
            db.CustomerTiers.AddRange(NiveisClienteSeedDefaults.Escada(
                tenantId,
                financeiro: settings?.FinanceEnabled ?? false,
                pesquisa: settings?.SurveyEnabled ?? true));

        var temVip = await db.CustomerVipSettings.IgnoreQueryFilters().AnyAsync(v => v.TenantId == tenantId, ct);
        if (!temVip) db.CustomerVipSettings.Add(NiveisClienteSeedDefaults.Vip(tenantId));

        if (!temDegrau || !temVip) await db.SaveChangesAsync(ct);

        // A rotina do lado equipe é a MESMA do botão "Restaurar padrão" e só acrescenta o que falta:
        // nunca sobrescreve requisito, cor ou efeito que a oficina editou.
        await NiveisEquipeSeedDefaults.GarantirPadroesAsync(db, tenantId, ct);
        await db.SaveChangesAsync(ct);
    }

    /// <summary>
    /// No tenant de demonstração: liga o módulo e classifica de verdade, pelos caminhos reais.
    ///
    /// Também marca UM cliente de Cliente+ na mão. É o que faz os dois selos aparecerem lado a lado
    /// na tela — a decisão central de NIVEIS §2 (a marca é separada da escada) só fica visível quando
    /// existe alguém que é, por exemplo, "Cliente" e "Cliente+" ao mesmo tempo.
    /// </summary>
    public static async Task SeedNiveisDemoAsync(AppDbContext db, Guid tenantId, CancellationToken ct)
    {
        var settings = await db.TenantSettings.IgnoreQueryFilters().FirstOrDefaultAsync(s => s.TenantId == tenantId, ct);
        if (settings is null) return;

        var jaLigado = settings.TiersEnabled;
        if (!jaLigado)
        {
            settings.TiersEnabled = true;
            settings.CustomerTiersEnabled = true;
            settings.TeamLevelsEnabled = true;
            settings.UpdatedAt = DateTime.UtcNow;
        }

        // A marca precisa estar ligada para o selo existir; o automático segue DESLIGADO (NIVEIS §2.2:
        // por padrão Cliente+ é na mão, e é o que a demo deve mostrar).
        var vip = await db.CustomerVipSettings.IgnoreQueryFilters().FirstOrDefaultAsync(v => v.TenantId == tenantId, ct);
        if (vip is not null && !vip.Enabled)
        {
            vip.Enabled = true;
            vip.UpdatedAt = DateTime.UtcNow;
        }

        await db.SaveChangesAsync(ct);
    }
}
