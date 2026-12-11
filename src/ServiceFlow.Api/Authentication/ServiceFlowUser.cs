using Microsoft.AspNetCore.Identity;

namespace ServiceFlow.Api.Authentication;

public sealed class ServiceFlowUser : IdentityUser<Guid>
{
    public string DisplayName { get; set; } = string.Empty;

    public ICollection<string> Roles { get; } = new List<string>();
}
