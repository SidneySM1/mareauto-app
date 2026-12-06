using MareAuto.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MareAuto.Infrastructure.Data.Configurations;

public sealed class CustomerConfiguration : IEntityTypeConfiguration<Customer>
{
    public void Configure(EntityTypeBuilder<Customer> b)
    {
        b.ToTable("customers");
        b.HasKey(c => c.Id);

        b.Property(c => c.Type).HasConversion<string>().HasMaxLength(20).IsRequired();
        b.Property(c => c.Name).HasMaxLength(160).IsRequired();
        b.Property(c => c.TradeName).HasMaxLength(160);
        b.Property(c => c.Document).HasMaxLength(14);
        b.Property(c => c.Phone).HasMaxLength(13).IsRequired();
        b.Property(c => c.Phone2).HasMaxLength(13);
        b.Property(c => c.Email).HasMaxLength(160);
        b.Property(c => c.Street).HasMaxLength(160);
        b.Property(c => c.Number).HasMaxLength(20);
        b.Property(c => c.Complement).HasMaxLength(80);
        b.Property(c => c.District).HasMaxLength(80);
        b.Property(c => c.City).HasMaxLength(80);
        b.Property(c => c.State).HasMaxLength(2);
        b.Property(c => c.ZipCode).HasMaxLength(8);
        b.Property(c => c.Source).HasMaxLength(40);
        b.Property(c => c.PreferredChannel).HasConversion<string>().HasMaxLength(20).IsRequired();
        b.Property(c => c.DefaultDiscountPercent).HasPrecision(5, 2);
        b.Property(c => c.SearchText).HasMaxLength(600).IsRequired();

        // CPF/CNPJ único por tenant SÓ quando preenchido (RN-02): índice parcial, senão dois clientes
        // sem documento colidiriam.
        b.HasIndex(c => new { c.TenantId, c.Document })
            .IsUnique()
            .HasFilter("document IS NOT NULL")
            .HasDatabaseName("ux_customers_tenant_document");

        b.HasIndex(c => new { c.TenantId, c.Phone });
        b.HasIndex(c => new { c.TenantId, c.SearchText });
        // Aniversariantes do dia (BirthdayJob de `lembretes`) sem varrer a tabela.
        b.HasIndex(c => new { c.TenantId, c.BirthDate });

        b.HasMany(c => c.Contacts)
            .WithOne(x => x.Customer!)
            .HasForeignKey(x => x.CustomerId)
            .OnDelete(DeleteBehavior.Cascade);

        b.HasMany(c => c.Consents)
            .WithOne(x => x.Customer!)
            .HasForeignKey(x => x.CustomerId)
            .OnDelete(DeleteBehavior.Cascade);

        b.Ignore(c => c.PrimeiroNome);
        b.Ignore(c => c.NomeExibicao);
    }
}
