using MeetingAgent.Domain.Conversations;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MeetingAgent.Infrastructure.Persistence.Configurations;

public sealed class MessageConfiguration : IEntityTypeConfiguration<Message>
{
    public void Configure(EntityTypeBuilder<Message> builder)
    {
        builder.ToTable("Messages");
        builder.HasKey(message => message.Id);
        builder.Property(message => message.Direction).HasConversion<string>().HasMaxLength(20);
        builder.Property(message => message.Channel).HasConversion<string>().HasMaxLength(20);
        builder.Property(message => message.Kind)
            .HasConversion<string>()
            .HasMaxLength(30);
        builder.Property(message => message.Content).IsRequired();
        builder.Property(message => message.DetectedIntent).HasConversion<string>().HasMaxLength(30);
        builder.HasIndex(message => message.SentAtUtc);
    }
}
