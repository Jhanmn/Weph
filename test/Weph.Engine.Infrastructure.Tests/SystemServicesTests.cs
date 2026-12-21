using Weph.Engine.Infrastructure.Platform;

namespace Weph.Engine.Infrastructure.Tests;

public sealed class SystemServicesTests
{
    [Fact]
    public void SystemClock_returns_the_local_time_of_its_time_provider()
    {
        var utc = new DateTimeOffset(2026, 3, 4, 10, 0, 0, TimeSpan.Zero);
        var provider = new FakeTimeProvider(utc, TimeSpan.FromHours(5));

        var now = new SystemClock(provider).Now;

        Assert.Equal(utc, now);
        Assert.Equal(TimeSpan.FromHours(5), now.Offset);
        Assert.Equal(15, now.Hour);
    }

    [Fact]
    public void SystemClock_follows_the_time_provider()
    {
        var provider = new FakeTimeProvider(new DateTimeOffset(2026, 3, 4, 10, 0, 0, TimeSpan.Zero), TimeSpan.Zero);
        var clock = new SystemClock(provider);
        var before = clock.Now;

        provider.Utc = provider.Utc.AddMinutes(90);

        Assert.Equal(TimeSpan.FromMinutes(90), clock.Now - before);
    }

    [Fact]
    public void Default_SystemClock_uses_the_real_clock()
    {
        var before = DateTimeOffset.UtcNow;

        var now = new SystemClock().Now;

        var after = DateTimeOffset.UtcNow;
        Assert.InRange(now.UtcDateTime, before.UtcDateTime, after.UtcDateTime);
        Assert.Equal(TimeZoneInfo.Local.GetUtcOffset(now), now.Offset);
    }

    [Fact]
    public void EnvironmentUserIdentity_returns_the_environment_user_name()
    {
        var name = new EnvironmentUserIdentity().UserName;

        Assert.False(string.IsNullOrWhiteSpace(name));
        Assert.Equal(string.IsNullOrWhiteSpace(Environment.UserName) ? "Unknown" : Environment.UserName, name);
    }

    private sealed class FakeTimeProvider(DateTimeOffset utc, TimeSpan localOffset) : TimeProvider
    {
        private readonly TimeZoneInfo _zone = TimeZoneInfo.CreateCustomTimeZone("weph-test", localOffset, "weph-test", "weph-test");

        public DateTimeOffset Utc { get; set; } = utc;

        public override TimeZoneInfo LocalTimeZone => _zone;

        public override DateTimeOffset GetUtcNow() => Utc;
    }
}
