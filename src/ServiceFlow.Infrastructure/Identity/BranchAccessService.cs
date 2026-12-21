using System.Data;
using Microsoft.EntityFrameworkCore;
using ServiceFlow.Infrastructure.Persistence;

namespace ServiceFlow.Infrastructure.Identity;

public sealed class BranchAccessService
{
    private readonly ServiceFlowDbContext _dbContext;

    public BranchAccessService(ServiceFlowDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    public async Task AssignFirstPrimaryBranchAsync(
        Guid userId,
        Guid branchId,
        CancellationToken cancellationToken = default)
    {
        await using var transaction = await _dbContext.Database.BeginTransactionAsync(
            IsolationLevel.ReadCommitted,
            cancellationToken);

        try
        {
            await EnsureBranchExistsAsync(branchId, cancellationToken);

            var user = await LockUserAsync(userId, "FOR UPDATE", cancellationToken);

            if (user.BranchId is not null)
            {
                throw new InvalidOperationException("The user already has a primary branch.");
            }

            var access = await _dbContext.UserBranchAccess.SingleOrDefaultAsync(
                item => item.UserId == userId && item.BranchId == branchId,
                cancellationToken);

            if (access is not null && access.AccessScope is not null)
            {
                throw new InvalidOperationException(
                    "The primary branch access row must have access_scope NULL.");
            }

            if (access is null)
            {
                _dbContext.UserBranchAccess.Add(new UserBranchAccess
                {
                    UserId = userId,
                    BranchId = branchId,
                    AccessScope = null,
                    GrantedAt = DateTimeOffset.UtcNow
                });
            }

            user.BranchId = branchId;
            user.UpdatedAt = DateTimeOffset.UtcNow;

            await _dbContext.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }
        catch
        {
            await transaction.RollbackAsync(CancellationToken.None);
            throw;
        }
    }

    public async Task ReassignPrimaryBranchAsync(
        Guid userId,
        Guid targetBranchId,
        bool createTargetAccess = false,
        CancellationToken cancellationToken = default)
    {
        await using var transaction = await _dbContext.Database.BeginTransactionAsync(
            IsolationLevel.ReadCommitted,
            cancellationToken);

        try
        {
            await EnsureBranchExistsAsync(targetBranchId, cancellationToken);

            var user = await LockUserAsync(userId, "FOR UPDATE", cancellationToken);

            if (user.BranchId is null)
            {
                throw new InvalidOperationException(
                    "The user has no primary branch; assign the first primary branch instead.");
            }

            if (user.BranchId == targetBranchId)
            {
                throw new InvalidOperationException("The user already belongs to the target branch.");
            }

            var previousBranchId = user.BranchId.Value;
            var targetAccess = await _dbContext.UserBranchAccess.SingleOrDefaultAsync(
                item => item.UserId == userId && item.BranchId == targetBranchId,
                cancellationToken);

            if (targetAccess is not null && targetAccess.AccessScope is not null)
            {
                throw new InvalidOperationException(
                    "The target branch access row must have access_scope NULL.");
            }

            if (targetAccess is null)
            {
                if (!createTargetAccess)
                {
                    throw new InvalidOperationException(
                        "The target branch requires an active user_branch_access row.");
                }

                _dbContext.UserBranchAccess.Add(new UserBranchAccess
                {
                    UserId = userId,
                    BranchId = targetBranchId,
                    AccessScope = null,
                    GrantedAt = DateTimeOffset.UtcNow
                });
            }

            user.BranchId = targetBranchId;
            user.UpdatedAt = DateTimeOffset.UtcNow;

            var previousAccess = await _dbContext.UserBranchAccess.SingleOrDefaultAsync(
                item => item.UserId == userId && item.BranchId == previousBranchId,
                cancellationToken);

            if (previousAccess is not null)
            {
                _dbContext.UserBranchAccess.Remove(previousAccess);
            }

            await _dbContext.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }
        catch
        {
            await transaction.RollbackAsync(CancellationToken.None);
            throw;
        }
    }

    public async Task GrantAdditionalBranchAccessAsync(
        Guid userId,
        Guid branchId,
        CancellationToken cancellationToken = default)
    {
        await using var transaction = await _dbContext.Database.BeginTransactionAsync(
            IsolationLevel.ReadCommitted,
            cancellationToken);

        try
        {
            await EnsureBranchExistsAsync(branchId, cancellationToken);

            var user = await LockUserAsync(userId, "FOR SHARE", cancellationToken);

            if (user.BranchId == branchId)
            {
                throw new InvalidOperationException(
                    "The primary branch access row is created by the primary branch protocol.");
            }

            var existing = await _dbContext.UserBranchAccess.SingleOrDefaultAsync(
                item => item.UserId == userId && item.BranchId == branchId,
                cancellationToken);

            if (existing is not null)
            {
                throw new InvalidOperationException("The branch access row already exists.");
            }

            _dbContext.UserBranchAccess.Add(new UserBranchAccess
            {
                UserId = userId,
                BranchId = branchId,
                AccessScope = null,
                GrantedAt = DateTimeOffset.UtcNow
            });

            await _dbContext.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }
        catch
        {
            await transaction.RollbackAsync(CancellationToken.None);
            throw;
        }
    }

    public async Task RevokeAdditionalBranchAccessAsync(
        Guid userId,
        Guid branchId,
        CancellationToken cancellationToken = default)
    {
        await using var transaction = await _dbContext.Database.BeginTransactionAsync(
            IsolationLevel.ReadCommitted,
            cancellationToken);

        try
        {
            var user = await LockUserAsync(userId, "FOR SHARE", cancellationToken);

            if (user.BranchId == branchId)
            {
                throw new InvalidOperationException(
                    "The primary branch access cannot be revoked without an atomic reassignment.");
            }

            var access = await _dbContext.UserBranchAccess.SingleOrDefaultAsync(
                item => item.UserId == userId && item.BranchId == branchId,
                cancellationToken);

            if (access is not null)
            {
                _dbContext.UserBranchAccess.Remove(access);
                await _dbContext.SaveChangesAsync(cancellationToken);
            }

            await transaction.CommitAsync(cancellationToken);
        }
        catch
        {
            await transaction.RollbackAsync(CancellationToken.None);
            throw;
        }
    }

    public async Task SetAccessScopeAsync(
        Guid userId,
        Guid branchId,
        string? accessScope,
        CancellationToken cancellationToken = default)
    {
        await using var transaction = await _dbContext.Database.BeginTransactionAsync(
            IsolationLevel.ReadCommitted,
            cancellationToken);

        try
        {
            var user = await LockUserAsync(userId, "FOR SHARE", cancellationToken);

            if (user.BranchId == branchId && accessScope is not null)
            {
                throw new InvalidOperationException(
                    "The primary branch access row must keep access_scope NULL.");
            }

            var access = await _dbContext.UserBranchAccess.SingleOrDefaultAsync(
                item => item.UserId == userId && item.BranchId == branchId,
                cancellationToken)
                ?? throw new KeyNotFoundException("The branch access row was not found.");

            access.AccessScope = accessScope;
            await _dbContext.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }
        catch
        {
            await transaction.RollbackAsync(CancellationToken.None);
            throw;
        }
    }

    private async Task<ServiceFlowUser> LockUserAsync(
        Guid userId,
        string lockClause,
        CancellationToken cancellationToken)
    {
        var user = lockClause == "FOR UPDATE"
            ? await _dbContext.Users
                .FromSqlInterpolated($"SELECT * FROM users WHERE id = {userId} FOR UPDATE")
                .SingleOrDefaultAsync(cancellationToken)
            : await _dbContext.Users
                .FromSqlInterpolated($"SELECT * FROM users WHERE id = {userId} FOR SHARE")
                .SingleOrDefaultAsync(cancellationToken);

        return user ?? throw new KeyNotFoundException("The user was not found.");
    }

    private async Task EnsureBranchExistsAsync(Guid branchId, CancellationToken cancellationToken)
    {
        if (!await _dbContext.Branches.AnyAsync(branch => branch.Id == branchId, cancellationToken))
        {
            throw new InvalidOperationException("The target branch was not found.");
        }
    }
}
