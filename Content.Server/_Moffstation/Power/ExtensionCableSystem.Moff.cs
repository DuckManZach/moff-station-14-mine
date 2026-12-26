using Content.Server.Power.Components;
using Content.Shared._Moffstation.Extensions;
using JetBrains.Annotations;

// ReSharper disable once CheckNamespace
namespace Content.Server.Power.EntitySystems;

public sealed partial class ExtensionCableSystem
{
    [Dependency] private EntityQuery<ExtensionCableReceiverComponent> _cableReceiverQuery;

    /// Connects cables and powered devices to what is in range of them now, after they were moved while anchored.
    [PublicAPI]
    public void Reconnect(IReadOnlyCollection<EntityUid> moved)
    {
        foreach (var provider in _cableProviderQuery.ResolveAll(moved, logMissing: false))
        {
            Disconnect(provider);
            Connect(provider);
        }

        foreach (var receiver in _cableReceiverQuery.ResolveAll(moved, logMissing: false))
        {
            Disconnect(receiver);
            Connect(receiver);
        }
    }
}
