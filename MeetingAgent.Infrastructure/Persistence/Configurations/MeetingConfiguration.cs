using System.Globalization;
using MeetingAgent.Domain.Conversations;
using MeetingAgent.Domain.Meetings;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace MeetingAgent.Infrastructure.Persistence.Configurations;

public sealed class MeetingConfiguration : IEntityTypeConfiguration<Meeting>
{
    public void Configure(EntityTypeBuilder<Meeting> builder)
    {
        builder.HasKey(meeting => meeting.Id);
        builder.Property(meeting => meeting.ImplanterUserId).IsRequired().HasMaxLength(450);
        builder.Property(meeting => meeting.ImplanterName).IsRequired().HasMaxLength(256);
        builder.Property(meeting => meeting.Title).IsRequired();
        builder.Property(meeting => meeting.Status).HasConversion<string>().HasMaxLength(30);

        ConfigureContext(builder);
        ConfigureProposedRescheduleSlots(builder);

        builder.HasIndex(meeting => meeting.ImplanterUserId);
        builder.HasIndex(meeting => meeting.ScheduledAtUtc);

        builder
            .HasOne(meeting => meeting.Client)
            .WithMany()
            .HasForeignKey(meeting => meeting.ClientId)
            .OnDelete(DeleteBehavior.Restrict);

        builder
            .HasOne(meeting => meeting.Conversation)
            .WithOne()
            .HasForeignKey<Conversation>(conversation => conversation.MeetingId)
            .OnDelete(DeleteBehavior.Cascade);
    }

    private static void ConfigureContext(EntityTypeBuilder<Meeting> builder)
    {
        builder.OwnsOne(meeting => meeting.Context, context =>
        {
            context.Property(value => value.RepresentativeName)
                .HasColumnName("ContextRepresentativeName");
            context.Property(value => value.Observations)
                .HasColumnName("ContextObservations");
            context.Property(value => value.AdditionalNotes)
                .HasColumnName("ContextAdditionalNotes");
            context.Property(value => value.EndUtc)
                .HasColumnName("ContextEndUtc");
        });
    }

    private static void ConfigureProposedRescheduleSlots(EntityTypeBuilder<Meeting> builder)
    {
        var converter = new ValueConverter<List<DateTime>, string>(
            slots => string.Join(';', slots.Select(slot => slot.Ticks.ToString(CultureInfo.InvariantCulture))),
            raw => string.IsNullOrEmpty(raw)
                ? new List<DateTime>()
                : raw.Split(';', StringSplitOptions.RemoveEmptyEntries)
                    .Select(value => new DateTime(long.Parse(value, CultureInfo.InvariantCulture), DateTimeKind.Utc))
                    .ToList());

        var comparer = new ValueComparer<List<DateTime>>(
            (left, right) => left!.SequenceEqual(right!),
            slots => slots.Aggregate(0, (hash, slot) => HashCode.Combine(hash, slot.GetHashCode())),
            slots => slots.ToList());

        builder.Ignore(meeting => meeting.ProposedRescheduleSlots);

        builder.Property<List<DateTime>>("_proposedRescheduleSlots")
            .HasConversion(converter, comparer)
            .HasColumnName("ProposedRescheduleSlots")
            .HasMaxLength(500);
    }
}
