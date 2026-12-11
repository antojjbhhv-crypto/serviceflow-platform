using ServiceFlow.Domain.SharedKernel;
using Xunit;

namespace ServiceFlow.UnitTests.SharedKernel;

public sealed class EntityTests
{
    [Fact]
    public void EntityId_New_ReturnsNonEmptyValue()
    {
        var id = EntityId.New();

        Assert.False(id.IsEmpty);
        Assert.NotEqual(Guid.Empty, id.Value);
    }

    [Fact]
    public void Entity_WithEmptyId_Throws()
    {
        Assert.Throws<ArgumentException>(() => new TestEntity(Guid.Empty));
    }

    [Fact]
    public void AggregateRoot_AddsAndClearsDomainEvents()
    {
        var aggregate = new TestAggregate(Guid.NewGuid());
        var domainEvent = new TestDomainEvent(Guid.NewGuid(), DateTimeOffset.UtcNow);

        aggregate.Record(domainEvent);

        Assert.Single(aggregate.DomainEvents);
        Assert.Same(domainEvent, aggregate.DomainEvents.Single());

        aggregate.ClearDomainEvents();

        Assert.Empty(aggregate.DomainEvents);
    }

    [Fact]
    public void DomainEvent_ExposesIdentityAndTimestamp()
    {
        var eventId = Guid.NewGuid();
        var occurredAt = DateTimeOffset.UtcNow;
        IDomainEvent domainEvent = new TestDomainEvent(eventId, occurredAt);

        Assert.Equal(eventId, domainEvent.EventId);
        Assert.Equal(occurredAt, domainEvent.OccurredAt);
    }

    private sealed class TestEntity : Entity
    {
        public TestEntity(Guid id)
            : base(id)
        {
        }
    }

    private sealed class TestAggregate : AggregateRoot
    {
        public TestAggregate(Guid id)
            : base(id)
        {
        }

        public void Record(IDomainEvent domainEvent) => AddDomainEvent(domainEvent);
    }

    private sealed class TestDomainEvent : DomainEvent
    {
        public TestDomainEvent(Guid eventId, DateTimeOffset occurredAt)
            : base(eventId, occurredAt)
        {
        }
    }
}
