using MareAuto.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MareAuto.Infrastructure.Data.Configurations;

/// <summary>
/// <c>acceptance_records</c> (DOMINIO §2.6): a prova jurídica. Nada aqui é atualizado depois de
/// gravado — por isso não tem <c>xmin</c>: um aceite não se edita, cria-se outro.
/// </summary>
public sealed class AcceptanceRecordConfiguration : IEntityTypeConfiguration<AcceptanceRecord>
{
    public void Configure(EntityTypeBuilder<AcceptanceRecord> b)
    {
        b.ToTable("acceptance_records");
        b.HasKey(a => a.Id);

        b.Property(a => a.Kind).HasConversion<string>().HasMaxLength(20).IsRequired();
        b.Property(a => a.Method).HasConversion<string>().HasMaxLength(20).IsRequired();
        b.Property(a => a.SignerName).HasMaxLength(120).IsRequired();
        b.Property(a => a.SignerDocument).HasMaxLength(14);
        b.Property(a => a.Relationship).HasMaxLength(60);
        b.Property(a => a.DecisionChannel).HasConversion<string>().HasMaxLength(20);
        b.Property(a => a.Ip).HasMaxLength(45);
        b.Property(a => a.UserAgent).HasMaxLength(300);
        b.Property(a => a.DocumentHash).HasMaxLength(64).IsRequired();

        b.HasIndex(a => new { a.TenantId, a.ServiceOrderId, a.Kind });
    }
}
