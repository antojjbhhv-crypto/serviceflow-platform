namespace ServiceFlow.Infrastructure.Idempotency;

public interface IG5LockKeyStrategy
{
    long Compute(G5CommandRequest request);
}

public sealed class DefaultG5LockKeyStrategy : IG5LockKeyStrategy
{
    public static readonly DefaultG5LockKeyStrategy Instance = new();

    private DefaultG5LockKeyStrategy()
    {
    }

    public long Compute(G5CommandRequest request) =>
        IdempotencyLockKey.Compute(
            request.Scope,
            request.UserId,
            request.BranchId,
            "POST",
            request.Endpoint,
            request.KeyHash);
}
