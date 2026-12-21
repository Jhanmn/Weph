namespace Weph.Engine.Application.Ports;

public interface IClock
{
    DateTimeOffset Now { get; }
}
