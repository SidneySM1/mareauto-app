using MareAuto.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace MareAuto.Infrastructure.Data;

/// <summary>DbSets do módulo <c>mensagens</c> (PLANO §3.14). O <c>AppDbContext.cs</c> não é tocado.</summary>
public partial class AppDbContext
{
    public DbSet<NotificationRule> NotificationRules => Set<NotificationRule>();
    public DbSet<MessageTemplate> MessageTemplates => Set<MessageTemplate>();
    public DbSet<Notification> Notifications => Set<Notification>();
    public DbSet<OutboxMessage> OutboxMessages => Set<OutboxMessage>();
    public DbSet<InboundMessage> InboundMessages => Set<InboundMessage>();
    public DbSet<UserNotificationPreference> UserNotificationPreferences => Set<UserNotificationPreference>();

    /// <summary>Aparelhos da equipe inscritos para push no navegador (ver <c>Services/Push</c>).</summary>
    public DbSet<PushSubscription> PushSubscriptions => Set<PushSubscription>();
}
