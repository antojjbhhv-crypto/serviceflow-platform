using System.Security.Claims;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;

namespace ServiceFlow.Api.Authentication;

public sealed class ServiceFlowClaimsPrincipalFactory : UserClaimsPrincipalFactory<ServiceFlowUser>
{
    public ServiceFlowClaimsPrincipalFactory(
        UserManager<ServiceFlowUser> userManager,
        IOptions<IdentityOptions> optionsAccessor)
        : base(userManager, optionsAccessor)
    {
    }

    protected override async Task<ClaimsIdentity> GenerateClaimsAsync(ServiceFlowUser user)
    {
        var identity = await base.GenerateClaimsAsync(user);

        foreach (var role in user.Roles)
        {
            identity.AddClaim(new Claim(ClaimTypes.Role, role));
        }

        return identity;
    }
}
