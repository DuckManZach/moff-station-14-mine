using Content.Shared.Roles;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared._Moffstation.Mapping;

/// Asks the server which checklists and maps there are, since clients don't load those prototypes.
[Serializable, NetSerializable]
public sealed class MapEditorListChecklistsEvent : EntityEventArgs;

[Serializable, NetSerializable]
public sealed class MapEditorChecklistsEvent(MapEditorOption[] checklists, MapEditorOption[] maps) : EntityEventArgs
{
    public readonly MapEditorOption[] Checklists = checklists;
    public readonly MapEditorOption[] Maps = maps;
}

[Serializable, NetSerializable]
public readonly record struct MapEditorOption(string Id, string Name);

/// Asks the server to go through a checklist for a grid.
[Serializable, NetSerializable]
public sealed class MapEditorCheckEvent(
    NetEntity grid,
    string checklist,
    string? map,
    int? players,
    Dictionary<ProtoId<JobPrototype>, int> slots) : EntityEventArgs
{
    public readonly NetEntity Grid = grid;
    public readonly string Checklist = checklist;

    /// The map prototype to use, or null for the one that has the file the grid came from.
    public readonly string? Map = map;

    /// Used instead of the number of players in the map prototype.
    public readonly int? Players = players;

    /// Job slots to use instead of the ones in the map prototype.
    public readonly Dictionary<ProtoId<JobPrototype>, int> Slots = slots;
}

[Serializable, NetSerializable]
public sealed class MapEditorCheckResultEvent(
    NetEntity grid,
    string? map,
    int players,
    List<MapEditorSection> sections) : EntityEventArgs
{
    public readonly NetEntity Grid = grid;

    /// The name of the map prototype that was used, if there is one.
    public readonly string? Map = map;
    public readonly int Players = players;
    public readonly List<MapEditorSection> Sections = sections;
}

/// One thing that was checked, and everything wrong with it.
[Serializable, NetSerializable]
public sealed record MapEditorSection(
    string Id,
    string Name,
    string? Fix,
    List<MapEditorProblem> Problems,
    List<MapEditorTask> Tasks);

/// Something wrong with a map, and the places where it is.
[Serializable, NetSerializable]
public sealed record MapEditorProblem(string Text, bool Optional, int Count, List<NetCoordinates> Locations);

/// Something the mapper has to check by hand.
[Serializable, NetSerializable]
public sealed record MapEditorTask(string Id, string Text, bool Done);

[Serializable, NetSerializable]
public sealed class MapEditorSetTaskEvent(NetEntity grid, string task, bool done) : EntityEventArgs
{
    public readonly NetEntity Grid = grid;
    public readonly string Task = task;
    public readonly bool Done = done;
}

/// Asks the server to move the player somewhere.
[Serializable, NetSerializable]
public sealed class MapEditorGoToEvent(NetCoordinates coordinates) : EntityEventArgs
{
    public readonly NetCoordinates Coordinates = coordinates;
}

/// Asks the server which room a tile is in.
[Serializable, NetSerializable]
public sealed class MapEditorRoomRequestEvent(NetEntity grid, Vector2i tile) : EntityEventArgs
{
    public readonly NetEntity Grid = grid;
    public readonly Vector2i Tile = tile;
}

[Serializable, NetSerializable]
public sealed class MapEditorRoomEvent(
    NetEntity grid,
    MapEditorRoomKind kind,
    string? name,
    HashSet<Vector2i> tiles,
    List<Vector2i> doors) : EntityEventArgs
{
    public readonly NetEntity Grid = grid;
    public readonly MapEditorRoomKind Kind = kind;
    public readonly string? Name = name;
    public readonly HashSet<Vector2i> Tiles = tiles;
    public readonly List<Vector2i> Doors = doors;
}

[Serializable, NetSerializable]
public enum MapEditorRoomKind : byte
{
    Room,

    /// A room with no beacon, and no doors that say what it is for.
    Unknown,
    OpenToSpace,
    Wall,
    Doorway,
    Space,
}
