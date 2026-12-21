using Weph.Engine.Application.Ports;

namespace Weph.Engine.Infrastructure.Platform;

public sealed class EnvironmentUserIdentity : IUserIdentity
{
    public string UserName => string.IsNullOrWhiteSpace(Environment.UserName) ? "Unknown" : Environment.UserName;
}
