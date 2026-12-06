using MareAuto.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MareAuto.Infrastructure.Data.Configurations;

public sealed class ScheduleBlockConfiguration : IEntityTypeConfiguration<ScheduleBlock>
{
    public void Configure(EntityTypeBuilder<ScheduleBlock> b)
    {
        b.ToTable("schedule_blocks");
        b.HasKey(x => x.Id);

        b.Property(x => x.Reason).HasMaxLength(120).IsRequired();
        b.Property(x => x.RecurrenceRule).HasMaxLength(200);

        // A agenda sempre pergunta "o que bloqueia esta semana?": o índice é por período.
        b.HasIndex(x => new { x.TenantId, x.StartAt, x.EndAt });
        b.HasIndex(x => new { x.TenantId, x.BayId });
        b.HasIndex(x => new { x.TenantId, x.MechanicId });

        // Bloqueio recorrente não tem fim previsível: a varredura precisa achá-lo por qualquer data.
        b.HasIndex(x => new { x.TenantId, x.RecurrenceRule });
    }
}
