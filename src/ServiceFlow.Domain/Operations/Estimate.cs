using System.Globalization;
using ServiceFlow.Domain.SharedKernel;

namespace ServiceFlow.Domain.Operations;

public enum EstimateStatus
{
    Draft,
    PendingApproval,
    Approved,
    Rejected
}

public enum EstimateItemKind
{
    Labor,
    Part,
    Extra
}

/// <summary>
/// Versioned repair estimate (M2 §10.13/§10.14, §11.6, ER §6.4, G9 rev 1 accepted
/// 2026-12-17). One row per (work_order_id, version); at most one APPROVED
/// estimate per work order. APPROVED is immutable; REJECTED is terminal and a new
/// version may be created from DRAFT or REJECTED with version + 1. Currency is
/// fixed per version and limited to the G9 allowlist (default EUR). Half-up
/// rounding is applied per line and rounded line totals are summed (EST-08).
/// G9: tax_rate (0..100, default 0) is stored on the version; tax_amount =
/// round(total * tax_rate / 100, 2) and total_with_tax = total + tax_amount.
/// valid_until is an optional UTC date: it must not be in the past and not more
/// than 365 days ahead at submit; approving or rejecting an expired pending
/// version gives ESTIMATE_EXPIRED and requires a new version.
/// </summary>
public sealed class Estimate : Entity
{
    public const string DefaultCurrency = "EUR";

    public const int MaxValidityDays = 365;

    public static readonly IReadOnlyList<string> AllowedCurrencies = new[]
    {
        "RUB",
        "USD",
        "EUR",
        "CNY",
        "KZT",
        "BYN",
        "UAH",
        "TRY",
        "GBP"
    };

    private Estimate()
        : base(Guid.NewGuid())
    {
    }

    private Estimate(
        Guid id,
        Guid workOrderId,
        int version,
        string currency,
        DateTimeOffset createdAt)
        : base(id)
    {
        WorkOrderId = workOrderId;
        Version = version;
        Status = EstimateStatus.Draft;
        Currency = NormalizeCurrency(currency);
        CreatedAt = createdAt;
    }

    public Guid WorkOrderId { get; private set; }

    public int Version { get; private set; }

    public EstimateStatus Status { get; private set; }

    public decimal LaborTotal { get; private set; }

    public decimal PartsTotal { get; private set; }

    public decimal ExtraTotal { get; private set; }

    public decimal Total { get; private set; }

    public string Currency { get; private set; } = DefaultCurrency;

    public decimal TaxRate { get; private set; }

    public decimal TaxAmount { get; private set; }

    public decimal TotalWithTax { get; private set; }

    public Guid? ApprovedBy { get; private set; }

    public DateTimeOffset? ApprovedAt { get; private set; }

    public string RejectionReason { get; private set; } = string.Empty;

