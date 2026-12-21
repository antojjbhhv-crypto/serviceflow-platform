namespace ServiceFlow.Domain.Operations;

public sealed class CustomerUserAccount
{
    public Guid CustomerId { get; set; }

    public Guid UserId { get; set; }

    public Guid? ContactId { get; set; }

    public string Status { get; set; } = "ACTIVE";

    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}
