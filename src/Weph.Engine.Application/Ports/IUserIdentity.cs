namespace Weph.Engine.Application.Ports;

/// <summary>Supplies the author name written into new checkpoints.</summary>
public interface IUserIdentity
{
    string UserName { get; }
}
