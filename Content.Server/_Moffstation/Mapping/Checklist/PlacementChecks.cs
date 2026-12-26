using System.Linq;
using Content.Shared._Moffstation.Extensions;
using Content.Server.Construction.Commands;
using Content.Shared.Atmos.Components;
using Content.Shared.Construction;
using Content.Shared.Ghost.Components;
using Content.Shared.Mapping;
using Content.Shared.Maps;
using Content.Shared.NodeContainer;
using Content.Shared.SubFloor;
using Content.Shared.Tag;
using Content.Shared.Wall;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Physics.Components;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;

namespace Content.Server._Moffstation.Mapping.Checklist;

/// Goes through the same walls as the tilewalls command.
public abstract partial class WallCheck : MappingCheck
{
    [Dependency] protected SharedMapSystem Map = default!;
    [Dependency] private TagSystem _tag = default!;

    [Dependency] private EntityQuery<WallComponent> _wallQuery;

    protected IEnumerable<(EntityUid Wall, TileRef Tile)> GetWalls(MappingCheckContext context)
    {
        foreach (var uid in context.Entities)
        {
            var xform = EntMan.GetComponent<TransformComponent>(uid);
            if (xform.Anchored && _wallQuery.HasComp(uid) && !_tag.HasTag(uid, TileWallsCommand.DiagonalTag))
                yield return (uid, Map.GetTileRef(context.Grid, xform.Coordinates));
        }
    }
}

/// Finds walls that don't have plating under them.
public sealed partial class WallPlatingCheck : WallCheck
{
    [Dependency] private TurfSystem _turf = default!;

    public override IEnumerable<MappingProblem> Run(MappingCheckContext context)
    {
        foreach (var (wall, tile) in GetWalls(context))
        {
            if (_turf.GetContentTileDefinition(tile).ID != TileWallsCommand.TilePrototypeId)
                yield return Report(wall);
        }
    }
}

/// Finds cables and pipes hidden inside walls, unless something hanging on the wall uses them.
public sealed partial class WallSubFloorCheck : WallCheck
{
    [Dependency] private EntityQuery<NodeContainerComponent> _nodeQuery;
    [Dependency] private EntityQuery<SubFloorHideComponent> _subFloorQuery;
    [Dependency] private EntityQuery<WallMountComponent> _wallMountQuery;

    public override IEnumerable<MappingProblem> Run(MappingCheckContext context)
    {
        foreach (var tile in GetWalls(context).Select(wall => wall.Tile.GridIndices).Distinct())
        {
            var anchored = Map.GetAnchoredEntities(context.Grid, tile);
            while (anchored.MoveNext(out var uid))
            {
                if (_subFloorQuery.HasComp(uid) && !IsUsedByWallMount(uid.Value))
                    yield return Report(uid.Value, true);
            }
        }
    }

    private bool IsUsedByWallMount(EntityUid uid)
    {
        return _nodeQuery.TryComp(uid, out var nodes) &&
               nodes.Nodes.Values.Any(node => node.ReachableNodes.Any(other => _wallMountQuery.HasComp(other.Owner)));
    }
}

/// Finds things that shouldn't be on any map, even inside containers.
public sealed partial class ForbiddenEntityCheck : MappingCheck
{
    [Dependency] private IPrototypeManager _prototype = default!;

    [DataField]
    public HashSet<ProtoId<EntityCategoryPrototype>> Categories = new();

    /// Words in the suffix shown while mapping.
    [DataField]
    public HashSet<string> Suffixes = new();

    /// These, and everything that has one of them as a parent.
    [DataField]
    public HashSet<EntProtoId> Entities = new();

    public override IEnumerable<MappingProblem> Run(MappingCheckContext context)
    {
        var forbidden = new Dictionary<string, bool>();
        var toCheck = new Stack<EntityUid>(context.Entities);
        while (toCheck.TryPop(out var uid))
        {
            var children = EntMan.GetComponent<TransformComponent>(uid).ChildEnumerator;
            while (children.MoveNext(out var child))
            {
                toCheck.Push(child);
            }

            if (EntMan.GetComponent<MetaDataComponent>(uid).EntityPrototype is not { } prototype)
                continue;

            if (!forbidden.TryGetValue(prototype.ID, out var isForbidden))
                forbidden[prototype.ID] = isForbidden = IsForbidden(prototype);

            if (isForbidden)
                yield return Report(uid);
        }
    }

