namespace ServiceFlow.Domain.Operations;

/// <summary>
/// Dedicated persisted system actor used only by trusted internal commands
/// (for example SYSTEM-initiated work-order cancellation). The row is seeded by
/// migration S72SystemActor with a NULL password hash and no roles, so it can
/// never authenticate through the human login flow.
/// </summary>
public static class SystemActor
{
    public static readonly Guid UserId = Guid.Parse("00000000-0000-0000-0000-000000000001");

    public const string UserName = "system";

    public const string NormalizedUserName = "SYSTEM";

    public const string Email = "system@serviceflow.local";

    public const string NormalizedEmail = "SYSTEM@SERVICEFLOW.LOCAL";

    public const string DisplayName = "ServiceFlow System";
}
