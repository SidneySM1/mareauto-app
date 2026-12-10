using MareAuto.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MareAuto.Infrastructure.Data.Configurations;

/// <summary>
/// <c>quotes</c> (DOMINIO §2.7). Tem <c>xmin</c> por <c>ComXmin()</c> — que só vale no PostgreSQL e
/// deixa o SQLite dos testes em paz (armadilha 5 das notas de integração).
///
/// O índice único é <c>(TenantId, ServiceOrderId, Version)</c>: duas versões 2 na mesma OS tornariam
/// "a versão vigente" ambígua, e a ponte do módulo <c>os</c> (<c>OsBridge</c>) a resolve por
/// <c>ORDER BY version DESC</c>. Nada de índice PARCIAL aqui: o SQLite dos testes não tem
/// <c>HasFilter</c>, e um índice comum resolve.
/// </summary>
public sealed class QuoteConfiguration : IEntityTypeConfiguration<Quote>
{
    public void Configure(EntityTypeBuilder<Quote> b)
    {
        b.ToTable("quotes");
        b.HasKey(q => q.Id);
        b.ComXmin();

        b.Property(q => q.SentContentHash).HasMaxLength(64);
        b.Property(q => q.Status).HasConversion<string>().HasMaxLength(20).IsRequired();
        b.Property(q => q.DecisionChannel).HasConversion<string>().HasMaxLength(20);
        b.Property(q => q.RejectionReason).HasConversion<string>().HasMaxLength(20);
        b.Property(q => q.RejectionNote).HasMaxLength(200);

        b.Property(q => q.Version).IsRequired();
        b.Property(q => q.CurrentRound).IsRequired();

        foreach (var dinheiro in new[]
                 {
                     nameof(Quote.LaborTotal), nameof(Quote.PartsTotal), nameof(Quote.FeesTotal),
                     nameof(Quote.ThirdPartyTotal), nameof(Quote.DiscountTotal), nameof(Quote.Total),
                     nameof(Quote.ApprovedTotal),
                 })
            b.Property<decimal>(dinheiro).HasPrecision(12, 2);

        b.HasIndex(q => new { q.TenantId, q.ServiceOrderId, q.Version })
            .IsUnique().HasDatabaseName("ux_quotes_tenant_os_version");

        // Os dois caminhos de consulta: a Quote vigente da OS e o varredor de validade dos jobs.
        b.HasIndex(q => new { q.TenantId, q.ServiceOrderId });
        b.HasIndex(q => new { q.TenantId, q.Status, q.ValidUntil });

        // Os itens são PARTE do orçamento: morrem com ele.
        b.HasMany(q => q.Items).WithOne(i => i.Quote!).HasForeignKey(i => i.QuoteId)
            .OnDelete(DeleteBehavior.Cascade);

        b.Ignore(q => q.AceitaDecisao);
        b.Ignore(q => q.Editavel);
    }
}
