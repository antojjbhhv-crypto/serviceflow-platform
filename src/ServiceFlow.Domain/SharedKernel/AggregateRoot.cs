namespace ServiceFlow.Domain.SharedKernel;

public abstract class AggregateRoot : Entity
{
    private IDomainEvent[] _domainEvents = [];

    protected AggregateRoot(Guid id)
        : base(id)
    {
    }

    public IReadOnlyCollection<IDomainEvent> DomainEvents => _domainEvents;

    protected void AddDomainEvent(IDomainEvent domainEvent)
    {
        if (domainEvent is null)
        {
            throw new ArgumentNullException(nameof(domainEvent));
        }

        Array.Resize(ref _domainEvents, _domainEvents.Length + 1);
        _domainEvents[^1] = domainEvent;
    }

    public void ClearDomainEvents() => _domainEvents = [];
}
