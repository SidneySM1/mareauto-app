using MareAuto.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MareAuto.Infrastructure.Data.Configurations;

public sealed class OutboxMessageConfiguration : IEntityTypeConfiguration<OutboxMessage>
{
    public void Configure(EntityTypeBuilder<OutboxMessage> b)
    {
        b.ToTable("outbox_messages");
        b.HasKey(m => m.Id);

        b.Property(m => m.Channel).HasConversion<string>().HasMaxLength(20);
        b.Property(m => m.Destination).HasMaxLength(160).IsRequired();
        b.Property(m => m.Body).IsRequired();
        b.Property(m => m.MediaType).HasMaxLength(20);
        b.Property(m => m.MediaName).HasMaxLength(160);
        b.Property(m => m.EventKey).HasMaxLength(60).IsRequired();
        b.Property(m => m.EntityType).HasMaxLength(40);
        b.Property(m => m.DedupeKey).HasMaxLength(200).IsRequired();
        // Parâmetros do template da Meta em JSON (ParametrosDaMeta): sem teto de tamanho, como o
        // Body — são até 7 valores de até 800 caracteres, e a coluna é lida inteira ou não é lida.
        b.Property(m => m.TemplateParamsJson).HasColumnType("text");
        // 200: o token do link público tem 43 caracteres (32 bytes em base64url); a folga é para
        // o dia em que ele mudar de forma, e o custo de `varchar(200)` nulo é zero.
        b.Property(m => m.TemplateButtonParam).HasMaxLength(200);
        b.Property(m => m.Status).HasConversion<string>().HasMaxLength(20);
        b.Property(m => m.SuppressedReason).HasConversion<string>().HasMaxLength(20);
        b.Property(m => m.LastError).HasMaxLength(400);
        b.Property(m => m.ProviderMessageId).HasMaxLength(120);
        b.Property(m => m.IdempotencyKey).HasMaxLength(80);

        // O worker pesca por (tenant, status, scheduled_for); as telas leem por cliente e por chave de dedupe.
        b.HasIndex(m => new { m.TenantId, m.Status, m.ScheduledFor });
        b.HasIndex(m => new { m.TenantId, m.CustomerId, m.CreatedAt }).IsDescending(false, false, true);
        b.HasIndex(m => new { m.TenantId, m.DedupeKey, m.CreatedAt }).IsDescending(false, false, true);
        b.HasIndex(m => new { m.TenantId, m.EntityType, m.EntityId });
        // Idempotency-Key do envio avulso: a segunda chamada com a mesma chave não cria outra mensagem.
        b.HasIndex(m => new { m.TenantId, m.IdempotencyKey })
            .IsUnique()
            .HasFilter("idempotency_key IS NOT NULL");
    }
}
