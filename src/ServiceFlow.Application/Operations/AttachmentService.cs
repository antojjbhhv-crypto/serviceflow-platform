using System.Diagnostics;
using System.Text.Json;
using ServiceFlow.Application.Abstractions.Context;
using ServiceFlow.Application.Abstractions.Persistence;
using ServiceFlow.Application.Operations.Contracts;
using ServiceFlow.Domain.Operations;

namespace ServiceFlow.Application.Operations;

public sealed class AttachmentService
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private static readonly string[] StaffRoles =
    {
        "Administrator",
        "Dispatcher",
        "Technician",
        "WarehouseManager",
        "Manager"
    };

    private readonly IOperationsRepository _repository;
    private readonly ITransactionRunner _transactions;
    private readonly ICurrentUser _currentUser;
    private readonly IAttachmentStore _store;

    public AttachmentService(
        IOperationsRepository repository,
        ITransactionRunner transactions,
        ICurrentUser currentUser,
        IAttachmentStore store)
    {
        _repository = repository;
        _transactions = transactions;
        _currentUser = currentUser;
        _store = store;
    }

    public async Task<AttachmentDto> UploadAsync(
        string entityType,
        Guid entityId,
        string? fileName,
        string? contentType,
        Stream content,
        CancellationToken cancellationToken = default)
    {
        var userId = RequireUser();
        var canonicalEntityType = NormalizeEntityType(entityType);
        if (entityId == Guid.Empty)
        {
            throw AttachmentException.Validation("Attachment entity id must not be empty.");
        }

        var scope = await ResolveTargetAsync(canonicalEntityType, entityId, cancellationToken);
        await EnsureTargetAccessAsync(scope, cancellationToken);

        var safeFileName = ValidateFileName(fileName);
        var normalizedContentType = NormalizeContentType(contentType);
        var bytes = await ReadBoundedAsync(content, cancellationToken);
        var detectedContentType = DetectContentType(bytes);
        if (detectedContentType is null ||
            !string.Equals(detectedContentType, normalizedContentType, StringComparison.Ordinal))
        {
            throw AttachmentException.UnsupportedMediaType(
                "Attachment content does not match its declared content type (PDF, PNG or JPEG).");
        }

        var storageKey = GenerateStorageKey(normalizedContentType);
        await using var uploadStream = new MemoryStream(bytes, writable: false);
        await _store.SaveAsync(storageKey, uploadStream, cancellationToken);

        try
        {
            return await _transactions.ExecuteAsync(
                async token =>
                {
                    var attachment = Attachment.Create(
                        canonicalEntityType,
                        entityId,
                        safeFileName,
                        normalizedContentType,
                        bytes.Length,
                        storageKey,
                        userId);
                    await _repository.AddAttachmentAsync(attachment, token);
                    await AuditAsync(
                        "attachment.uploaded",
                        attachment.Id,
                        new
                        {
                            entityType = attachment.EntityType,
                            entityId = attachment.EntityId,
                            fileName = attachment.FileName,
                            contentType = attachment.ContentType,
                            sizeBytes = attachment.SizeBytes
                        },
                        token);
                    return Map(attachment);
                },
                cancellationToken);
        }
        catch
        {
            try
            {
                await _store.DeleteAsync(storageKey, CancellationToken.None);
            }
            catch
            {
                // Best-effort cleanup of the orphaned file.
            }

            throw;
        }
    }

    public async Task<IReadOnlyList<AttachmentDto>> GetAttachmentsAsync(
        string entityType,
        Guid entityId,
        CancellationToken cancellationToken = default)
    {
        _ = RequireUser();
        var canonicalEntityType = NormalizeEntityType(entityType);
        if (entityId == Guid.Empty)
        {
            throw AttachmentException.Validation("Attachment entity id must not be empty.");
        }

        var scope = await ResolveTargetAsync(canonicalEntityType, entityId, cancellationToken);
        await EnsureTargetAccessAsync(scope, cancellationToken);

        var attachments = await _repository.GetAttachmentsAsync(
            canonicalEntityType,
            entityId,
            cancellationToken);
        return attachments.Select(Map).ToList();
    }

    public async Task<AttachmentDto> GetAsync(Guid id, CancellationToken cancellationToken = default)
    {
        _ = RequireUser();
        var attachment = await _repository.GetAttachmentAsync(id, cancellationToken)
            ?? throw new KeyNotFoundException("Attachment was not found.");
        var scope = await ResolveAttachmentTargetAsync(attachment, cancellationToken);
        await EnsureTargetAccessAsync(scope, cancellationToken);
        return Map(attachment);
    }

    public async Task<AttachmentDownload> DownloadAsync(Guid id, CancellationToken cancellationToken = default)
    {
        _ = RequireUser();
        var attachment = await _repository.GetAttachmentAsync(id, cancellationToken)
            ?? throw new KeyNotFoundException("Attachment was not found.");
        var scope = await ResolveAttachmentTargetAsync(attachment, cancellationToken);
        await EnsureTargetAccessAsync(scope, cancellationToken);

        var stream = await _store.OpenReadAsync(attachment.StorageKey, cancellationToken)
            ?? throw new KeyNotFoundException("Attachment content was not found.");
        return new AttachmentDownload(Map(attachment), stream);
    }

    public async Task DeleteAsync(Guid id, CancellationToken cancellationToken = default)
    {
        _ = RequireUser();
        var attachment = await _repository.GetAttachmentAsync(id, cancellationToken)
            ?? throw new KeyNotFoundException("Attachment was not found.");
        var scope = await ResolveAttachmentTargetAsync(attachment, cancellationToken);
        await EnsureTargetAccessAsync(scope, cancellationToken);

        var storageKey = attachment.StorageKey;
        await _transactions.ExecuteAsync(
            async token =>
            {
                var locked = await _repository.LockAttachmentAsync(id, token)
                    ?? throw new KeyNotFoundException("Attachment was not found.");
                await _repository.RemoveAttachmentAsync(locked, token);
                await AuditAsync(
                    "attachment.deleted",
                    locked.Id,
                    new
                    {
                        entityType = locked.EntityType,
                        entityId = locked.EntityId,
                        fileName = locked.FileName,
                        contentType = locked.ContentType,
                        sizeBytes = locked.SizeBytes
                    },
                    token);
                return true;
            },
            cancellationToken);

        try
        {
            await _store.DeleteAsync(storageKey, CancellationToken.None);
        }
        catch
        {
            // The metadata row is already removed; an orphan file is preferable to a failed response.
        }
    }

    private static string NormalizeEntityType(string? entityType)
    {
        var normalized = entityType?.Trim();
        if (string.Equals(normalized, "ServiceRequest", StringComparison.OrdinalIgnoreCase))
        {
            return "ServiceRequest";
        }

        if (string.Equals(normalized, "WorkOrder", StringComparison.OrdinalIgnoreCase))
        {
            return "WorkOrder";
        }

        if (string.Equals(normalized, "Diagnostic", StringComparison.OrdinalIgnoreCase))
        {
            return "Diagnostic";
        }

        throw AttachmentException.Validation(
            "Unsupported attachment entity type. Allowed: ServiceRequest, WorkOrder, Diagnostic.");
    }

    private static string ValidateFileName(string? fileName)
    {
        var normalized = fileName?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(normalized))
        {
            throw AttachmentException.Validation("Attachment file name is required.");
        }

        if (normalized.Length > Attachment.MaxFileNameLength)
        {
            throw AttachmentException.Validation("Attachment file name must not exceed 255 characters.");
        }

        if (normalized is "." or ".." ||
            normalized.Contains('/') ||
            normalized.Contains('\\') ||
            normalized.Any(char.IsControl))
        {
            throw AttachmentException.Validation("Attachment file name contains forbidden characters.");
        }

        return normalized;
    }

    private static string NormalizeContentType(string? contentType)
    {
        var normalized = contentType?.Trim().ToLowerInvariant() ?? string.Empty;
        var separator = normalized.IndexOf(';');
        if (separator >= 0)
        {
            normalized = normalized[..separator].Trim();
        }

        if (normalized is not (Attachment.PdfContentType or Attachment.PngContentType or Attachment.JpegContentType))
        {
            throw AttachmentException.UnsupportedMediaType(
                "Only PDF, PNG and JPEG attachments are allowed.");
        }

        return normalized;
    }

    private static async Task<byte[]> ReadBoundedAsync(Stream content, CancellationToken cancellationToken)
    {
        using var buffer = new MemoryStream();
        var chunk = new byte[81920];
        var total = 0;

        while (true)
        {
            var read = await content.ReadAsync(chunk.AsMemory(0, chunk.Length), cancellationToken);
            if (read == 0)
            {
                break;
            }

            total += read;
            if (total > Attachment.MaxSizeBytes)
            {
                throw AttachmentException.TooLarge("Attachment exceeds the 10 MB limit.");
            }

            buffer.Write(chunk, 0, read);
        }

        if (total == 0)
        {
            throw AttachmentException.Validation("Attachment file is empty.");
        }

        return buffer.ToArray();
    }

    private static string? DetectContentType(byte[] bytes)
    {
        if (bytes.Length >= 5 &&
            bytes[0] == 0x25 &&
            bytes[1] == 0x50 &&
            bytes[2] == 0x44 &&
            bytes[3] == 0x46 &&
            bytes[4] == 0x2D)
        {
            return Attachment.PdfContentType;
        }

        if (bytes.Length >= 8 &&
            bytes[0] == 0x89 &&
            bytes[1] == 0x50 &&
            bytes[2] == 0x4E &&
            bytes[3] == 0x47 &&
            bytes[4] == 0x0D &&
            bytes[5] == 0x0A &&
            bytes[6] == 0x1A &&
            bytes[7] == 0x0A)
        {
            return Attachment.PngContentType;
        }

        if (bytes.Length >= 3 &&
            bytes[0] == 0xFF &&
            bytes[1] == 0xD8 &&
            bytes[2] == 0xFF)
        {
            return Attachment.JpegContentType;
        }

        return null;
    }

    private static string GenerateStorageKey(string contentType)
    {
        var extension = contentType switch
        {
            Attachment.PdfContentType => "pdf",
            Attachment.PngContentType => "png",
            Attachment.JpegContentType => "jpg",
            _ => throw new ArgumentOutOfRangeException(nameof(contentType), contentType, "Unsupported content type.")
        };

        return $"{Guid.NewGuid():N}.{extension}";
    }

    private async Task<AttachmentScope> ResolveAttachmentTargetAsync(
        Attachment attachment,
        CancellationToken cancellationToken) =>
        await ResolveTargetAsync(attachment.EntityType, attachment.EntityId, cancellationToken);

    private async Task<AttachmentScope> ResolveTargetAsync(
        string entityType,
        Guid entityId,
        CancellationToken cancellationToken)
    {
        switch (entityType)
        {
            case "ServiceRequest":
            {
                var request = await _repository.GetServiceRequestAsync(entityId, cancellationToken)
                    ?? throw new KeyNotFoundException("Attachment target was not found.");
                return new AttachmentScope(request.BranchId, request.CustomerId);
            }
            case "WorkOrder":
            {
                var order = await _repository.GetWorkOrderAsync(entityId, cancellationToken)
                    ?? throw new KeyNotFoundException("Attachment target was not found.");
                if (order.ServiceRequest is null)
                {
                    throw new KeyNotFoundException("Attachment target was not found.");
                }

                return new AttachmentScope(order.ServiceRequest.BranchId, order.ServiceRequest.CustomerId);
            }
            case "Diagnostic":
            {
                var diagnostic = await _repository.GetDiagnosticAsync(entityId, cancellationToken)
                    ?? throw new KeyNotFoundException("Attachment target was not found.");
                var order = await _repository.GetWorkOrderAsync(diagnostic.WorkOrderId, cancellationToken)
                    ?? throw new KeyNotFoundException("Attachment target was not found.");
                if (order.ServiceRequest is null)
                {
                    throw new KeyNotFoundException("Attachment target was not found.");
                }

                return new AttachmentScope(order.ServiceRequest.BranchId, order.ServiceRequest.CustomerId);
            }
            default:
                throw AttachmentException.Validation("Unsupported attachment entity type.");
        }
    }

    private async Task EnsureTargetAccessAsync(
        AttachmentScope scope,
        CancellationToken cancellationToken)
    {
        var roles = _currentUser.Roles;
        if (roles.Any(StaffRoles.Contains))
        {
            if (roles.Contains("Administrator"))
            {
                return;
            }

            var userId = RequireUser();
            var accessibleBranches = await _repository.GetAccessibleBranchIdsAsync(userId, cancellationToken);
            if (!accessibleBranches.Contains(scope.BranchId))
            {
                throw new ForbiddenOperationException(
                    "The attachment belongs to a branch outside the current user's branch scope.");
            }

            return;
        }

        if (roles.Contains("Customer"))
        {
            var userId = RequireUser();
            if (!await _repository.HasCustomerMembershipAsync(scope.CustomerId, userId, cancellationToken))
            {
                throw new ForbiddenOperationException(
                    "The attachment is not available to this customer account.");
            }

            return;
        }

        throw new ForbiddenOperationException("The current user may not access this attachment.");
    }

    private async Task AuditAsync(
        string action,
        Guid attachmentId,
        object details,
        CancellationToken cancellationToken)
    {
        await _repository.AddAuditAsync(
            new AuditLog
            {
                UserId = _currentUser.UserId,
                Action = action,
                EntityType = "Attachment",
                EntityId = attachmentId,
                Details = JsonSerializer.Serialize(details, JsonOptions),
                RequestId = Activity.Current?.TraceId.ToString() ?? Guid.NewGuid().ToString("N")
            },
            cancellationToken);
    }

    private Guid RequireUser() =>
        _currentUser.UserId ?? throw new UnauthorizedAccessException("Authentication is required.");

    private static AttachmentDto Map(Attachment attachment) =>
        new(
            attachment.Id,
            attachment.EntityType,
            attachment.EntityId,
            attachment.FileName,
            attachment.ContentType,
            attachment.SizeBytes,
            attachment.UploadedBy,
            attachment.CreatedAt);

    private sealed record AttachmentScope(Guid BranchId, Guid CustomerId);
}
