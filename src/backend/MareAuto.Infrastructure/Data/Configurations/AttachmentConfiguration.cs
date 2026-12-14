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
        b.Property(a => a.TranscodeError).HasMaxLength(400);

        b.HasIndex(a => new { a.TenantId, a.EntityType, a.EntityId });
        b.HasIndex(a => new { a.TenantId, a.ServiceOrderId });
        b.HasIndex(a => new { a.TenantId, a.QuoteItemId });

        // A FILA DE CONVERSÃO DE VÍDEO, num índice PARCIAL.
        //
        // O `VideoWorker` pergunta "há vídeo para converter?" a cada 20 s, e a tabela de anexos é a
        // que mais cresce no produto (cinco fotos por entrada). Sem o filtro, cada tique varreria
        // todas as fotos de toda a história da oficina para achar nada. Com ele, o índice guarda só
        // o punhado de vídeos ainda não convertidos e some quando a fila esvazia.
        b.HasIndex(a => a.CreatedAt)
            .HasDatabaseName("ix_attachments_video_pendente")
            .HasFilter("kind = 'Video' AND transcoded_at IS NULL AND deleted_at IS NULL");
    }
}
