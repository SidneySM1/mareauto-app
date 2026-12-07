using MareAuto.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MareAuto.Infrastructure.Data.Configurations;

/// <summary>
/// <c>reminders</c> (DOMINIO §2.12). Sem FK nenhuma: cliente, veículo, plano, OS, agendamento,
/// orçamento, garantia e mensagem do outbox são Guid solto de outros módulos (PLANO §3) — o
/// integrador acrescenta as FKs na migration única.
/// </summary>
public sealed class ReminderConfiguration : IEntityTypeConfiguration<Reminder>
{
    public void Configure(EntityTypeBuilder<Reminder> b)
    {
        b.ToTable("reminders");
        b.HasKey(r => r.Id);

        b.Property(r => r.Type).HasConversion<string>().HasMaxLength(24).IsRequired();
        b.Property(r => r.Channel).HasConversion<string>().HasMaxLength(10).IsRequired();
        b.Property(r => r.Status).HasConversion<string>().HasMaxLength(12).IsRequired();
        b.Property(r => r.Message).HasMaxLength(Reminder.TamanhoMaximoDaMensagem);
        b.Property(r => r.DedupeKey).HasMaxLength(Reminder.TamanhoDaChave).IsRequired();

        // A LINHA MAIS IMPORTANTE DO MÓDULO (DOMINIO §2.12). É o banco — não o código — garantindo
        // que o mesmo lembrete não nasce duas vezes: dois ticks simultâneos, dois processos da API ou
        // um reinício depois do envio levam a mesma chave, e o segundo INSERT falha em vez de virar
        // uma segunda mensagem no WhatsApp do cliente. Índice único COMUM (sem HasFilter), que é o
        // que o SQLite dos testes aceita.
        b.HasIndex(r => new { r.TenantId, r.DedupeKey }).IsUnique();

        // Fila do dia por data e situação (TELAS §3.22) e a consulta dos jobs ("já existe lembrete
        // deste tipo para este veículo nos últimos 30 dias?").
        b.HasIndex(r => new { r.TenantId, r.Status, r.DueAt });
        b.HasIndex(r => new { r.TenantId, r.Type, r.Status, r.DueAt });

        // Ficha do cliente e do veículo (API §13 aceita clienteId/veiculoId; TELAS §3.14 e §3.17).
        b.HasIndex(r => new { r.TenantId, r.CustomerId, r.CreatedAt });
        b.HasIndex(r => new { r.TenantId, r.VehicleId, r.Type, r.CreatedAt });

        // "Esta OS já teve pós-entrega?" e "este agendamento já foi lembrado?" sem varrer a tabela.
        b.HasIndex(r => new { r.TenantId, r.ServiceOrderId });
        b.HasIndex(r => new { r.TenantId, r.AppointmentId });
    }
}
