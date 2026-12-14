using MareAuto.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MareAuto.Infrastructure.Data.Configurations;

public sealed class PushSubscriptionConfiguration : IEntityTypeConfiguration<PushSubscription>
{
    public void Configure(EntityTypeBuilder<PushSubscription> b)
    {
        b.ToTable("push_subscriptions");
        b.HasKey(s => s.Id);

        // 500: endpoint do FCM tem ~200 caracteres e o da Mozilla ~110, mas a RFC 8030 não põe
        // limite — a folga é para não recusar inscrição de navegador que ninguém previu.
        b.Property(s => s.Endpoint).HasMaxLength(500).IsRequired();
        b.Property(s => s.P256dh).HasMaxLength(200).IsRequired();
        b.Property(s => s.Auth).HasMaxLength(60).IsRequired();
        b.Property(s => s.UserAgent).HasMaxLength(300);
        b.Property(s => s.UltimoErro).HasMaxLength(400);

        // O endpoint é único no MUNDO (é a URL que o serviço de push criou). O índice leva o tenant
        // junto por causa do filtro global, mas quem garante a unicidade de verdade é o endpoint:
        // reinscrever o mesmo navegador tem de ATUALIZAR a linha, nunca criar uma segunda — senão o
        // aparelho apitaria duas vezes para o mesmo aviso.
        b.HasIndex(s => new { s.TenantId, s.Endpoint }).IsUnique();

        // O worker busca por (tenant, usuário) e descarta as desativadas: é este o índice do laço.
        b.HasIndex(s => new { s.TenantId, s.UserId, s.DesativadaEm });
    }
}
