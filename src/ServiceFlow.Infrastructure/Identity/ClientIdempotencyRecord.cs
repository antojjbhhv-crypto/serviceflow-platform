namespace ServiceFlow.Infrastructure.Identity;

public sealed class ClientIdempotencyRecord
{
    public Guid Id { get; set; }

    public Guid UserId { get; set; }

    public string ScopeKind { get; set; } = string.Empty;

    public Guid? BranchId { get; set; }

    public string Method { get; set; } = "POST";

    public string Endpoint { get; set; } = string.Empty;

    public byte[] KeyHash { get; set; } = [];

    public byte[] Fingerprint { get; set; } = [];

    public int ResponseStatus { get; set; }

    public byte[] ResponseBody { get; set; } = [];

    public string ResponseHeaders { get; set; } = "[]";

    public string? ResourceType { get; set; }

    public Guid? ResourceId { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset ExpiresAt { get; set; }
}
