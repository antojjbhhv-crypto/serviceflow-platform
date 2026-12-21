using ServiceFlow.Domain.Operations;
using Xunit;

namespace ServiceFlow.UnitTests.Operations;

public sealed class EstimateDomainTests
{
    private static readonly Guid WorkOrderId = Guid.NewGuid();

    [Fact]
    public void Draft_rounds_each_line_half_up_and_sums_rounded_lines()
    {
        var estimate = Estimate.CreateDraft(WorkOrderId, 1);
        estimate.AddItem(EstimateItemKind.Labor, "Diagnostics", 1m, 1000.005m);
        estimate.AddItem(EstimateItemKind.Labor, "Travelling", 2m, 12.345m);
        estimate.AddItem(EstimateItemKind.Part, "Fan", 1.5m, 333.333m, Guid.NewGuid());
        estimate.AddItem(EstimateItemKind.Extra, "Consumables", 3m, 0.005m);

        // 1000.005 -> 1000.01; 2*12.345=24.69 -> 24.69; 1.5*333.333=499.9995 -> 500.00; 3*0.005=0.015 -> 0.02
        Assert.Equal(1024.70m, estimate.LaborTotal);
        Assert.Equal(500.00m, estimate.PartsTotal);
        Assert.Equal(0.02m, estimate.ExtraTotal);
        Assert.Equal(1524.72m, estimate.Total);
        Assert.Equal("EUR", estimate.Currency);
        Assert.Equal(EstimateStatus.Draft, estimate.Status);
    }

    [Fact]
    public void Items_validate_quantity_price_kind_and_part_reference()
    {
        var estimate = Estimate.CreateDraft(WorkOrderId, 1);
        var partId = Guid.NewGuid();

        Assert.Throws<ArgumentException>(() => estimate.AddItem(EstimateItemKind.Labor, "x", 0m, 10m));
        Assert.Throws<ArgumentException>(() => estimate.AddItem(EstimateItemKind.Labor, "x", 1m, -0.01m));
        Assert.Throws<ArgumentException>(() => estimate.AddItem(EstimateItemKind.Labor, "  ", 1m, 0m));
        Assert.Throws<ArgumentException>(() => estimate.AddItem(EstimateItemKind.Part, "Fan", 1m, 10m));
        Assert.Throws<ArgumentException>(() => estimate.AddItem(EstimateItemKind.Labor, "Work", 1m, 10m, partId));

        var item = estimate.AddItem(EstimateItemKind.Part, "Fan", 1m, 10m, partId);
        Assert.Equal(partId, item.PartId);
        Assert.Equal(10m, item.LineTotal);
    }

    [Fact]
    public void RemoveItem_recalculates_totals_and_unknown_item_is_not_found()
    {
        var estimate = Estimate.CreateDraft(WorkOrderId, 1);
        var first = estimate.AddItem(EstimateItemKind.Labor, "Work", 1m, 100m);
        var second = estimate.AddItem(EstimateItemKind.Extra, "Shop fee", 1m, 25m);

        estimate.RemoveItem(first.Id);
        Assert.Single(estimate.Items);
        Assert.Equal(0m, estimate.LaborTotal);
        Assert.Equal(25m, estimate.Total);

        Assert.Throws<KeyNotFoundException>(() => estimate.RemoveItem(Guid.NewGuid()));
        Assert.Equal(second.Id, estimate.Items[0].Id);
    }

    [Fact]
    public void Submit_requires_at_least_one_item_and_moves_to_pending()
    {
        var estimate = Estimate.CreateDraft(WorkOrderId, 1);
        Assert.Throws<InvalidOperationException>(() => estimate.Submit());

        estimate.AddItem(EstimateItemKind.Labor, "Work", 1m, 100m);
        estimate.Submit();
        Assert.Equal(EstimateStatus.PendingApproval, estimate.Status);

        // Pending version is not editable; a new version is required (EST-05).
        Assert.Throws<InvalidOperationException>(() => estimate.AddItem(EstimateItemKind.Labor, "More", 1m, 1m));
        Assert.Throws<InvalidOperationException>(() => estimate.RemoveItem(estimate.Items.First().Id));
    }

    [Fact]
    public void Approved_estimate_is_immutable()
    {
        var estimate = ApprovedEstimate(out var itemId);
        var approver = Guid.NewGuid();

        Assert.Throws<InvalidOperationException>(() => estimate.AddItem(EstimateItemKind.Labor, "More", 1m, 1m));
        Assert.Throws<InvalidOperationException>(() => estimate.RemoveItem(itemId));
        Assert.Throws<InvalidOperationException>(() => estimate.Submit());
        Assert.Throws<InvalidOperationException>(() => estimate.Reject("late"));
        Assert.Throws<InvalidOperationException>(() => estimate.Decline("late"));
        Assert.Throws<InvalidOperationException>(() => estimate.Approve(approver, DateTimeOffset.UtcNow));

        Assert.NotNull(estimate.ApprovedBy);
        Assert.NotNull(estimate.ApprovedAt);
        Assert.Equal(EstimateStatus.Approved, estimate.Status);
    }

