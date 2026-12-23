using System.Data.Common;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace MeetingAgent.Tests.Persistence.Fakes;

public sealed class FakeTransientFailureInterceptor : DbCommandInterceptor
{
    private readonly string _commandText;

    public FakeTransientFailureInterceptor(string commandText) => _commandText = commandText;

    public bool HasFailed { get; private set; }

    public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
        DbCommand command,
        CommandEventData eventData,
        InterceptionResult<DbDataReader> result,
        CancellationToken cancellationToken = default)
    {
        if (!HasFailed && command.CommandText.Contains(_commandText, StringComparison.Ordinal))
        {
            HasFailed = true;
            throw new TimeoutException("Falha transitória simulada.");
        }

        return ValueTask.FromResult(result);
    }
}
