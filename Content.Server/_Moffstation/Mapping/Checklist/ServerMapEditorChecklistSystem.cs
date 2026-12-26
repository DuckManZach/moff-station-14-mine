using System.Linq;
using System.Numerics;
using Content.Server._Moffstation.Rooms;
using Content.Server.Administration.Managers;
using Content.Shared._Moffstation.Mapping;
using Content.Shared._Moffstation.Rooms;
using Content.Shared._Moffstation.Extensions;
using Content.Shared.Administration;
using Content.Shared.Ghost.Components;
using Content.Shared.Maps;
using Content.Shared.Pinpointer;
using Content.Shared.Roles;
using Content.Shared.Station.Components;
using JetBrains.Annotations;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;

namespace Content.Server._Moffstation.Mapping.Checklist;

/// Checks maps for mistakes and missing things, and tells the map editor which room a tile is in.
public sealed partial class ServerMapEditorChecklistSystem : EntitySystem
{
    // Finding more places than this doesn't help anyone, and there can be thousands.
    private const int MaxLocations = 100;

    // Far more than any map is for, but few enough to add up.
    private const int MaxCount = 10000;

    [Dependency] private IAdminManager _admin = default!;
    [Dependency] private RoomSystem _room = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    [Dependency] private EntityQuery<ActorComponent> _actorQuery;
    [Dependency] private EntityQuery<BecomesStationComponent> _stationQuery;
    [Dependency] private EntityQuery<GhostComponent> _ghostQuery;
    [Dependency] private EntityQuery<MapEditorFileComponent> _fileQuery;
    [Dependency] private EntityQuery<MapEditorTasksComponent> _tasksQuery;
    [Dependency] private EntityQuery<MapGridComponent> _gridQuery;

