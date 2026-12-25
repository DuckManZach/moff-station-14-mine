using Content.Shared.Access;
using Content.Shared.Pinpointer;
using Robust.Shared.Prototypes;

namespace Content.Shared._Moffstation.Rooms;

/// A kind of room on a station, and what identifies it.
[Prototype]
public sealed partial class RoomTypePrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    /// Station beacons that mark a room as this type.
    [DataField]
    public HashSet<EntProtoId<NavMapBeaconComponent>> Beacons = new();

    /// Access levels on a room's doors that suggest this type.
    [DataField]
    public HashSet<ProtoId<AccessLevelPrototype>> Access = new();
}
