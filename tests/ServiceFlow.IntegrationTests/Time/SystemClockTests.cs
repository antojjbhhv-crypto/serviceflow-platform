using ServiceFlow.Application.Abstractions.Time;
using ServiceFlow.Infrastructure.Time;
using Xunit;

namespace ServiceFlow.IntegrationTests.Time;

public sealed class SystemClockTests
{
    [Fact]
    public void SystemClock_Implements_IClock_And_Returns_UtcNow()
    {
        var before = DateTimeOffset.UtcNow;
        IClock clock = new SystemClock();
        var now = clock.UtcNow;
        var after = DateTimeOffset.UtcNow;

        Assert.Equal(TimeSpan.Zero, now.Offset);
        Assert.InRange(now, before.AddSeconds(-1), after.AddSeconds(1));
    }
}
