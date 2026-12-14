using MareAuto.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MareAuto.Infrastructure.Data.Configurations;

public sealed class NotificationConfiguration : IEntityTypeConfiguration<Notification>
{
    public void Configure(EntityTypeBuilder<Notification> b)
    {
        b.ToTable("notifications");
        b.HasKey(n => n.Id);

        b.Property(n => n.EventKey).HasMaxLength(60).IsRequired();
        b.Property(n => n.Title).HasMaxLength(120).IsRequired();
        b.Property(n => n.Body).HasMaxLength(500).IsRequired();
        b.Property(n => n.Severity).HasConversion<string>().HasMaxLength(20);
        b.Property(n => n.EntityType).HasMaxLength(40);
        b.Property(n => n.Link).HasMaxLength(300).IsRequired();
        b.Property(n => n.DedupeKey).HasMaxLength(200).IsRequired();

        b.HasIndex(n => new { n.TenantId, n.UserId, n.ReadAt, n.CreatedAt })
            .IsDescending(false, false, false, true);

        // Único só entre as NÃO LIDAS: a mesma chave relida pode nascer de novo depois.
        b.HasIndex(n => new { n.TenantId, n.UserId, n.DedupeKey })
            .IsUnique()
            .HasFilter("read_at IS NULL");

        // A fila do `PushWorker`. PARCIAL de propósito: o índice só guarda o que ainda não foi
        // tratado, então ele não cresce com o histórico — a cada tique a consulta varre um punhado de
        // linhas, não a tabela inteira de notificações do ano.
        b.HasIndex(n => new { n.TenantId, n.CreatedAt })
            .HasDatabaseName("ix_notifications_push_pendente")
            .HasFilter("push_enviado_em IS NULL");
    }
}
