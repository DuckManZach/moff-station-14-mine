using System.Linq;
using Content.Server._Moffstation.Rooms;
using Content.Server.Atmos.Components;
using Content.Shared._Moffstation.Extensions;
using Content.Shared.Access;
using Content.Shared.Access.Components;
using Content.Shared.Access.Systems;
using Content.Shared.Atmos;
using Content.Shared.Doors.Components;
using Content.Shared.Maps;
using Content.Shared.Pinpointer;
using Robust.Shared.Prototypes;

namespace Content.Server._Moffstation.Mapping.Checklist;

/// Finds station beacons that aren't in an enclosed room.
public sealed partial class BeaconCheck : MappingCheck
{
    [Dependency] private EntityQuery<NavMapBeaconComponent> _beaconQuery;

    public override IEnumerable<MappingProblem> Run(MappingCheckContext context)
    {
        var inRooms = context.Rooms.SelectMany(room => room.Beacons).Owners().ToHashSet();
        foreach (var uid in context.Entities)
        {
            if (_beaconQuery.HasComp(uid) && !inRooms.Contains(uid))
                yield return Report(uid, true);
        }
    }
}

/// Finds rooms with nothing that says what they are.
public sealed partial class UnknownRoomCheck : MappingCheck
{
    [Dependency] private SharedMapSystem _map = default!;

    /// Smaller rooms are left out, since most of them are airlocks and closets.
    [DataField]
    public int MinTiles = 10;

    public override IEnumerable<MappingProblem> Run(MappingCheckContext context)
    {
        foreach (var room in context.Rooms)
        {
            if (room.Type == null && room.Tiles.Count >= MinTiles)
            {
                yield return new MappingProblem(
                    Loc.GetString("map-editor-check-unknown-room"),
                    _map.GridTileToLocal(context.Grid, context.Grid, room.Tiles.First()),
                    true);
            }
        }
    }
}

/// Finds rooms with a gap in their walls. Bare plating outside and ruins without air aren't rooms.
public sealed partial class OpenRoomCheck : MappingCheck
{
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private TurfSystem _turf = default!;

    [Dependency] private EntityQuery<AtmosFixMarkerComponent> _markerQuery;

    public override IEnumerable<MappingProblem> Run(MappingCheckContext context)
    {
        foreach (var area in context.Areas)
        {
            if (area.Opening is { } opening && (area.Beacons.Count > 0 || area.Tiles.Any(tile => IsFloor(context, tile))))
            {
                yield return new MappingProblem(
                    Loc.GetString("map-editor-check-open-room"),
                    _map.GridTileToLocal(context.Grid, context.Grid, opening));
            }
        }
    }

    private bool IsFloor(MappingCheckContext context, Vector2i tile)
    {
        if (_turf.GetContentTileDefinition(_map.GetTileRef(context.Grid, tile)).IsSubFloor)
            return false;

        // Mappers mark the floor of places that aren't supposed to have normal air.
        var anchored = _map.GetAnchoredEntities(context.Grid, tile);
        while (anchored.MoveNext(out var uid))
        {
            if (_markerQuery.HasComp(uid))
                return false;
        }

        return true;
    }
}

/// Finds doors that lead straight into space but aren't made for it.
public sealed partial class SpaceDoorCheck : MappingCheck
{
    [Dependency] private IPrototypeManager _prototype = default!;
    [Dependency] private RoomSystem _room = default!;
    [Dependency] private SharedMapSystem _map = default!;

    [Dependency] private EntityQuery<AirtightComponent> _airtightQuery;
    [Dependency] private EntityQuery<DoorComponent> _doorQuery;
    [Dependency] private EntityQuery<FirelockComponent> _firelockQuery;

    /// Doors that may lead into space, along with everything that has one of them as a parent.
    [DataField(required: true)]
    public HashSet<EntProtoId> Allowed = new();

    public override IEnumerable<MappingProblem> Run(MappingCheckContext context)
    {
        foreach (var uid in context.Entities)
        {
            var xform = EntMan.GetComponent<TransformComponent>(uid);
            if (!xform.Anchored ||
                !_doorQuery.TryComp(uid, out var door) ||
                !door.ClickOpen ||
                !_airtightQuery.TryComp(uid, out var airtight) ||
                _firelockQuery.HasComp(uid) ||
                EntMan.GetComponent<MetaDataComponent>(uid).EntityPrototype is not { } prototype ||
                _prototype.IsOrInherits(prototype, Allowed))
            {
                continue;
            }

            var tile = _map.TileIndicesFor(context.Grid, xform.Coordinates);
            for (var i = 0; i < Atmospherics.Directions; i++)
            {
                // Windoors only close off one side of their tile.
                var direction = (AtmosDirection)(1 << i);
                if (!airtight.AirBlockedDirection.IsFlagSet(direction) || !_room.IsOpenToSpace(context.Grid, tile.Offset(direction)))
                    continue;

                yield return Report(uid);
                break;
            }
        }
    }
}

/// Finds doors with different access than their prototype has.
public sealed partial class DoorAccessCheck : MappingCheck
{
    [Dependency] private IComponentFactory _factory = default!;
    [Dependency] private AccessReaderSystem _accessReader = default!;

    [Dependency] private EntityQuery<AccessReaderComponent> _readerQuery;
    [Dependency] private EntityQuery<DoorComponent> _doorQuery;

    public override IEnumerable<MappingProblem> Run(MappingCheckContext context)
    {
        foreach (var uid in context.Entities)
        {
            if (!_doorQuery.HasComp(uid) || !_readerQuery.TryComp(uid, out var reader))
                continue;

            // The electronics decide who may open the door, so access set on the door itself is never looked at.
            if (reader.ContainerAccessProvider != null && IsChanged((uid, reader)))
                yield return Report(uid) with { Text = Loc.GetString("map-editor-check-access-unused", ("door", GetName(uid))) };
            else if (_accessReader.GetMainAccessReader(uid, out var main) && IsChanged(main.Value))
                yield return Report(uid, true) with { Text = Loc.GetString("map-editor-check-access-changed", ("door", GetName(uid))) };
        }
    }

    private bool IsChanged(Entity<AccessReaderComponent> reader)
    {
        List<HashSet<ProtoId<AccessLevelPrototype>>> original = new();
        if (EntMan.GetComponent<MetaDataComponent>(reader).EntityPrototype is { } prototype &&
            prototype.TryComp<AccessReaderComponent>(out var originalReader, _factory))
        {
            original = originalReader.AccessLists;
        }

        return reader.Comp.AccessLists.Count != original.Count ||
               reader.Comp.AccessLists.Any(set => !original.Any(set.SetEquals));
    }
}
