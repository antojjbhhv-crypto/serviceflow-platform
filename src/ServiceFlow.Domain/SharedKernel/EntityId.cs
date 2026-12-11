namespace ServiceFlow.Domain.SharedKernel;

public readonly struct EntityId
{
    public EntityId(Guid value)
    {
        Value = value;
    }

    public Guid Value { get; }

    public bool IsEmpty => Value == Guid.Empty;

    public static EntityId New() => new(Guid.NewGuid());

    public override string ToString() => Value.ToString("D");
}
