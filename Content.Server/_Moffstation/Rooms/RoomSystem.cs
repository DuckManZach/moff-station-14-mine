using System.Linq;
using Content.Server.Atmos.Components;
using Content.Shared._Moffstation.Rooms;
using Content.Shared.Access;
using Content.Shared.Access.Components;
using Content.Shared.Access.Systems;
using Content.Shared.Atmos;
using Content.Shared.Containers;
using Content.Shared.Doors.Components;
using Content.Shared.Maps;
using Content.Shared.Pinpointer;
using Content.Shared.Wall;
using JetBrains.Annotations;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Prototypes;

namespace Content.Server._Moffstation.Rooms;

/// Works out which tiles, doors and beacons make up a room, and what kind of room it is.
public sealed partial class RoomSystem : EntitySystem
{
    [Dependency] private AccessReaderSystem _accessReader = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private NavMapSystem _navMap = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private TurfSystem _turf = default!;

    [Dependency] private EntityQuery<AirtightComponent> _airtightQuery;
    [Dependency] private EntityQuery<ContainerFillComponent> _fillQuery;
    [Dependency] private EntityQuery<DoorComponent> _doorQuery;
    [Dependency] private EntityQuery<FirelockComponent> _firelockQuery;
    [Dependency] private EntityQuery<MapGridComponent> _gridQuery;
    [Dependency] private EntityQuery<NavMapBeaconComponent> _beaconQuery;
    [Dependency] private EntityQuery<TurnstileComponent> _turnstileQuery;
    [Dependency] private EntityQuery<WallMountComponent> _wallMountQuery;

    /// Gets the room at a position. Null inside a wall or doorway, or if the area is open to space.
    [PublicAPI]
    public Room? GetRoom(EntityCoordinates coords)
    {
        if (_transform.GetGrid(coords) is not { } gridUid || !_gridQuery.TryComp(gridUid, out var grid))
            return null;

        return GetRoom((gridUid, grid), _map.TileIndicesFor(gridUid, grid, coords));
    }

    /// Gets the room at a tile. Null inside a wall or doorway, or if the area is open to space.
    [PublicAPI]
    public Room? GetRoom(Entity<MapGridComponent?> grid, Vector2i tile)
    {
        return GetArea(grid, tile) is { Opening: null } room ? room : null;
    }

    /// Gets every enclosed area of a grid, and every area that is open to space.
    [PublicAPI]
    public IEnumerable<Room> GetAreas(Entity<MapGridComponent?> grid)
    {
        if (!_gridQuery.Resolve(grid, ref grid.Comp, false))
            yield break;

        var visited = new HashSet<Vector2i>();
        var tiles = _map.GetAllTiles(grid, grid.Comp);
        while (tiles.MoveNext(out var tile))
        {
            if (visited.Contains(tile.Value.GridIndices) || GetArea(grid, tile.Value.GridIndices) is not { } area)
                continue;

            visited.UnionWith(area.Tiles);
            yield return area;
        }
    }

    /// Gets the room at a tile, even if it is open to space. Null inside a wall or doorway, or in space.
    [PublicAPI]
    public Room? GetArea(Entity<MapGridComponent?> grid, Vector2i tile)
    {
        if (!_gridQuery.Resolve(grid, ref grid.Comp, false))
            return null;

        var gridEnt = (grid.Owner, grid.Comp);
        if (IsOpenToSpace(gridEnt, tile) || IsFilled(gridEnt, tile))
            return null;

        Vector2i? opening = null;
        var tiles = new HashSet<Vector2i> { tile };
        var doors = new HashSet<EntityUid>();
        var beacons = new List<Entity<NavMapBeaconComponent>>();
        var edgeDoors = new List<EntityUid>();
        var toVisit = new Stack<Vector2i>();
        toVisit.Push(tile);

        while (toVisit.TryPop(out var current))
        {
            var anchored = _map.GetAnchoredEntities(gridEnt, current);
            while (anchored.MoveNext(out var uid))
            {
                if (_beaconQuery.TryComp(uid, out var beacon))
                    beacons.Add((uid.Value, beacon));
            }

            for (var i = 0; i < Atmospherics.Directions; i++)
            {
                var direction = (AtmosDirection)(1 << i);
                var neighbor = current.Offset(direction);

                edgeDoors.Clear();
                var near = CheckEdge(gridEnt, current, direction, edgeDoors);
                var far = CheckEdge(gridEnt, neighbor, direction.GetOpposite(), edgeDoors);

                if (near.Closed || far.Closed)
                {
                    // A shutter over a window isn't a way through.
                    if (!near.Walled && !far.Walled)
                        doors.UnionWith(edgeDoors);
                    continue;
                }

                if (IsOpenToSpace(gridEnt, neighbor))
                {
                    opening ??= current;
                    continue;
                }

                if (tiles.Add(neighbor))
                    toVisit.Push(neighbor);
            }
        }

        return new Room(grid.Owner, tiles, doors, beacons, InferType(doors, beacons), opening);
    }

