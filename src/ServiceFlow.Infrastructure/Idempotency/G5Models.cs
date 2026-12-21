namespace ServiceFlow.Infrastructure.Idempotency;

public enum G5Scope
{
    Branch = 1,
    Global = 2
}

public sealed record G5CommandRequest(
    Guid UserId,
    G5Scope Scope,
    Guid? BranchId,
    string Endpoint,
    string RouteTemplate,
    byte[] KeyHash,
    byte[] Fingerprint,
    Guid? CustomerId = null,
    Guid? ServiceRequestId = null,
    Guid? WorkOrderId = null,
    bool AllowCustomerMembership = false);

public sealed record G5Header(string Name, string Value);

public sealed record G5CommandOutcome(
    int StatusCode,
    byte[] Body,
    IReadOnlyList<G5Header> Headers,
    string? ResourceType,
    Guid? ResourceId)
{
    public static G5CommandOutcome Created(
        byte[] body,
        Guid resourceId,
        string resourceType,
        string location)
    {
        return new G5CommandOutcome(
            201,
            body,
            new[]
            {
                new G5Header("Location", location),
                new G5Header("Content-Type", "application/json; charset=utf-8")
            },
            resourceType,
            resourceId);
    }
}

public sealed record G5Response(
    int StatusCode,
    byte[] Body,
    IReadOnlyList<G5Header> Headers,
    bool Replayed);