    public DateOnly? ValidUntil { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public List<EstimateItem> Items { get; private set; } = new();

    public void HydrateItems(IEnumerable<EstimateItem> items)
    {
        Items.Clear();
        Items.AddRange(items.OrderBy(item => item.Id));
    }

    public static Estimate CreateDraft(
        Guid workOrderId,
        int version,
        string? currency = null,
        DateTimeOffset? createdAt = null)
    {
        if (workOrderId == Guid.Empty)
        {
            throw new ArgumentException("Work order id must not be empty.", nameof(workOrderId));
        }

        if (version < 1)
        {
            throw new ArgumentException("Estimate version must be at least 1.", nameof(version));
        }

        return new Estimate(
            Guid.NewGuid(),
            workOrderId,
            version,
            currency ?? DefaultCurrency,
            createdAt ?? DateTimeOffset.UtcNow);
    }

    /// <summary>
    /// G9: tax rate of the estimate version (percent, 0..100, two decimals). Only a
    /// DRAFT version may be changed; the amounts are recalculated immediately.
    /// </summary>
    public void SetTaxRate(decimal taxRate)
    {
        EnsureDraft();
        if (taxRate < 0m || taxRate > 100m)
        {
            throw new ArgumentException("Tax rate must be between 0 and 100.", nameof(taxRate));
        }

        TaxRate = decimal.Round(taxRate, 2, MidpointRounding.AwayFromZero);
        RecalculateTotals();
    }

    /// <summary>
    /// G9: optional validity date of the estimate version (UTC date). Only a DRAFT
    /// version may be changed; the date must not be in the past and must not be
    /// more than 365 days after <paramref name="today"/>.
    /// </summary>
    public void SetValidUntil(DateOnly? validUntil, DateOnly today)
    {
        EnsureDraft();
        if (validUntil is { } date)
        {
            if (date < today)
            {
                throw new ArgumentException("Valid-until date must not be in the past.", nameof(validUntil));
            }

            if (date > today.AddDays(MaxValidityDays))
            {
                throw new ArgumentException(
                    $"Valid-until date must not exceed {MaxValidityDays} days from today.",
                    nameof(validUntil));
            }
        }

        ValidUntil = validUntil;
    }

    public bool IsExpired(DateOnly today) => ValidUntil is { } date && date < today;

    public void EnsureNotExpiredForApproval(DateOnly today)
    {
        if (IsExpired(today))
        {
            throw new InvalidOperationException(
                $"ESTIMATE_EXPIRED: estimate v{Version} expired on {ValidUntil:yyyy-MM-dd}; a new version is required.");
        }
    }

    public EstimateItem AddItem(
        EstimateItemKind kind,
        string description,
        decimal quantity,
        decimal unitPrice,
        Guid? partId = null)
    {
        EnsureDraft();
        if (kind != EstimateItemKind.Part && partId is not null)
        {
            throw new ArgumentException("PartId is only allowed for Part items.", nameof(partId));
        }

        var item = EstimateItem.Create(Id, kind, description, quantity, unitPrice, kind == EstimateItemKind.Part ? partId : null);
        Items.Add(item);
        RecalculateTotals();
        return item;
    }

    public EstimateItem RemoveItem(Guid itemId)
    {
        EnsureDraft();
        var item = Items.SingleOrDefault(candidate => candidate.Id == itemId)
            ?? throw new KeyNotFoundException("Estimate item was not found.");

        Items.Remove(item);
        RecalculateTotals();
        return item;
    }

    public void Submit()
    {
        EnsureDraft();
        if (Items.Count == 0)
        {
            throw new InvalidOperationException("Estimate must contain at least one item before submission.");
        }

        RecalculateTotals();
        Status = EstimateStatus.PendingApproval;
    }

    public void Approve(Guid approvedBy, DateTimeOffset approvedAt)
    {
        RequirePending();
        if (approvedBy == Guid.Empty)
        {
            throw new ArgumentException("Approved-by user id must not be empty.", nameof(approvedBy));
        }

        if (approvedAt == default)
        {
            throw new ArgumentException("Approved-at timestamp is required.", nameof(approvedAt));
        }

        EnsureNotExpiredForApproval(DateOnly.FromDateTime(approvedAt.UtcDateTime));

        Status = EstimateStatus.Approved;
        ApprovedBy = approvedBy;
        ApprovedAt = approvedAt;
    }

    public void Reject(string rejectionReason, DateOnly? today = null)
    {
        RequirePending();
        var checkDate = today ?? DateOnly.FromDateTime(DateTimeOffset.UtcNow.UtcDateTime);
        EnsureNotExpiredForApproval(checkDate);
        var normalized = NormalizeRejectionReason(rejectionReason);
        Status = EstimateStatus.Rejected;
        RejectionReason = normalized;
    }

    public void Decline(string rejectionReason)
    {
        if (Status is EstimateStatus.Draft or EstimateStatus.PendingApproval)
        {
            var normalized = NormalizeRejectionReason(rejectionReason);
            Status = EstimateStatus.Rejected;
            RejectionReason = normalized;
            return;
        }

        throw new InvalidOperationException(
            $"Estimate {Version} is {Status} and cannot be declined.");
    }

    public static decimal RoundMoney(decimal value) =>
        decimal.Round(value, 2, MidpointRounding.AwayFromZero);

    private void RecalculateTotals()
    {
        LaborTotal = RoundMoney(Items.Where(item => item.Kind == EstimateItemKind.Labor).Sum(item => item.LineTotal));
        PartsTotal = RoundMoney(Items.Where(item => item.Kind == EstimateItemKind.Part).Sum(item => item.LineTotal));
        ExtraTotal = RoundMoney(Items.Where(item => item.Kind == EstimateItemKind.Extra).Sum(item => item.LineTotal));
        Total = RoundMoney(LaborTotal + PartsTotal + ExtraTotal);
        TaxAmount = RoundMoney(Total * TaxRate / 100m);
        TotalWithTax = RoundMoney(Total + TaxAmount);
    }

    private void EnsureDraft()
    {
        if (Status == EstimateStatus.Approved)
        {
            throw new InvalidOperationException($"Estimate {Version} is approved and immutable.");
        }

        if (Status is EstimateStatus.PendingApproval or EstimateStatus.Rejected)
        {
            throw new InvalidOperationException($"Estimate {Version} is {Status}; a new version is required.");
        }
    }

    private void RequirePending()
    {
        if (Status != EstimateStatus.PendingApproval)
        {
            throw new InvalidOperationException(
                $"Estimate {Version} cannot change from {Status}; it must be pending approval.");
        }
    }

    private static string NormalizeRejectionReason(string rejectionReason)
    {
        var normalized = rejectionReason?.Trim();
        if (string.IsNullOrWhiteSpace(normalized))
        {
            throw new ArgumentException("Rejection reason is required.", nameof(rejectionReason));
        }

        if (normalized.Length > 1000)
        {
            throw new ArgumentException("Rejection reason must not exceed 1000 characters.", nameof(rejectionReason));
        }

        return normalized;
    }

    private static string NormalizeCurrency(string? currency)
    {
        var normalized = (currency ?? DefaultCurrency).Trim().ToUpperInvariant();
        if (!AllowedCurrencies.Contains(normalized, StringComparer.Ordinal))
        {
            throw new ArgumentException(
                $"Currency must be one of: {string.Join(", ", AllowedCurrencies)} (G9 allowlist).",
                nameof(currency));
        }

        return normalized;
    }
}

public sealed class EstimateItem : Entity
{
    private EstimateItem()
        : base(Guid.NewGuid())
    {
    }

