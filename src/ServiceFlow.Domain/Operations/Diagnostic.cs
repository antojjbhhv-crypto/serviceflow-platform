using ServiceFlow.Domain.SharedKernel;

namespace ServiceFlow.Domain.Operations;

/// <summary>
/// Diagnostic protocol record (M2 §10.10, ER §6.4/§6.1). Several protocols may be
/// recorded per work order; at most one is final (DG-02). A final protocol is
/// read-only (DG-03) and requires a conclusion (DG-05) and a fault category
/// (DG-06, proposal). A final diagnostic is a precondition for completing the
/// diagnosis (M2 §11.6 CompleteDiagnosis).
/// </summary>
public sealed class Diagnostic : Entity
{
    private Diagnostic()
        : base(Guid.NewGuid())
    {
    }

    private Diagnostic(
        Guid id,
        Guid workOrderId,
        Guid authorId,
        string faultCategory,
        string conclusion,
        string complexity,
        decimal? estimatedHours,
        DateTimeOffset createdAt)
        : base(id)
    {
        WorkOrderId = workOrderId;
        AuthorId = authorId;
        FaultCategory = faultCategory;
        Conclusion = conclusion;
        Complexity = complexity;
        EstimatedHours = estimatedHours;
        IsFinal = false;
        CreatedAt = createdAt;
    }

    public Guid WorkOrderId { get; private set; }

    public Guid AuthorId { get; private set; }

    public string FaultCategory { get; private set; } = string.Empty;

    public string Conclusion { get; private set; } = string.Empty;

    public string Complexity { get; private set; } = string.Empty;

    public decimal? EstimatedHours { get; private set; }

    public bool IsFinal { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public static Diagnostic Create(
        Guid workOrderId,
        Guid authorId,
        string? faultCategory,
        string? conclusion,
        string? complexity = null,
        decimal? estimatedHours = null)
    {
        if (workOrderId == Guid.Empty)
        {
            throw new ArgumentException("Work order id must not be empty.", nameof(workOrderId));
        }

        if (authorId == Guid.Empty)
        {
            throw new ArgumentException("Author id must not be empty.", nameof(authorId));
        }

        if (estimatedHours is < 0)
        {
            throw new ArgumentException("Estimated hours must not be negative.", nameof(estimatedHours));
        }

        return new Diagnostic(
            Guid.NewGuid(),
            workOrderId,
            authorId,
            Normalize(faultCategory, 200, nameof(faultCategory)),
            Normalize(conclusion, 4000, nameof(conclusion)),
            Normalize(complexity, 200, nameof(complexity)),
            estimatedHours,
            DateTimeOffset.UtcNow);
    }

    /// <summary>
    /// Fixes the protocol as final. Once final the record is read-only (DG-03):
    /// the class exposes no mutators that can change a final protocol.
    /// </summary>
    public void Finalize(string? faultCategory = null, string? conclusion = null, string? complexity = null, decimal? estimatedHours = null)
    {
        if (IsFinal)
        {
            throw new InvalidOperationException($"Diagnostic {Id} is final and read-only (DG-03).");
        }

        if (!string.IsNullOrWhiteSpace(faultCategory))
        {
            FaultCategory = Normalize(faultCategory, 200, nameof(faultCategory));
        }

        if (!string.IsNullOrWhiteSpace(conclusion))
        {
            Conclusion = Normalize(conclusion, 4000, nameof(conclusion));
        }

        if (!string.IsNullOrWhiteSpace(complexity))
        {
            Complexity = Normalize(complexity, 200, nameof(complexity));
        }

        if (estimatedHours is { } hours)
        {
            if (hours < 0)
            {
                throw new ArgumentException("Estimated hours must not be negative.", nameof(estimatedHours));
            }

            EstimatedHours = hours;
        }

        if (string.IsNullOrWhiteSpace(Conclusion))
        {
            throw new InvalidOperationException("Final diagnostic requires a conclusion (DG-05).");
        }

        if (string.IsNullOrWhiteSpace(FaultCategory))
        {
            throw new InvalidOperationException("Final diagnostic requires a fault category (DG-06).");
        }

        IsFinal = true;
    }

    private static string Normalize(string? value, int maxLength, string name)
    {
        var normalized = value?.Trim() ?? string.Empty;
        if (normalized.Length > maxLength)
        {
            throw new ArgumentException($"Value must not exceed {maxLength} characters.", name);
        }

        return normalized;
    }
}
