using Microsoft.AspNetCore.Identity;

namespace ServiceFlow.Infrastructure.Identity;

public sealed class ServiceFlowUser : IdentityUser<Guid>
{
    public ServiceFlowUser()
    {
        LockoutEnabled = true;
    }

    public Guid? BranchId { get; set; }

    public string DisplayName { get; set; } = string.Empty;

    public string Status { get; set; } = "ACTIVE";

    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;

    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
}
