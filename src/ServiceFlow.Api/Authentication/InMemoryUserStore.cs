using System.Collections.Concurrent;
using Microsoft.AspNetCore.Identity;

namespace ServiceFlow.Api.Authentication;

public sealed class InMemoryUserStore :
    IUserStore<ServiceFlowUser>,
    IUserPasswordStore<ServiceFlowUser>,
    IUserSecurityStampStore<ServiceFlowUser>
{
    private readonly ConcurrentDictionary<Guid, ServiceFlowUser> _users = new();
    private readonly ConcurrentDictionary<string, Guid> _byNormalizedUserName = new(StringComparer.Ordinal);

    public Task<IdentityResult> CreateAsync(ServiceFlowUser user, CancellationToken cancellationToken)
    {
        if (user.Id == Guid.Empty)
        {
            user.Id = Guid.NewGuid();
        }

        if (!_users.TryAdd(user.Id, user))
        {
            return Task.FromResult(Failed("duplicate_user", "User already exists."));
        }

        UpdateNameIndex(user, null);

        return Task.FromResult(IdentityResult.Success);
    }

    public Task<IdentityResult> DeleteAsync(ServiceFlowUser user, CancellationToken cancellationToken)
    {
        if (!_users.TryRemove(user.Id, out _))
        {
            return Task.FromResult(Failed("user_not_found", "User was not found."));
        }

        RemoveNameIndex(user);

        return Task.FromResult(IdentityResult.Success);
    }

    public Task<ServiceFlowUser?> FindByIdAsync(string userId, CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(userId, out var id))
        {
            return Task.FromResult<ServiceFlowUser?>(null);
        }

        _users.TryGetValue(id, out var user);

        return Task.FromResult(user);
    }

    public Task<ServiceFlowUser?> FindByNameAsync(string normalizedUserName, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(normalizedUserName) ||
            !_byNormalizedUserName.TryGetValue(normalizedUserName, out var id))
        {
            return Task.FromResult<ServiceFlowUser?>(null);
        }

        _users.TryGetValue(id, out var user);

        return Task.FromResult(user);
    }

    public Task<string?> GetNormalizedUserNameAsync(ServiceFlowUser user, CancellationToken cancellationToken) =>
        Task.FromResult(user.NormalizedUserName);

    public Task<string> GetUserIdAsync(ServiceFlowUser user, CancellationToken cancellationToken) =>
        Task.FromResult(user.Id.ToString());

    public Task<string?> GetUserNameAsync(ServiceFlowUser user, CancellationToken cancellationToken) =>
        Task.FromResult(user.UserName);

    public Task SetNormalizedUserNameAsync(ServiceFlowUser user, string? normalizedName, CancellationToken cancellationToken)
    {
        var previousName = user.NormalizedUserName;
        user.NormalizedUserName = normalizedName;
        UpdateNameIndex(user, previousName);

        return Task.CompletedTask;
    }

    public Task SetUserNameAsync(ServiceFlowUser user, string? userName, CancellationToken cancellationToken)
    {
        user.UserName = userName;

        return Task.CompletedTask;
    }

    public Task<IdentityResult> UpdateAsync(ServiceFlowUser user, CancellationToken cancellationToken)
    {
        if (!_users.ContainsKey(user.Id))
        {
            return Task.FromResult(Failed("user_not_found", "User was not found."));
        }

        _users[user.Id] = user;
        UpdateNameIndex(user, null);

        return Task.FromResult(IdentityResult.Success);
    }

    public Task<string?> GetPasswordHashAsync(ServiceFlowUser user, CancellationToken cancellationToken) =>
        Task.FromResult(user.PasswordHash);

    public Task<bool> HasPasswordAsync(ServiceFlowUser user, CancellationToken cancellationToken) =>
        Task.FromResult(!string.IsNullOrEmpty(user.PasswordHash));

    public Task SetPasswordHashAsync(ServiceFlowUser user, string? passwordHash, CancellationToken cancellationToken)
    {
        user.PasswordHash = passwordHash;

        return Task.CompletedTask;
    }

    public Task<string?> GetSecurityStampAsync(ServiceFlowUser user, CancellationToken cancellationToken) =>
        Task.FromResult(user.SecurityStamp);

    public Task SetSecurityStampAsync(ServiceFlowUser user, string stamp, CancellationToken cancellationToken)
    {
        user.SecurityStamp = stamp;

        return Task.CompletedTask;
    }

    public void Dispose()
    {
    }

    private void UpdateNameIndex(ServiceFlowUser user, string? previousName)
    {
        if (!string.IsNullOrWhiteSpace(previousName) &&
            !string.Equals(previousName, user.NormalizedUserName, StringComparison.Ordinal) &&
            _byNormalizedUserName.TryGetValue(previousName, out var previousId) &&
            previousId == user.Id)
        {
            _byNormalizedUserName.TryRemove(previousName, out _);
        }

        if (!string.IsNullOrWhiteSpace(user.NormalizedUserName))
        {
            _byNormalizedUserName[user.NormalizedUserName] = user.Id;
        }
    }

    private void RemoveNameIndex(ServiceFlowUser user)
    {
        if (!string.IsNullOrWhiteSpace(user.NormalizedUserName))
        {
            _byNormalizedUserName.TryRemove(user.NormalizedUserName, out _);
        }
    }

    private static IdentityResult Failed(string code, string description) =>
        IdentityResult.Failed(new IdentityError { Code = code, Description = description });
}