    [Fact]
    public void Rejected_version_is_terminal_and_requires_reason()
    {
        var estimate = Estimate.CreateDraft(WorkOrderId, 1);
        estimate.AddItem(EstimateItemKind.Labor, "Work", 1m, 100m);
        estimate.Submit();

        Assert.Throws<ArgumentException>(() => estimate.Reject(" "));
        estimate.Reject("Too expensive");
        Assert.Equal(EstimateStatus.Rejected, estimate.Status);
        Assert.Equal("Too expensive", estimate.RejectionReason);

        Assert.Throws<InvalidOperationException>(() => estimate.AddItem(EstimateItemKind.Labor, "More", 1m, 1m));
        Assert.Throws<InvalidOperationException>(() => estimate.Submit());
        Assert.Throws<InvalidOperationException>(() => estimate.Approve(Guid.NewGuid(), DateTimeOffset.UtcNow));
        Assert.Throws<InvalidOperationException>(() => estimate.Decline("again"));
    }

    [Fact]
    public void Decline_allows_draft_or_pending_only()
    {
        var draft = Estimate.CreateDraft(WorkOrderId, 1);
        draft.AddItem(EstimateItemKind.Labor, "Work", 1m, 100m);
        draft.Decline("No budget");
        Assert.Equal(EstimateStatus.Rejected, draft.Status);

        var approved = ApprovedEstimate(out _);
        Assert.Throws<InvalidOperationException>(() => approved.Decline("No"));
    }

    [Fact]
    public void Currency_is_limited_to_the_g9_allowlist_and_defaults_to_eur()
    {
        Assert.Throws<ArgumentException>(() => Estimate.CreateDraft(WorkOrderId, 1, "RUBLE"));
        Assert.Throws<ArgumentException>(() => Estimate.CreateDraft(WorkOrderId, 1, "12A"));
        Assert.Throws<ArgumentException>(() => Estimate.CreateDraft(WorkOrderId, 1, "CHF"));
        Assert.Equal("EUR", Estimate.CreateDraft(WorkOrderId, 1).Currency);
        Assert.Equal("USD", Estimate.CreateDraft(WorkOrderId, 1, " usd ").Currency);
        Assert.Equal("RUB", Estimate.CreateDraft(WorkOrderId, 1, "rub").Currency);
        Assert.Equal(9, Estimate.AllowedCurrencies.Count);
        Assert.Throws<ArgumentException>(() => Estimate.CreateDraft(Guid.Empty, 1));
        Assert.Throws<ArgumentException>(() => Estimate.CreateDraft(WorkOrderId, 0));
    }

    [Fact]
    public void Tax_rate_is_applied_to_the_rounded_subtotal_half_up()
    {
        var estimate = Estimate.CreateDraft(WorkOrderId, 1);
        Assert.Equal(0m, estimate.TaxRate);
        Assert.Equal(0m, estimate.TaxAmount);
        Assert.Equal(0m, estimate.TotalWithTax);

        estimate.AddItem(EstimateItemKind.Labor, "Work", 1m, 100m);
        estimate.SetTaxRate(19m);
        Assert.Equal(19.00m, estimate.TaxAmount);
        Assert.Equal(119.00m, estimate.TotalWithTax);
        Assert.Equal(100m, estimate.Total);

        // 19% of 333.33 = 63.3327 -> 63.33 (half-up, two decimals)
        estimate.AddItem(EstimateItemKind.Extra, "Parts", 1m, 233.33m);
        Assert.Equal(333.33m, estimate.Total);
        Assert.Equal(63.33m, estimate.TaxAmount);
        Assert.Equal(396.66m, estimate.TotalWithTax);

        // 7% of 0.50 = 0.035 -> 0.04
        var small = Estimate.CreateDraft(WorkOrderId, 2);
        small.AddItem(EstimateItemKind.Labor, "Small", 1m, 0.50m);
        small.SetTaxRate(7m);
        Assert.Equal(0.04m, small.TaxAmount);
        Assert.Equal(0.54m, small.TotalWithTax);

        estimate.SetTaxRate(0m);
        Assert.Equal(0m, estimate.TaxAmount);
        Assert.Equal(333.33m, estimate.TotalWithTax);

        Assert.Throws<ArgumentException>(() => estimate.SetTaxRate(-0.01m));
        Assert.Throws<ArgumentException>(() => estimate.SetTaxRate(100.01m));
        estimate.SetTaxRate(100m);
        Assert.Equal(333.33m, estimate.TaxAmount);
        Assert.Equal(666.66m, estimate.TotalWithTax);
    }

