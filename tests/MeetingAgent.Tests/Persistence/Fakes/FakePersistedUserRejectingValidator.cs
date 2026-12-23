using MeetingAgent.Infrastructure.Identity;
using Microsoft.AspNetCore.Identity;

namespace MeetingAgent.Tests.Persistence.Fakes;

public sealed class FakePersistedUserRejectingValidator : IUserValidator<ApplicationUser>
{
    public async Task<IdentityResult> ValidateAsync(UserManager<ApplicationUser> manager, ApplicationUser user)
        => await manager.FindByIdAsync(user.Id) is null
            ? IdentityResult.Success
            : IdentityResult.Failed(new IdentityError { Description = "Atualização recusada." });
}
