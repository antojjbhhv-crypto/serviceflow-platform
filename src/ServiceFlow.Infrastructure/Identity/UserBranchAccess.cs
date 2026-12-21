namespace ServiceFlow.Infrastructure.Identity;

public sealed class UserBranchAccess
{
    public Guid UserId { get; set; }

    public Guid BranchId { get; set; }

    public string? AccessScope { get; set; }

    public DateTimeOffset GrantedAt { get; set; } = DateTimeOffset.UtcNow;
}