    [SubscribeNetworkEvent]
    private void OnListChecklists(MapEditorListChecklistsEvent args, EntitySessionEventArgs session)
    {
        if (!_admin.HasAdminFlag(session.SenderSession, AdminFlags.Mapping))
            return;

        var checklists = ProtoMan.EnumeratePrototypes<MappingChecklistPrototype>()
            .OrderBy(checklist => checklist.Order)
            .Select(checklist => new MapEditorOption(checklist.ID, Loc.GetString(checklist.Name)))
            .ToArray();
        var maps = ProtoMan.EnumeratePrototypes<GameMapPrototype>()
            .Select(map => new MapEditorOption(map.ID, map.MapName))
            .OrderBy(map => map.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToArray();
        RaiseNetworkEvent(new MapEditorChecklistsEvent(checklists, maps), session.SenderSession);
    }

    [SubscribeNetworkEvent]
    private void OnCheck(MapEditorCheckEvent args, EntitySessionEventArgs session)
    {
        if (!_admin.HasAdminFlag(session.SenderSession, AdminFlags.Mapping) ||
            GetGrid(args.Grid) is not { } grid ||
            !ProtoMan.TryIndex<MappingChecklistPrototype>(args.Checklist, out var checklist))
        {
            return;
        }

        GameMapPrototype? map = null;
        if (args.Map == null)
            map = FindMapPrototype(grid);
        else
            ProtoMan.TryIndex(args.Map, out map);

        var context = CreateContext(grid, map, args.Players, args.Slots);
        var result = new MapEditorCheckResultEvent(args.Grid, map?.MapName, context.Players, Check(context, checklist));
        RaiseNetworkEvent(result, session.SenderSession);
    }

    [SubscribeNetworkEvent]
    private void OnSetTask(MapEditorSetTaskEvent args, EntitySessionEventArgs session)
    {
        if (!_admin.HasAdminFlag(session.SenderSession, AdminFlags.Mapping) || GetGrid(args.Grid) is not { } grid)
            return;

        var tasks = EnsureComp<MapEditorTasksComponent>(grid);
        if (args.Done)
            tasks.Done.Add(args.Task);
        else
            tasks.Done.Remove(args.Task);
    }

    [SubscribeNetworkEvent]
    private void OnGoTo(MapEditorGoToEvent args, EntitySessionEventArgs session)
    {
        if (!_admin.HasAdminFlag(session.SenderSession, AdminFlags.Mapping) ||
            session.SenderSession.AttachedEntity is not { } player ||
            !args.Coordinates.Position.IsValid())
        {
            return;
        }

        var coordinates = GetCoordinates(args.Coordinates);
        if (!coordinates.IsValid(EntityManager))
            return;

        _transform.SetCoordinates(player, coordinates);
        _transform.AttachToGridOrMap(player);
    }

    [SubscribeNetworkEvent]
    private void OnRoomRequest(MapEditorRoomRequestEvent args, EntitySessionEventArgs session)
    {
        if (!_admin.HasAdminFlag(session.SenderSession, AdminFlags.Mapping) || GetGrid(args.Grid) is not { } grid)
            return;

        MapEditorRoomEvent result;
        if (_room.GetArea(grid.AsNullable(), args.Tile) is { } area)
        {
            var kind = area.Opening != null
                ? MapEditorRoomKind.OpenToSpace
                : area.Type == null
                    ? MapEditorRoomKind.Unknown
                    : MapEditorRoomKind.Room;
            var doors = area.Doors.Select(door => _map.TileIndicesFor(grid, Transform(door).Coordinates)).ToList();
            result = new MapEditorRoomEvent(args.Grid, kind, area.Type is { } type ? GetName(type) : null, area.Tiles, doors);
        }
        else
        {
            var kind = _room.IsOpenToSpace(grid, args.Tile)
                ? MapEditorRoomKind.Space
                : _room.IsDoorway(grid, args.Tile)
                    ? MapEditorRoomKind.Doorway
                    : MapEditorRoomKind.Wall;
            result = new MapEditorRoomEvent(args.Grid, kind, null, [args.Tile], []);
        }

        RaiseNetworkEvent(result, session.SenderSession);
    }

    /// Finds the rooms on a grid, and works out how many people the map is for.
    [PublicAPI]
    public MappingCheckContext CreateContext(
        Entity<MapGridComponent> grid,
        GameMapPrototype? map,
        int? players,
        Dictionary<ProtoId<JobPrototype>, int> slotOverrides)
    {
        var slots = GetSlots(grid, map);
        foreach (var (job, count) in slotOverrides)
        {
            if (count > 0)
                slots[job] = Math.Min(count, MaxCount);
            else
                slots.Remove(job);
        }

        var entities = new List<EntityUid>();
        var children = Transform(grid).ChildEnumerator;
        while (children.MoveNext(out var child))
        {
            // Mappers and what they carry aren't part of the map.
            if (!_actorQuery.HasComp(child) && !_ghostQuery.HasComp(child))
                entities.Add(child);
        }

        return new MappingCheckContext(
            Transform(grid).MapUid ?? grid,
            grid,
            _room.GetAreas(grid.AsNullable()).ToList(),
            entities,
            map,
            slots,
            players is { } chosenPlayers
                ? Math.Clamp(chosenPlayers, 0, MaxCount)
                : map is { MaxPlayers: < int.MaxValue } ? (int) map.MaxPlayers : slots.Values.Sum());
    }

    /// Goes through a checklist, including the parts with nothing wrong.
    [PublicAPI]
    public List<MapEditorSection> Check(MappingCheckContext context, MappingChecklistPrototype checklist)
    {
        var sections = new List<MapEditorSection>();
        foreach (var check in checklist.Checks)
        {
            EntityManager.EntitySysManager.DependencyCollection.InjectDependencies(check);
            sections.Add(CreateSection(check.GetType().Name, Loc.GetString(check.Name), check.Run(context), GetFix(context, check)));
        }

        if (checklist.Rooms.Count > 0)
            sections.Add(CreateSection("map-editor-check-rooms", Loc.GetString("map-editor-check-rooms"), FindMissingRooms(context, checklist)));

        if (checklist.Requirements.Count > 0)
        {
            var problems = CheckRequirements(context, checklist.Requirements, [CountPrototypes(context.Entities)], [null]);
            sections.Add(CreateSection(
                "map-editor-check-grid",
                Loc.GetString("map-editor-check-grid"),
                problems,
                tasks: GetTasks(context, checklist.ID, checklist.Requirements)));
        }

        var types = context.Rooms
            .Where(room => room.Type != null)
            .GroupBy(room => room.Type!.Value)
            .Select(rooms => (Name: GetName(rooms.Key), Type: rooms.Key, Rooms: rooms.ToList()))
            .OrderBy(entry => entry.Name, StringComparer.CurrentCultureIgnoreCase);
        foreach (var (name, id, rooms) in types)
        {
            if (!ProtoMan.Resolve(id, out var type) || type.Requirements.Count == 0 && type.DoorAccess.Count == 0)
                continue;

            var problems = CheckRooms(context, type, rooms);
            sections.Add(CreateSection(type.ID, name, problems, tasks: GetTasks(context, type.ID, type.Requirements)));
        }

        return sections;
    }

    private Entity<MapGridComponent>? GetGrid(NetEntity netGrid)
    {
        return TryGetEntity(netGrid, out var uid) && _gridQuery.TryComp(uid, out var grid) ? (uid.Value, grid) : null;
    }

    /// Finds the map prototype for the file that a grid, or the map it is on, came from.
    private GameMapPrototype? FindMapPrototype(EntityUid grid)
    {
        if (!_fileQuery.TryComp(grid, out var file) && !_fileQuery.TryComp(Transform(grid).MapUid, out file))
            return null;

        return ProtoMan.EnumeratePrototypes<GameMapPrototype>().FirstOrDefault(map => map.MapPath == file.Path);
    }

    /// Gets how many people can have each job at once. Jobs without a limit have none.
    private Dictionary<ProtoId<JobPrototype>, int> GetSlots(EntityUid grid, GameMapPrototype? map)
    {
        var slots = new Dictionary<ProtoId<JobPrototype>, int>();
        if (map == null)
            return slots;

        var station = _stationQuery.TryComp(grid, out var comp) && map.Stations.TryGetValue(comp.Id, out var config)
            ? config
            : map.Stations.Values.FirstOrDefault();
        if (station == null || !station.StationComponentOverrides.TryGetComponent(Factory, out StationJobsComponent? jobs))
            return slots;

        foreach (var (job, counts) in jobs.SetupAvailableJobs)
        {
            slots[job] = counts.Any(count => count < 0) ? 0 : counts.Max();
        }

        return slots;
    }

    private IEnumerable<MappingProblem> FindMissingRooms(MappingCheckContext context, MappingChecklistPrototype checklist)
    {
        var found = context.Rooms.Select(room => room.Type).ToHashSet();
        foreach (var type in checklist.Rooms)
        {
            if (!found.Contains(type))
                yield return new MappingProblem(GetName(type));
        }
    }

    private IEnumerable<MappingProblem> CheckRooms(MappingCheckContext context, RoomTypePrototype type, List<Room> rooms)
    {
        var counts = rooms.Select(room => CountPrototypes(_room.GetEntities(room).Concat(_room.GetWallMounts(room)))).ToList();
        var locations = rooms.Select(room => (EntityCoordinates?) GetLocation(context, room)).ToList();
        foreach (var problem in CheckRequirements(context, type.Requirements, counts, locations))
        {
            yield return problem;
        }

        if (type.DoorAccess.Count == 0)
            yield break;

        foreach (var door in _room.GetEntrances(rooms.SelectMany(room => room.Doors).Distinct()))
        {
            var access = _room.GetAccess(door);
            var id = access.Count == 0
                ? "map-editor-check-door-public"
                : access.All(type.DoorAccess.Overlaps)
                    ? null
                    : "map-editor-check-door-access";
            if (id != null)
                yield return new MappingProblem(Loc.GetString(id, ("door", Name(door))), Transform(door).Coordinates);
        }
    }

    /// Compares requirements with how much of each prototype there is in each room.
    private IEnumerable<MappingProblem> CheckRequirements(
        MappingCheckContext context,
        List<RoomRequirement> requirements,
        List<Dictionary<string, int>> counts,
        List<EntityCoordinates?> locations)
    {
        foreach (var requirement in requirements)
        {
            if (requirement.Entities.Count == 0)
                continue;

            var needed = requirement.GetAmount(context.Slots, context.Players);
            var found = counts.Select(count => CountMatching(count, requirement.Entities)).ToList();
            if (!requirement.PerRoom)
            {
                if (found.Sum() < needed)
                    yield return CreateProblem(requirement, found.Sum(), needed, locations[0]);

                continue;
            }

            for (var i = 0; i < found.Count; i++)
            {
                if (found[i] < needed)
                    yield return CreateProblem(requirement, found[i], needed, locations[i]);
            }
        }
    }

    private MappingProblem CreateProblem(RoomRequirement requirement, int found, int needed, EntityCoordinates? location)
    {
        var name = ProtoMan.Resolve(requirement.Entities[0], out var proto) ? proto.Name : requirement.Entities[0].Id;
        return new MappingProblem(
            Loc.GetString("map-editor-check-missing", ("item", name), ("found", found), ("needed", needed)),
            location,
            requirement.Optional);
    }

    private Dictionary<string, int> CountPrototypes(IEnumerable<EntityUid> entities)
    {
        var counts = new Dictionary<string, int>();
        foreach (var uid in entities)
        {
            if (Prototype(uid) is { } prototype)
                counts[prototype.ID] = counts.GetValueOrDefault(prototype.ID) + 1;
        }

        return counts;
    }

    private int CountMatching(Dictionary<string, int> counts, List<EntProtoId> wanted)
    {
        return counts
            .Where(entry => ProtoMan.Resolve<EntityPrototype>(entry.Key, out var proto) && ProtoMan.IsOrInherits(proto, wanted))
            .Sum(entry => entry.Value);
    }

    private List<MapEditorTask> GetTasks(MappingCheckContext context, string id, List<RoomRequirement> requirements)
    {
        var done = _tasksQuery.CompOrNull(context.Grid)?.Done;
        var tasks = new List<MapEditorTask>();
        foreach (var requirement in requirements)
        {
            if (requirement.Manual is not { } manual)
                continue;

            // Rooms can get the same task from a parent, but each has to be checked.
            var taskId = $"{id}/{manual}";
            tasks.Add(new MapEditorTask(taskId, Loc.GetString(manual), done?.Contains(taskId) == true));
        }

        return tasks;
    }

    private string? GetFix(MappingCheckContext context, MappingCheck check)
    {
        return check.Fix?
            .Replace(MappingCheck.GridToken, GetNetEntity(context.Grid).ToString())
            .Replace(MappingCheck.MapToken, Transform(context.Map).MapID.ToString());
    }

    private MapEditorSection CreateSection(
        string id,
        string name,
        IEnumerable<MappingProblem> found,
        string? fix = null,
        List<MapEditorTask>? tasks = null)
    {
        var problems = new List<MapEditorProblem>();
        foreach (var group in found.GroupBy(problem => (problem.Text, problem.Optional)).OrderBy(group => group.Key.Optional))
        {
            var locations = new List<NetCoordinates>();
            foreach (var problem in group)
            {
                if (problem.Location is { } location && locations.Count < MaxLocations)
                    locations.Add(GetNetCoordinates(location));
            }

            problems.Add(new MapEditorProblem(group.Key.Text, group.Key.Optional, group.Count(), locations));
        }

        return new MapEditorSection(id, name, fix, problems, tasks ?? new List<MapEditorTask>());
    }

    private EntityCoordinates GetLocation(MappingCheckContext context, Room room)
    {
        if (room.Beacons.Count > 0)
            return Transform(room.Beacons[0]).Coordinates;

        var middle = room.Tiles.Aggregate(Vector2.Zero, (sum, tile) => sum + (Vector2) tile) / room.Tiles.Count;
        return _map.GridTileToLocal(context.Grid, context.Grid, room.Tiles.MinBy(tile => Vector2.DistanceSquared(tile, middle)));
    }

    /// Rooms are called what their beacon says on the station map.
    private string GetName(ProtoId<RoomTypePrototype> type)
    {
        if (ProtoMan.Resolve(type, out var proto))
        {
            foreach (var id in proto.Beacons)
            {
                if (ProtoMan.Resolve(id, out var beacon) &&
                    beacon.TryComp<NavMapBeaconComponent>(out var comp, Factory) &&
                    comp.DefaultText is { } text)
                {
                    return Loc.GetString(text);
                }
            }
        }

        return type.Id;
    }
}
