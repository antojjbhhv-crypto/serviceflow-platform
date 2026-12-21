using ServiceFlow.Domain.Operations;
using Xunit;

namespace ServiceFlow.UnitTests.Operations;

public sealed class DiagnosticDomainTests
{
    private static readonly Guid WorkOrderId = Guid.NewGuid();

    [Fact]
    public void Create_records_draft_protocol_with_author_and_fields()
    {
        var authorId = Guid.NewGuid();
        var diagnostic = Diagnostic.Create(WorkOrderId, authorId, " SSD ", " Bad sectors ", "Medium", 1.5m);

        Assert.Equal(WorkOrderId, diagnostic.WorkOrderId);
        Assert.Equal(authorId, diagnostic.AuthorId);
        Assert.Equal("SSD", diagnostic.FaultCategory);
        Assert.Equal("Bad sectors", diagnostic.Conclusion);
        Assert.Equal("Medium", diagnostic.Complexity);
        Assert.Equal(1.5m, diagnostic.EstimatedHours);
        Assert.False(diagnostic.IsFinal);
    }

    [Fact]
    public void Create_validates_ids_hours_and_lengths()
    {
        Assert.Throws<ArgumentException>(() => Diagnostic.Create(Guid.Empty, Guid.NewGuid(), "Cat", "Text"));
        Assert.Throws<ArgumentException>(() => Diagnostic.Create(WorkOrderId, Guid.Empty, "Cat", "Text"));
        Assert.Throws<ArgumentException>(() => Diagnostic.Create(WorkOrderId, Guid.NewGuid(), "Cat", "Text", estimatedHours: -0.01m));
        Assert.Throws<ArgumentException>(() => Diagnostic.Create(WorkOrderId, Guid.NewGuid(), new string('x', 201), "Text"));
    }

    [Fact]
    public void Finalize_requires_conclusion_and_fault_category()
    {
        var empty = Diagnostic.Create(WorkOrderId, Guid.NewGuid(), "SSD", " ");
        Assert.Throws<InvalidOperationException>(() => empty.Finalize());

        var withoutCategory = Diagnostic.Create(WorkOrderId, Guid.NewGuid(), "", "Bad sectors");
        Assert.Throws<InvalidOperationException>(() => withoutCategory.Finalize());

        var draft = Diagnostic.Create(WorkOrderId, Guid.NewGuid(), "SSD", "Bad sectors");
        draft.Finalize();
        Assert.True(draft.IsFinal);
    }

    [Fact]
    public void Finalize_can_supply_content_at_finalization_and_is_read_only_after()
    {
        var diagnostic = Diagnostic.Create(WorkOrderId, Guid.NewGuid(), "", "");
        Assert.False(diagnostic.IsFinal);

        diagnostic.Finalize(" SSD ", "Bad sectors", "High", 2m);

        Assert.True(diagnostic.IsFinal);
        Assert.Equal("SSD", diagnostic.FaultCategory);
        Assert.Equal("Bad sectors", diagnostic.Conclusion);
        Assert.Equal("High", diagnostic.Complexity);
        Assert.Equal(2m, diagnostic.EstimatedHours);

        // DG-03: a final protocol cannot be changed again.
        Assert.Throws<InvalidOperationException>(() => diagnostic.Finalize("CPU", "Other"));
    }

    [Fact]
    public void Finalize_rejects_negative_hours()
    {
        var diagnostic = Diagnostic.Create(WorkOrderId, Guid.NewGuid(), "SSD", "Bad sectors");
        Assert.Throws<ArgumentException>(() => diagnostic.Finalize(estimatedHours: -1m));
        Assert.False(diagnostic.IsFinal);
    }
}
