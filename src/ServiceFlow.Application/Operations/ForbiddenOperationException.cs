namespace ServiceFlow.Application.Operations;

public sealed class ForbiddenOperationException : Exception
{
    public ForbiddenOperationException(string message)
        : base(message)
    {
    }
}
