using ServiceFlow.Domain.Operations;
using Xunit;

namespace ServiceFlow.UnitTests.Operations;

public sealed class CustomerLifecycleRulesTests
{
    [Fact]
    public void Customer_deactivate_and_reactivate_follow_status_transitions()
    {
        var customer = Customer.Create(Guid.NewGuid(), "ACME", "Owner", "+1", "a@test", "Address");

        Assert.Throws<InvalidOperationException>(() => customer.Activate());
        customer.Deactivate();
        Assert.Equal(CustomerStatus.Inactive, customer.Status);
        Assert.Throws<InvalidOperationException>(() => customer.Deactivate());
        customer.Activate();
        Assert.Equal(CustomerStatus.Active, customer.Status);
    }

    [Fact]
    public void Customer_archive_requires_inactive_status_and_reason_and_makes_customer_immutable()
    {
        var customer = Customer.Create(Guid.NewGuid(), "ACME", "Owner", "+1", "a@test", "Address");
        var adminId = Guid.NewGuid();
        var archivedAt = DateTimeOffset.UtcNow;

        Assert.Throws<InvalidOperationException>(() => customer.Archive(adminId, "duplicate", archivedAt));
        customer.Deactivate();
        Assert.Throws<ArgumentException>(() => customer.Archive(adminId, "   ", archivedAt));

        customer.Archive(adminId, "Customer requested closure.", archivedAt);

        Assert.True(customer.IsArchived);
        Assert.Equal(adminId, customer.ArchivedBy);
        Assert.Equal(archivedAt, customer.ArchivedAt);
        Assert.Equal("Customer requested closure.", customer.ArchiveReason);
        Assert.Equal(CustomerStatus.Inactive, customer.Status);
        Assert.Throws<InvalidOperationException>(() => customer.Update("New", "", "", "", ""));
        Assert.Throws<InvalidOperationException>(() => customer.Activate());
        Assert.Throws<InvalidOperationException>(() => customer.Archive(adminId, "again", archivedAt));
    }

    [Fact]
    public void Customer_contact_primary_and_deactivation_rules()
    {
        var contactId = Guid.NewGuid();
        var customerId = Guid.NewGuid();
        var contact = new CustomerContact(
            contactId,
            customerId,
            "Jane Doe",
            "jane@test",
            "+1",
            "Head",
            isPrimary: false);

        Assert.True(contact.IsActive);
        contact.MakePrimary();
        Assert.True(contact.IsPrimary);

        contact.Deactivate();
        Assert.False(contact.IsActive);
        Assert.False(contact.IsPrimary);
        Assert.Throws<InvalidOperationException>(() => contact.MakePrimary());
        Assert.Throws<InvalidOperationException>(() => contact.Deactivate());
    }
}
