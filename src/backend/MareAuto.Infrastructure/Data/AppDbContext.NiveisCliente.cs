using MareAuto.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace MareAuto.Infrastructure.Data;

/// <summary>
/// DbSets do LADO CLIENTE do módulo <c>niveis</c> (NIVEIS §1 e §2): a escada, o estado por cliente,
/// o histórico e a configuração da marca Cliente+. O lado equipe tem a partial dele
/// (<c>AppDbContext.NiveisEquipe.cs</c>) e o arquivo principal <c>AppDbContext.cs</c> não é tocado
/// por módulo nenhum (CONTEXTO §4.2).
///
/// Todas são <c>TenantEntity</c>, então entram no filtro global — inclusive
/// <see cref="CustomerVipSettings"/>, que é singleton POR OFICINA e não global.
/// </summary>
public partial class AppDbContext
{
    /// <summary>Degraus da escada do cliente (NIVEIS §1.1).</summary>
    public DbSet<CustomerTier> CustomerTiers => Set<CustomerTier>();

    /// <summary>Estado de nível por cliente, 1:1 com <c>Customer</c> (NIVEIS §1.1 e §2.2).</summary>
    public DbSet<CustomerTierState> CustomerTierStates => Set<CustomerTierState>();

    /// <summary>Mudanças de degrau e de marca Cliente+, com o motivo em texto.</summary>
    public DbSet<CustomerTierHistory> CustomerTierHistory => Set<CustomerTierHistory>();

    /// <summary>Configuração da marca Cliente+: uma linha por oficina (NIVEIS §2.2).</summary>
    public DbSet<CustomerVipSettings> CustomerVipSettings => Set<CustomerVipSettings>();
}
