using ServiceFlow.Application.Abstractions.Time;

namespace ServiceFlow.Infrastructure.Time;

public sealed class SystemClock : IClock
{
    public DateTimeOffset UtcNow => DateTimeOffset.UtcNow;
}
