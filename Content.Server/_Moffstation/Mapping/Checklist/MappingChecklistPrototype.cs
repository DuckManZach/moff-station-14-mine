using Content.Shared._Moffstation.Rooms;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom.Prototype.Array;

namespace Content.Server._Moffstation.Mapping.Checklist;

/// What the map editor looks for on a kind of map, such as a station or a shuttle.
[Prototype]
public sealed partial class MappingChecklistPrototype : IPrototype, IInheritingPrototype
{
    [ParentDataField(typeof(AbstractPrototypeIdArraySerializer<MappingChecklistPrototype>))]
    public string[]? Parents { get; private set; }

    [NeverPushInheritance]
    [AbstractDataField]
    public bool Abstract { get; private set; }

    [IdDataField]
    public string ID { get; private set; } = default!;

    [DataField(required: true)]
    public LocId Name;

    /// Checklists with a lower number are listed first.
    [DataField]
    public int Order;

    /// Rooms that there should be at least one of.
    [DataField]
    [AlwaysPushInheritance]
    public HashSet<ProtoId<RoomTypePrototype>> Rooms = new();

    /// What there should be somewhere on the grid, in any room.
    [DataField]
    [AlwaysPushInheritance]
    public List<RoomRequirement> Requirements = new();

    [DataField]
    [AlwaysPushInheritance]
    public List<MappingCheck> Checks = new();
}
