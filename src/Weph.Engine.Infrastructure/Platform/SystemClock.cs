using Weph.Engine.Application.Ports;

namespace Weph.Engine.Infrastructure.Platform;

public sealed class SystemClock(TimeProvider timeProvider) : IClock
{
    public SystemClock()
        : this(TimeProvider.System)
    {
    }

    public DateTimeOffset Now => timeProvider.GetLocalNow();
}
