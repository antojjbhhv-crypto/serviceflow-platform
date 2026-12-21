using ServiceFlow.Domain.SharedKernel;

namespace ServiceFlow.Domain.Operations;

public sealed class CustomerContact : Entity
{
    public const string ActiveStatus = "ACTIVE";
    public const string InactiveStatus = "INACTIVE";

    private CustomerContact()
        : base(Guid.NewGuid())
    {
    }

    public CustomerContact(
        Guid id,
        Guid customerId,
        string fullName,
        string email,
        string phone,
        string position,
        bool isPrimary)
        : base(id)
    {
        CustomerId = customerId;
        FullName = fullName;
        Email = email;
        Phone = phone;
        Position = position;
        IsPrimary = isPrimary;
        Status = ActiveStatus;
        CreatedAt = DateTimeOffset.UtcNow;
    }

    public Guid CustomerId { get; private set; }

    public string FullName { get; private set; } = string.Empty;

    public string Email { get; private set; } = string.Empty;

    public string Phone { get; private set; } = string.Empty;

    public string Position { get; private set; } = string.Empty;

    public bool IsPrimary { get; private set; }

    public string Status { get; private set; } = ActiveStatus;

    public DateTimeOffset CreatedAt { get; private set; }

    public bool IsActive => Status == ActiveStatus;

    public void MakePrimary()
    {
        if (!IsActive)
        {
            throw new InvalidOperationException("Inactive contact cannot be primary.");
        }

        IsPrimary = true;
    }

    public void ClearPrimary() => IsPrimary = false;

    public void Deactivate()
    {
        if (!IsActive)
        {
            throw new InvalidOperationException("Contact is already inactive.");
        }

        Status = InactiveStatus;
        IsPrimary = false;
    }

    public void Anonymize()
    {
        FullName = "Anonymized contact";
        Email = string.Empty;
        Phone = string.Empty;
        Position = string.Empty;
        IsPrimary = false;
        Status = InactiveStatus;
    }
}
