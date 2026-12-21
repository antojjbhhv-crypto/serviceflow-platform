using Microsoft.AspNetCore.Identity;

namespace ServiceFlow.Infrastructure.Identity;

public sealed class ServiceFlowRole : IdentityRole<Guid>
{
    public string Code { get; set; } = string.Empty;
}
