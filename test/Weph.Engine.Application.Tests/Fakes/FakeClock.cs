using Weph.Engine.Application.Ports;

namespace Weph.Engine.Application.Tests.Fakes;

internal sealed class FakeClock : IClock
{
    public DateTimeOffset Now { get; set; } = new(2026, 6, 1, 10, 0, 0, TimeSpan.Zero);

    public void Advance(TimeSpan span) => Now += span;
}

internal sealed class FakeIdentity : IUserIdentity
{
    public string UserName { get; set; } = "alice";
}
