using MareAuto.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MareAuto.Infrastructure.Data.Configurations;

/// <summary>
/// <c>attachments</c> (DOMINIO §2.6): tabela polimórfica. Os dois índices do documento cobrem as duas
/// leituras reais — "anexos desta entidade" e "galeria desta OS".
/// </summary>
public sealed class AttachmentConfiguration : IEntityTypeConfiguration<Attachment>
{
    public void Configure(EntityTypeBuilder<Attachment> b)
    {
        b.ToTable("attachments");
        b.HasKey(a => a.Id);

        b.Property(a => a.EntityType).HasMaxLength(40).IsRequired();
        b.Property(a => a.Kind).HasConversion<string>().HasMaxLength(20).IsRequired();
        b.Property(a => a.Stage).HasConversion<string>().HasMaxLength(20);
        b.Property(a => a.Slot).HasConversion<string>().HasMaxLength(20);
        b.Property(a => a.FileName).HasMaxLength(260).IsRequired();
        b.Property(a => a.ContentType).HasMaxLength(100).IsRequired();
        b.Property(a => a.StorageKey).HasMaxLength(400).IsRequired();
        b.Property(a => a.Url).HasMaxLength(600);
        b.Property(a => a.ThumbnailUrl).HasMaxLength(600);
        b.Property(a => a.Caption).HasMaxLength(200);
        b.Property(a => a.UploadStatus).HasConversion<string>().HasMaxLength(20).IsRequired();

        b.HasIndex(a => new { a.TenantId, a.EntityType, a.EntityId });
        b.HasIndex(a => new { a.TenantId, a.ServiceOrderId });
        b.HasIndex(a => new { a.TenantId, a.QuoteItemId });
    }
}