    /// Gets everything in the room right now, by default leaving out the contents of containers.
    [PublicAPI]
    public IEnumerable<EntityUid> GetEntities(Room room, LookupFlags flags = LookupFlags.Uncontained)
    {
        var entities = new List<EntityUid>();
        if (!_gridQuery.TryComp(room.Grid, out var grid))
            return entities;

        foreach (var uid in _lookup.GetLocalEntitiesIntersecting(room.Grid, room.Tiles, flags))
        {
            // The lookup also returns walls, doors and anything else that only overlaps the room's edge.
            if (room.Tiles.Contains(_map.TileIndicesFor(room.Grid, grid, Transform(uid).Coordinates)))
                entities.Add(uid);
        }

        return entities;
    }

    /// Gets what hangs on the room's walls and faces into it.
    [PublicAPI]
    public IEnumerable<EntityUid> GetWallMounts(Room room)
    {
        var found = new HashSet<EntityUid>();
        if (!_gridQuery.TryComp(room.Grid, out var grid))
            return found;

        foreach (var tile in room.Tiles)
        {
            for (var i = 0; i < Atmospherics.Directions; i++)
            {
                var direction = (AtmosDirection)(1 << i);
                var wall = tile.Offset(direction);
                if (room.Tiles.Contains(wall))
                    continue;

                var anchored = _map.GetAnchoredEntities(room.Grid, grid, wall);
                while (anchored.MoveNext(out var uid))
                {
                    if (!_wallMountQuery.TryComp(uid, out var mount))
                        continue;

                    var facing = (Transform(uid.Value).LocalRotation + mount.Direction).GetCardinalDir();
                    if (mount.Arc >= Angle.FromDegrees(360) || facing == direction.GetOpposite().ToDirection())
                        found.Add(uid.Value);
                }
            }
        }

        return found;
    }

    /// Gets the doors that people can open by hand. Shutters and blast doors aren't a way in.
    [PublicAPI]
    public IEnumerable<EntityUid> GetEntrances(IEnumerable<EntityUid> doors)
    {
        return doors.Where(door => !_doorQuery.TryComp(door, out var comp) || comp.ClickOpen);
    }

    /// Gets the access that opens a door, where having all of any one set is enough. Empty if anyone can open it.
    [PublicAPI]
    public IReadOnlyList<HashSet<ProtoId<AccessLevelPrototype>>> GetAccess(EntityUid door)
    {
        if (!_accessReader.GetMainAccessReader(door, out var reader) || !reader.Value.Comp.Enabled)
            return [];

        // Doors only get the electronics that decide their access once the map is initialized.
        if (LifeStage(door) < EntityLifeStage.MapInitialized &&
            reader.Value.Owner == door &&
            reader.Value.Comp.ContainerAccessProvider is { } provider &&
            _fillQuery.TryComp(door, out var fill) &&
            fill.Containers.TryGetValue(provider, out var boards))
        {
            foreach (var board in boards)
            {
                if (ProtoMan.Resolve(board, out var proto) &&
                    proto.TryComp<AccessReaderComponent>(out var boardReader, Factory))
                {
                    return boardReader.Enabled ? boardReader.AccessLists : [];
                }
            }
        }

        return reader.Value.Comp.AccessLists;
    }