    private EstimateItem(
        Guid id,
        Guid estimateId,
        EstimateItemKind kind,
        string description,
        Guid? partId,
        decimal quantity,
        decimal unitPrice)
        : base(id)
    {
        EstimateId = estimateId;
        Kind = kind;
        Description = description;
        PartId = partId == Guid.Empty ? null : partId;
        Quantity = quantity;
        UnitPrice = unitPrice;
        LineTotal = Estimate.RoundMoney(quantity * unitPrice);
    }

    public Guid EstimateId { get; private set; }

    public EstimateItemKind Kind { get; private set; }

    public string Description { get; private set; } = string.Empty;

    public Guid? PartId { get; private set; }

    public decimal Quantity { get; private set; }

    public decimal UnitPrice { get; private set; }

    public decimal LineTotal { get; private set; }

    public static EstimateItem Create(
        Guid estimateId,
        EstimateItemKind kind,
        string description,
        decimal quantity,
        decimal unitPrice,
        Guid? partId = null)
    {
        if (estimateId == Guid.Empty)
        {
            throw new ArgumentException("Estimate id must not be empty.", nameof(estimateId));
        }

        if (quantity <= 0)
        {
            throw new ArgumentException("Quantity must be positive.", nameof(quantity));
        }

        if (unitPrice < 0)
        {
            throw new ArgumentException("Unit price must not be negative.", nameof(unitPrice));
        }

        if (!Enum.IsDefined(kind))
        {
            throw new ArgumentException("Unsupported estimate item kind.", nameof(kind));
        }

        if (kind == EstimateItemKind.Part && (partId is null || partId == Guid.Empty))
        {
            throw new ArgumentException("Part items must reference a part.", nameof(partId));
        }

        if (kind != EstimateItemKind.Part && partId is not null)
        {
            throw new ArgumentException("PartId is only allowed for Part items.", nameof(partId));
        }

        var normalizedDescription = description?.Trim();
        if (string.IsNullOrWhiteSpace(normalizedDescription))
        {
            throw new ArgumentException("Description is required.", nameof(description));
        }

        if (normalizedDescription.Length > 1000)
        {
            throw new ArgumentException("Description must not exceed 1000 characters.", nameof(description));
        }

        return new EstimateItem(
            Guid.NewGuid(),
            estimateId,
            kind,
            normalizedDescription,
            kind == EstimateItemKind.Part ? partId : null,
            quantity,
            unitPrice);
    }
}
