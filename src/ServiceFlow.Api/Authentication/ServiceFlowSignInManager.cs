using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using ServiceFlow.Infrastructure.Identity;

namespace ServiceFlow.Api.Authentication;

public sealed class ServiceFlowSignInManager : SignInManager<ServiceFlowUser>
{
    public ServiceFlowSignInManager(
        UserManager<ServiceFlowUser> userManager,
        IHttpContextAccessor contextAccessor,
        IUserClaimsPrincipalFactory<ServiceFlowUser> claimsFactory,
        IOptions<IdentityOptions> optionsAccessor,
        ILogger<SignInManager<ServiceFlowUser>> logger,
        IAuthenticationSchemeProvider schemes,
        IUserConfirmation<ServiceFlowUser> confirmation)
        : base(userManager, contextAccessor, claimsFactory, optionsAccessor, logger, schemes, confirmation)
    {
    }

    public override async Task<bool> CanSignInAsync(ServiceFlowUser user)
    {
        if (!string.Equals(user.Status, "ACTIVE", StringComparison.Ordinal))
        {
            return false;
        }

        return await base.CanSignInAsync(user);
    }
}
