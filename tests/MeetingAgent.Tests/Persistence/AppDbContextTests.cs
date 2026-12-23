using MeetingAgent.Domain.Auditing;
using MeetingAgent.Domain.Clients;
using MeetingAgent.Domain.Conversations;
using MeetingAgent.Domain.Meetings;
using MeetingAgent.Domain.Notifications;
using MeetingAgent.Infrastructure.Persistence;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace MeetingAgent.Tests.Persistence;

public sealed class AppDbContextTests : IDisposable
{
    private static readonly DateTime Scheduled = new(2026, 8, 3, 14, 0, 0, DateTimeKind.Utc);

    private readonly SqliteConnection _connection = new("DataSource=:memory:");
    private readonly DbContextOptions<AppDbContext> _options;

    public AppDbContextTests()
    {
        _connection.Open();
        _options = new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_connection).Options;
        using var context = new AppDbContext(_options);
        context.Database.EnsureCreated();
    }

    public void Dispose() => _connection.Dispose();

    [Theory(DisplayName = "PG-16 Model não limita o tamanho dos textos de origem externa")]
    [InlineData(typeof(Message), nameof(Message.Content))]
    [InlineData(typeof(Message), nameof(Message.ActionTaken))]
    [InlineData(typeof(Meeting), nameof(Meeting.Title))]
    [InlineData(typeof(Meeting), nameof(Meeting.MeetingType))]
    [InlineData(typeof(Meeting), nameof(Meeting.Description))]
    [InlineData(typeof(Meeting), nameof(Meeting.MeetingLink))]
    [InlineData(typeof(Meeting), nameof(Meeting.ExternalCalendarEventId))]
    [InlineData(typeof(MeetingContext), nameof(MeetingContext.RepresentativeName))]
    [InlineData(typeof(MeetingContext), nameof(MeetingContext.Observations))]
    [InlineData(typeof(MeetingContext), nameof(MeetingContext.AdditionalNotes))]
    [InlineData(typeof(Client), nameof(Client.ContactName))]
    [InlineData(typeof(Client), nameof(Client.CompanyName))]
    [InlineData(typeof(Client), nameof(Client.Email))]
    [InlineData(typeof(Client), nameof(Client.PhoneNumber))]
    [InlineData(typeof(Notification), nameof(Notification.Message))]
    [InlineData(typeof(AuditLog), nameof(AuditLog.Details))]
    public void Model_WhenTextComesFromExternalSource_ShouldNotLimitLength(Type entity, string property)
    {
        using var context = new AppDbContext(_options);

        var column = context.Model.GetEntityTypes().Single(type => type.ClrType == entity).FindProperty(property);

        Assert.NotNull(column);
        Assert.Null(column.GetMaxLength());
    }

    [Fact(DisplayName = "PG-09 Excluir a reunião exclui a conversa e as mensagens")]
    public async Task ExecuteDelete_WhenMeetingHasConversation_ShouldCascadeToConversationAndMessages()
    {
        await SaveMeetingAsync();
        await using var context = new AppDbContext(_options);
        Assert.Equal(1, await context.Set<Message>().CountAsync());

        await context.Meetings.ExecuteDeleteAsync();

        Assert.Equal(0, await context.Set<Conversation>().CountAsync());
        Assert.Equal(0, await context.Set<Message>().CountAsync());
    }

    [Fact(DisplayName = "PG-09 Excluir cliente com reunião é rejeitado")]
    public async Task ExecuteDelete_WhenClientHasMeeting_ShouldBeRejected()
    {
        await SaveMeetingAsync();
        await using var context = new AppDbContext(_options);

        await Assert.ThrowsAsync<SqliteException>(() => context.Clients.ExecuteDeleteAsync());

        Assert.Equal(1, await context.Clients.CountAsync());
    }

    [Fact(DisplayName = "PG-08 Uma segunda conversa para a mesma reunião é rejeitada")]
    public async Task Insert_WhenMeetingAlreadyHasConversation_ShouldBeRejected()
    {
        await SaveMeetingAsync();
        await using var context = new AppDbContext(_options);

        await Assert.ThrowsAsync<SqliteException>(() => context.Database.ExecuteSqlRawAsync(
            "INSERT INTO Conversations (MeetingId, Channel, StartedAtUtc, LastInteractionAtUtc) SELECT MeetingId, Channel, StartedAtUtc, LastInteractionAtUtc FROM Conversations"));
    }

    [Fact(DisplayName = "PG-12 ProposedRescheduleSlots preserva os instantes em ticks separados por ponto e vírgula")]
    public async Task SaveChanges_WhenMeetingHasProposedSlots_ShouldRoundTripInstantsAsTicks()
    {
        DateTime[] slots = [Scheduled.AddDays(1).AddTicks(1234567), Scheduled.AddDays(2)];
        await SaveMeetingAsync(slots);
        await using var context = new AppDbContext(_options);

        var persisted = (await context.Meetings.AsNoTracking().SingleAsync()).ProposedRescheduleSlots;
        var stored = await context.Database.SqlQueryRaw<string>("SELECT ProposedRescheduleSlots AS Value FROM Meetings").SingleAsync();

        Assert.Equal(slots, persisted);
        Assert.All(persisted, slot => Assert.Equal(DateTimeKind.Utc, slot.Kind));
        Assert.Equal($"{slots[0].Ticks};{slots[1].Ticks}", stored);
    }

    [Fact(DisplayName = "PG-13 Enums são gravados como texto")]
    public async Task SaveChanges_WhenEntityHasEnums_ShouldStoreNames()
    {
        await SaveMeetingAsync();
        await using var context = new AppDbContext(_options);

        var stored = await context.Database
            .SqlQueryRaw<string>("SELECT m.Status || ',' || c.Channel || ',' || s.Direction || ',' || s.Kind AS Value FROM Meetings m JOIN Conversations c ON c.MeetingId = m.Id JOIN Messages s ON s.ConversationId = c.Id")
            .SingleAsync();

        Assert.Equal("Scheduled,WhatsApp,Inbound,ClientReply", stored);
    }

    private async Task SaveMeetingAsync(params DateTime[] proposedSlots)
    {
        await using var context = new AppDbContext(_options);
        var meeting = new Meeting("ana-id", "Ana", new Client("João", "XPTO", null, "+5511999990001"), "Implantação", Scheduled);
        meeting.StartConversation(MessageChannel.WhatsApp).AddInboundMessage("Sim");
        if (proposedSlots.Length > 0)
            meeting.RequestReschedule(proposedSlots);

        context.Meetings.Add(meeting);
        await context.SaveChangesAsync();
    }
}