    private bool IsForbidden(EntityPrototype prototype)
    {
        return prototype.Categories.Any(category => Categories.Contains(category.ID)) ||
               prototype.EditorSuffix is { } suffix && Suffixes.Any(word => suffix.Contains(word, StringComparison.OrdinalIgnoreCase)) ||
               _prototype.IsOrInherits(prototype, Entities);
    }
}

/// Finds walls, cables and the like that the fixrotations command would turn.
public sealed partial class RotationCheck : MappingCheck
{
    public override IEnumerable<MappingProblem> Run(MappingCheckContext context)
    {
        foreach (var uid in context.Entities)
        {
            if (EntMan.GetComponent<TransformComponent>(uid).LocalRotation != Angle.Zero &&
                FixRotationsCommand.HasFixedRotation(uid, EntMan))
            {
                yield return Report(uid);
            }
        }
    }
}

/// Finds doors that don't line up with the walls next to them.
public sealed partial class AlignmentCheck : MappingCheck
{
    [Dependency] private SharedStructureAlignerSystem _aligner = default!;

    public override IEnumerable<MappingProblem> Run(MappingCheckContext context)
    {
        foreach (var uid in context.Entities)
        {
            if (EntMan.TryGetComponent(uid, out StructureAlignerComponent? aligner) && _aligner.IsMisaligned((uid, aligner)))
                yield return Report(uid);
        }
    }
}

/// Finds identical things on top of each other. Markers and spawners are often stacked on purpose.
public sealed partial class DuplicateCheck : MappingCheck
{
    [Dependency] private SharedMapSystem _map = default!;

    [Dependency] private EntityQuery<PhysicsComponent> _physicsQuery;

    public override IEnumerable<MappingProblem> Run(MappingCheckContext context)
    {
        var found = new HashSet<(string, Vector2i, Direction, AtmosPipeLayer?)>();
        foreach (var uid in context.Entities)
        {
            var xform = EntMan.GetComponent<TransformComponent>(uid);
            if (!xform.Anchored ||
                !_physicsQuery.HasComp(uid) ||
                EntMan.GetComponent<MetaDataComponent>(uid).EntityPrototype is not { } prototype)
            {
                continue;
            }

            var tile = _map.TileIndicesFor(context.Grid, xform.Coordinates);
            var layer = EntMan.GetComponentOrNull<AtmosPipeLayersComponent>(uid)?.CurrentPipeLayer;
            if (!found.Add((prototype.ID, tile, xform.LocalRotation.GetDir(), layer)))
                yield return Report(uid);
        }
    }
}

/// Finds things that are normally anchored but aren't.
public sealed partial class LooseCheck : MappingCheck
{
    [Dependency] private IComponentFactory _factory = default!;

    public override IEnumerable<MappingProblem> Run(MappingCheckContext context)
    {
        foreach (var uid in context.Entities)
        {
            if (!EntMan.GetComponent<TransformComponent>(uid).Anchored &&
                EntMan.GetComponent<MetaDataComponent>(uid).EntityPrototype is { } prototype &&
                prototype.TryComp<TransformComponent>(out var original, _factory) &&
                original.Anchored)
            {
                yield return Report(uid);
            }
        }
    }
}

/// Finds things on the map that aren't on any grid.
public sealed partial class FloatingCheck : MappingCheck
{
    public override IEnumerable<MappingProblem> Run(MappingCheckContext context)
    {
        // Everything on a planet is on the map, since it is also the grid.
        if (context.Map == context.Grid.Owner)
            yield break;

        var children = EntMan.GetComponent<TransformComponent>(context.Map).ChildEnumerator;
        while (children.MoveNext(out var uid))
        {
            if (!EntMan.HasComponent<MapGridComponent>(uid) &&
                !EntMan.HasComponent<ActorComponent>(uid) &&
                !EntMan.HasComponent<GhostComponent>(uid) &&
                EntMan.GetComponent<MetaDataComponent>(uid).EntityPrototype != null)
            {
                yield return Report(uid);
            }
        }
    }
}
