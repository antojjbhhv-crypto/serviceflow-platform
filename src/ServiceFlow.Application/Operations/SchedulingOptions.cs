using ServiceFlow.Application.Operations;

namespace ServiceFlow.Application.Operations;

public sealed class SchedulingOptions
{
    public int BufferMinutes { get; init; } = 30;

    public int TravelTimeMinutes { get; init; }

    public TimeSpan Spacing => TimeSpan.FromMinutes(BufferMinutes + TravelTimeMinutes);
}
