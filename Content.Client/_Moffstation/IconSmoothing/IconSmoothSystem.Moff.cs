using Robust.Shared.Map;

// ReSharper disable once CheckNamespace
namespace Content.Client.IconSmoothing;

public sealed partial class IconSmoothSystem
{
    /// Anchored entities can be moved without being unanchored first, such as by the map editor.
    [SubscribeLocalEvent]
    private void OnMove(Entity<IconSmoothComponent> entity, ref MoveEvent args)
    {
        if (!entity.Comp.Enabled || !args.Component.Anchored || args.OnlyRotation)
            return;

        if (_mapGridQuery.TryComp(args.OldPosition.EntityId, out var oldGrid))
        {
            var tile = _map.TileIndicesFor(args.OldPosition.EntityId, oldGrid, args.OldPosition);
            RemoveTileKey((args.OldPosition.EntityId, oldGrid), entity, tile);
            UpdateNeighbors((entity, entity.Comp, args.Component), (args.OldPosition.EntityId, oldGrid), tile, false);
        }

        AddTile((entity, entity.Comp, args.Component), entity.Comp.Key);
    }
}