    [PublicAPI]
    public bool IsOpenToSpace(Entity<MapGridComponent> grid, Vector2i tile)
    {
        return !_map.TryGetTileRef(grid, grid.Comp, tile, out var tileRef) || _turf.IsSpace(tileRef);
    }

    /// Whether there is a door on a tile, of any kind but a firelock.
    [PublicAPI]
    public bool IsDoorway(Entity<MapGridComponent> grid, Vector2i tile)
    {
        var anchored = _map.GetAnchoredEntities(grid, tile);
        while (anchored.MoveNext(out var uid))
        {
            if (GetBarrier(uid.Value) is (true, _))
                return true;
        }

        return false;
    }

    /// Whether a wall or door takes up the whole tile.
    private bool IsFilled(Entity<MapGridComponent> grid, Vector2i tile)
    {
        var anchored = _map.GetAnchoredEntities(grid, tile);
        while (anchored.MoveNext(out var uid))
        {
            if (GetBarrier(uid.Value) is (_, AtmosDirection.All))
                return true;
        }

        return false;
    }

    /// Whether anything on the tile closes off one side of it, and whether that includes a wall or window.
    /// Adds any doors on that side to the list.
    private (bool Closed, bool Walled) CheckEdge(
        Entity<MapGridComponent> grid,
        Vector2i tile,
        AtmosDirection side,
        List<EntityUid> doors)
    {
        var closed = false;
        var walled = false;
        var anchored = _map.GetAnchoredEntities(grid, tile);
        while (anchored.MoveNext(out var uid))
        {
            if (GetBarrier(uid.Value) is not var (isDoor, directions) || !directions.IsFlagSet(side))
                continue;

            closed = true;
            if (isDoor)
                doors.Add(uid.Value);
            else
                walled |= _navMap.GetEntityType(uid.Value) == NavMapChunkType.Wall;
        }

        return (closed, walled);
    }

    /// The sides of its tile that a wall, door or airtight machine closes off, even while the door is open.
    private (bool IsDoor, AtmosDirection Directions)? GetBarrier(EntityUid uid)
    {
        if (_firelockQuery.HasComp(uid))
            return null;

        var isTurnstile = _turnstileQuery.HasComp(uid);
        if (_airtightQuery.TryComp(uid, out var airtight))
            return (isTurnstile || _doorQuery.HasComp(uid), airtight.AirBlockedDirection);

        return isTurnstile ? (true, AtmosDirection.All) : null; // Most turnstiles let air through.
    }

    private ProtoId<RoomTypePrototype>? InferType(HashSet<EntityUid> doors, List<Entity<NavMapBeaconComponent>> beacons)
    {
        var beaconIds = beacons.Select(beacon => Prototype(beacon)?.ID).ToHashSet();
        var types = ProtoMan.EnumeratePrototypes<RoomTypePrototype>().ToList();
        var marked = types.Where(type => type.Beacons.Any(id => beaconIds.Contains(id))).ToList();

        if (marked.Count == 1)
            return marked[0].ID;

        var entrances = GetEntrances(doors).ToList();

        if (marked.Count > 1)
        {
            var scores = marked
                .Select(type => (type.ID, Score: entrances.Count(door => MatchesAccess(door, type))))
                .ToList();
            var highest = scores.Max(entry => entry.Score);
            var best = scores.Where(entry => entry.Score == highest).ToList();
            return best.Count == 1 ? best[0].ID : null;
        }

        if (entrances.Count == 0)
            return null;

        var matching = types.Where(type => entrances.All(door => MatchesAccess(door, type))).ToList();
        return matching.Count == 1 ? matching[0].ID : null;
    }

    private bool MatchesAccess(EntityUid door, RoomTypePrototype type)
    {
        return GetAccess(door).Any(type.Access.Overlaps);
    }
}

/// An area of a grid with walls and doors around it, as it was when it was evaluated.
/// It has no type when nothing identifies it, and an opening if one of its tiles is next to space.
public sealed record Room(
    EntityUid Grid,
    HashSet<Vector2i> Tiles,
    HashSet<EntityUid> Doors,
    List<Entity<NavMapBeaconComponent>> Beacons,
    ProtoId<RoomTypePrototype>? Type,
    Vector2i? Opening);
