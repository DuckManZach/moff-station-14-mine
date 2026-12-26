using System.Linq;
using System.Numerics;
using Content.Shared.Decals;
using Content.Shared.Maps;
using JetBrains.Annotations;
using Robust.Shared.GameStates;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Player;
using Robust.Shared.Serialization;

// ReSharper disable once CheckNamespace
namespace Content.Shared._ES.Mapping;

public abstract partial class ESSharedSelectionSystem
{
    [Dependency] private SharedDecalSystem _decal = default!;
    [Dependency] private TileSystem _tile = default!;

    [Dependency] private EntityQuery<ActorComponent> _actorQuery;
    [Dependency] private EntityQuery<ChunkEntityComponent> _chunkQuery;

    private const float MinMoveDistanceSquared = 0.15f;

    /// Updates whatever remembers where anchored entities were, since they are moved without being unanchored.
    protected abstract void RefreshMoved(Entity<MapGridComponent> grid, IEnumerable<EntityUid> moved, Vector2i offset);

    private void OnPlaceSelection(Entity<ESMapperComponent> ent, ref MapEditorPlaceSelectionMessage args)
    {
        if (GetMoveLine(ent.Comp) is not { } line)
            return;

        ent.Comp.ActiveGridSelection = Move(ent.Comp.ActiveGridSelection, ent.Comp.ActiveEntitySelection, line);
        ent.Comp.SelectionState = new ESSelectionState.Idle();
        OnStateUpdated(ent);
        Dirty(ent);
    }

    /// How far the selection would move if it was placed now, or zero.
    [PublicAPI]
    public Vector2 GetMoveDelta(ESMapperComponent mapper)
    {
        return GetMoveLine(mapper) is { } line ? GetMoveDelta(mapper.ActiveGridSelection, line) : Vector2.Zero;
    }

    /// How far moving along a line really moves things, which is by whole tiles if there are tiles in the box.
    [PublicAPI]
    public Vector2 GetMoveDelta(ESSelectionBox? box, ESLine line)
    {
        // The grid it was on can be deleted.
        if (!Exists(line.RelativeTo) || Vector2.DistanceSquared(line.Start, line.End) <= MinMoveDistanceSquared)
            return Vector2.Zero;

        var start = _xform.ToMapCoordinates(new EntityCoordinates(line.RelativeTo, line.Start));
        var end = _xform.ToMapCoordinates(new EntityCoordinates(line.RelativeTo, line.End));
        var delta = end.Position - start.Position;

        if (box is not { } selBox || GetSelectedGrid(selBox) is not { } grid)
            return delta;

        return _xform.GetWorldRotation(grid.Owner).RotateVec((Vector2) GetTileOffset(grid, delta) * grid.Comp.TileSize);
    }

    private Vector2i GetTileOffset(Entity<MapGridComponent> grid, Vector2 worldDelta)
    {
        var localDelta = (-_xform.GetWorldRotation(grid.Owner)).RotateVec(worldDelta) / grid.Comp.TileSize;
        return new Vector2i((int) MathF.Round(localDelta.X), (int) MathF.Round(localDelta.Y));
    }

    /// A preview can wait while the player goes to another map, or while its grid is deleted.
    protected bool CanContinue(ESLine line, EntityCoordinates coordinates)
    {
        return Exists(line.RelativeTo) && Transform(line.RelativeTo).MapID == _xform.GetMapId(coordinates);
    }

    private static ESLine? GetMoveLine(ESMapperComponent mapper)
    {
        return mapper.SelectionState switch
        {
            ESSelectionState.Moving { Line: var line } => line,
            ESSelectionState.Placing { Line: var line } => line,
            _ => null,
        };
    }

    /// Players stay where they are, and moving a chunk would shift all the decals on it.
    private bool CanSelect(EntityUid uid)
    {
        return !_actorQuery.HasComp(uid) && !_chunkQuery.HasComp(uid);
    }

    /// Picks up the decals on some tiles. Clearing a tile also deletes decals on its edges, so those come along too.
    private List<Decal> TakeDecals(EntityUid grid, HashSet<Vector2i> tiles)
    {
        var taken = new List<(DecalIndex Index, Decal Decal)>();
        foreach (var tile in tiles)
        {
            foreach (var found in _decal.GetDecalsIntersecting(grid, Box2.FromDimensions(tile, Vector2.One)))
            {
                if (_decal.RemoveDecal(grid, found.Index))
                    taken.Add(found);
            }
        }

        // Overlapping decals are drawn in the order of their IDs.
        return taken.OrderBy(entry => entry.Index.Id).Select(entry => entry.Decal).ToList();
    }

    /// Puts decals back down, moving the ones that were on the given tiles.
    private void PlaceDecals(EntityUid grid, List<Decal> decals, HashSet<Vector2i> tiles, Vector2 offset)
    {
        foreach (var decal in decals)
        {
            var position = tiles.Contains(decal.Coordinates.Floored())
                ? decal.Coordinates + offset
                : decal.Coordinates;
            _decal.TryAddDecal(decal.WithCoordinates(position), new EntityCoordinates(grid, position), out _);
        }
    }
}

public abstract partial record ESSelectionState
{
    /// Moved, but only as a preview until the player places it.
    public sealed partial record Placing : ESSelectionState
    {
        public readonly ESLine Line;

        public Placing(ESLine line)
        {
            Line = line;
        }
    }
}

public abstract partial record ESNetSelectionState
{
    [Serializable, NetSerializable]
    public sealed record Placing : ESNetSelectionState
    {
        public readonly ESNetLine Line;

        public Placing(ESNetLine line)
        {
            Line = line;
        }
    }
}

/// Sent when the player places the selection where its preview is.
[Serializable, NetSerializable]
public sealed class MapEditorPlaceSelectionMessage : ESMappingMessage;

/// Sent when the player starts or stops using the map editor's select tool.
[Serializable, NetSerializable]
public sealed class MapEditorSelectEvent(bool enabled) : EntityEventArgs
{
    public readonly bool Enabled = enabled;
}