    [Fact]
    public void Tax_and_valid_until_are_frozen_after_submit()
    {
        var estimate = Estimate.CreateDraft(WorkOrderId, 1);
        estimate.AddItem(EstimateItemKind.Labor, "Work", 1m, 100m);
        estimate.SetTaxRate(10m);
        var today = new DateOnly(2026, 12, 17);
        estimate.SetValidUntil(today.AddDays(30), today);
        Assert.Equal(today.AddDays(30), estimate.ValidUntil);
        estimate.Submit();
        estimate.Approve(Guid.NewGuid(), new DateTimeOffset(2026, 12, 18, 0, 0, 0, TimeSpan.Zero));

        Assert.Throws<InvalidOperationException>(() => estimate.SetTaxRate(5m));
        Assert.Throws<InvalidOperationException>(() => estimate.SetValidUntil(today.AddDays(40), today));
        Assert.Equal(10m, estimate.TaxRate);
        Assert.Equal(today.AddDays(30), estimate.ValidUntil);
    }

    [Fact]
    public void Valid_until_is_validated_against_today_and_max_365_days()
    {
        var estimate = Estimate.CreateDraft(WorkOrderId, 1);
        var today = new DateOnly(2026, 12, 17);

        Assert.Throws<ArgumentException>(() => estimate.SetValidUntil(today.AddDays(-1), today));
        Assert.Throws<ArgumentException>(() => estimate.SetValidUntil(today.AddDays(366), today));
        estimate.SetValidUntil(today, today);
        Assert.Equal(today, estimate.ValidUntil);
        estimate.SetValidUntil(today.AddDays(365), today);
        Assert.Equal(today.AddDays(365), estimate.ValidUntil);
        estimate.SetValidUntil(null, today);
        Assert.Null(estimate.ValidUntil);
    }

    [Fact]
    public void Expired_pending_estimate_cannot_be_approved_or_rejected()
    {
        var estimate = Estimate.CreateDraft(WorkOrderId, 1);
        estimate.AddItem(EstimateItemKind.Labor, "Work", 1m, 100m);
        var today = new DateOnly(2026, 12, 17);
        estimate.SetValidUntil(today, today.AddDays(-1));
        estimate.Submit();
        Assert.True(estimate.IsExpired(today.AddDays(1)));
        Assert.False(estimate.IsExpired(today));

        var approveError = Assert.Throws<InvalidOperationException>(
            () => estimate.Approve(Guid.NewGuid(), new DateTimeOffset(2026, 12, 18, 8, 0, 0, TimeSpan.Zero)));
        Assert.Contains("ESTIMATE_EXPIRED", approveError.Message, StringComparison.Ordinal);
        Assert.Equal(EstimateStatus.PendingApproval, estimate.Status);

        var rejectError = Assert.Throws<InvalidOperationException>(() => estimate.Reject("Too late", today.AddDays(1)));
        Assert.Contains("ESTIMATE_EXPIRED", rejectError.Message, StringComparison.Ordinal);
        Assert.Equal(EstimateStatus.PendingApproval, estimate.Status);

        // On the valid-until date the estimate is still valid
        estimate.Approve(Guid.NewGuid(), new DateTimeOffset(2026, 12, 17, 8, 0, 0, TimeSpan.Zero));
        Assert.Equal(EstimateStatus.Approved, estimate.Status);
    }

    [Fact]
    public void Work_order_versioned_helpers_do_not_invent_costs()
    {
        var order = WorkOrder.Create("WO-EST-1", Guid.NewGuid());
        order.StartDiagnosis();

        order.CompleteDiagnosis("SSD failure");

        Assert.Equal(WorkOrderStatus.AwaitingApproval, order.Status);
        Assert.Equal(EstimateDecision.Pending, order.EstimateDecision);
        Assert.Equal(0m, order.TotalCost);

        order.ApplyApprovedEstimate(1000.00m, 500.00m, 25.50m);
        order.MarkEstimateDecisionApproved();
        Assert.Equal(1000.00m, order.LaborCost);
        Assert.Equal(525.50m, order.PartsCost);
        Assert.Equal(1525.50m, order.TotalCost);
        Assert.Equal(WorkOrderStatus.Approved, order.Status);
    }

    private static Estimate ApprovedEstimate(out Guid itemId)
    {
        var estimate = Estimate.CreateDraft(WorkOrderId, 1);
        itemId = estimate.AddItem(EstimateItemKind.Labor, "Work", 1m, 100m).Id;
        estimate.Submit();
        estimate.Approve(Guid.NewGuid(), DateTimeOffset.UtcNow);
        return estimate;
    }
}
