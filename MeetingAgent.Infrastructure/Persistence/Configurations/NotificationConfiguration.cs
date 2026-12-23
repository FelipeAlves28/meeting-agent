using MeetingAgent.Domain.Notifications;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MeetingAgent.Infrastructure.Persistence.Configurations;

public sealed class NotificationConfiguration : IEntityTypeConfiguration<Notification>
{
    public void Configure(EntityTypeBuilder<Notification> builder)
    {
        builder.HasKey(notification => notification.Id);
        builder.Property(notification => notification.ImplanterUserId).IsRequired().HasMaxLength(450);
        builder.Property(notification => notification.Message).IsRequired();
        builder.Property(notification => notification.Reason).HasConversion<string>().HasMaxLength(40);

        builder.HasIndex(notification => new { notification.ImplanterUserId, notification.IsRead });
    }
}
