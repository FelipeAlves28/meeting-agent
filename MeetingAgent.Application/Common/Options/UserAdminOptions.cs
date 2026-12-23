namespace MeetingAgent.Application.Common.Options;

public sealed class UserAdminOptions
{
    public const string SectionName = "UserAdmin";

    public int TemporaryPasswordLength { get; set; } = 12;

    public int TemporaryPasswordTtlHours { get; set; } = 48;

    public int SessionTimeoutMinutes { get; set; } = 30;

    public string PublicBaseUrl { get; set; } = "http://localhost:5095";

    public string? InitialAdminEmail { get; set; }

    public string? InitialAdminPassword { get; set; }
}
