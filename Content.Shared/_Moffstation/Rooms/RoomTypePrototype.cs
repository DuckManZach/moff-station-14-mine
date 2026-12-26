using Content.Shared.Access;
using Content.Shared.Pinpointer;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom.Prototype.Array;

namespace Content.Shared._Moffstation.Rooms;

/// A kind of room on a station, what identifies it and what belongs in it.
[Prototype]
public sealed partial class RoomTypePrototype : IPrototype, IInheritingPrototype
{
    [ParentDataField(typeof(AbstractPrototypeIdArraySerializer<RoomTypePrototype>))]
    public string[]? Parents { get; private set; }

    [NeverPushInheritance]
    [AbstractDataField]
    public bool Abstract { get; private set; }

    [IdDataField]
    public string ID { get; private set; } = default!;

    /// Station beacons that mark a room as this type.
    [DataField]
    public HashSet<EntProtoId<NavMapBeaconComponent>> Beacons = new();

    /// Access levels on a room's doors that suggest this type.
    [DataField]
    public HashSet<ProtoId<AccessLevelPrototype>> Access = new();

    /// Access levels that may open the doors to this room. Empty if it doesn't matter who gets in.
    [DataField]
    public HashSet<ProtoId<AccessLevelPrototype>> DoorAccess = new();

    /// What a map should have in rooms of this type, on top of what the parents ask for.
    [DataField]
    [AlwaysPushInheritance]
    public List<RoomRequirement> Requirements = new();
}
