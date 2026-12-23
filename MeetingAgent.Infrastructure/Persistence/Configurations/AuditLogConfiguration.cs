using MeetingAgent.Domain.Auditing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MeetingAgent.Infrastructure.Persistence.Configurations;

public sealed class AuditLogConfiguration : IEntityTypeConfiguration<AuditLog>
{
    public void Configure(EntityTypeBuilder<AuditLog> builder)
    {
        builder.HasKey(log => log.Id);
        builder.Property(log => log.Action).IsRequired().HasMaxLength(100);
        builder.Property(log => log.UserId).HasMaxLength(450);
        builder.Property(log => log.UserName).HasMaxLength(256);
        builder.HasIndex(log => log.TimestampUtc);
    }
}
