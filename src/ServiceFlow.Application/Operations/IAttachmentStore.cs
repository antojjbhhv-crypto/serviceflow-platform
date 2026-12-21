namespace ServiceFlow.Application.Operations;

public interface IAttachmentStore
{
    Task SaveAsync(string storageKey, Stream content, CancellationToken cancellationToken);

    Task<Stream?> OpenReadAsync(string storageKey, CancellationToken cancellationToken);

    Task<bool> DeleteAsync(string storageKey, CancellationToken cancellationToken);
}
