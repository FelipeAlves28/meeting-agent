using Microsoft.EntityFrameworkCore.Storage;

namespace MeetingAgent.Tests.Persistence.Fakes;

public sealed class FakeRetryingExecutionStrategyFactory : IExecutionStrategyFactory
{
    private readonly ExecutionStrategyDependencies _dependencies;

    public FakeRetryingExecutionStrategyFactory(ExecutionStrategyDependencies dependencies) => _dependencies = dependencies;

    public IExecutionStrategy Create() => new RetryingExecutionStrategy(_dependencies);

    private sealed class RetryingExecutionStrategy : ExecutionStrategy
    {
        public RetryingExecutionStrategy(ExecutionStrategyDependencies dependencies)
            : base(dependencies, maxRetryCount: 2, maxRetryDelay: TimeSpan.FromMilliseconds(1))
        {
        }

        protected override bool ShouldRetryOn(Exception exception) => exception is TimeoutException;
    }
}
