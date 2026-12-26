using System.Numerics;
using Content.Client._ES.Mapping;
using Content.Client.Decals;
using Content.Shared._ES.Mapping;
using Content.Shared.Decals;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;
using Robust.Shared.Enums;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Prototypes;

namespace Content.Client._Moffstation.Mapping;

/// Draws a see-through copy of a selection where it would be placed.
public sealed partial class MapEditorMovePreviewOverlay : Robust.Client.Graphics.Overlay
{
    [Dependency] private IEntityManager _entities = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private IResourceCache _resources = default!;
    [Dependency] private ITileDefinitionManager _tiles = default!;

    private const float Alpha = 0.5f;

    private readonly DecalSystem _decal;
    private readonly ESSelectionSystem _selection;
    private readonly SpriteSystem _sprite;
    private readonly TransformSystem _transform;

    private readonly HashSet<Vector2i> _indices = new();
    private readonly List<(DecalIndex Index, Decal Decal)> _decals = new();
    private readonly List<Entity<SpriteComponent>> _sprites = new();

    public override OverlaySpace Space => OverlaySpace.WorldSpace;

    public MapEditorMovePreviewOverlay()
    {
        IoCManager.InjectDependencies(this);

        _decal = _entities.System<DecalSystem>();
        _selection = _entities.System<ESSelectionSystem>();
        _sprite = _entities.System<SpriteSystem>();
        _transform = _entities.System<TransformSystem>();

        // After the selected entities get their own color back.
        ZIndex = 1;
    }

    protected override void Draw(in OverlayDrawArgs args)
    {
        var handle = args.WorldHandle;
        handle.UseShader(null);

        var query = _entities.AllEntityQueryEnumerator<ESMapperComponent>();
        while (query.MoveNext(out var mapper))
        {
            var delta = _selection.GetMoveDelta(mapper);
            if (delta == Vector2.Zero)
                continue;

            EntityUid? movedGrid = null;
            if (mapper.ActiveGridSelection is { } box && _selection.GetSelectedGrid(box) is { } grid)
            {
                movedGrid = grid;
                if (_entities.GetComponent<TransformComponent>(grid).MapID == args.MapId)
                    DrawGrid(args, grid, box, delta);
            }

            if (mapper.ActiveEntitySelection is { } selected)
                DrawEntities(args, selected, movedGrid, delta);
        }

        handle.SetTransform(Matrix3x2.Identity);
        handle.UseShader(null);
    }

    private void DrawGrid(in OverlayDrawArgs args, Entity<MapGridComponent> grid, ESSelectionBox box, Vector2 delta)
    {
        var handle = args.WorldHandle;
        var tileSize = grid.Comp.TileSize;
        var (_, gridRotation, gridMatrix, invGridMatrix) = _transform.GetWorldPositionRotationMatrixWithInv(grid);
        var matrix = Matrix3x2.Multiply(gridMatrix, Matrix3Helpers.CreateTranslation(delta));
        // Where the visible part of the copy is copied from.
        var visible = invGridMatrix.TransformBox(args.WorldAABB.Translated(-delta)).Enlarged(tileSize);
        var tileQuad = Box2.CenteredAround(Vector2.Zero, new Vector2(tileSize));

        _indices.Clear();
        foreach (var (index, tile) in _selection.GetSourceTiles(grid, box))
        {
            var center = (index + new Vector2(0.5f)) * tileSize;
            if (!visible.Contains(center))
                continue;

            _indices.Add(index);

            var definition = _tiles[tile.TypeId];
            if (definition.Sprite is not { } sprite)
                continue;

            // The same order as when the grid itself is drawn: turned first, then mirrored.
            var turned = definition.AllowRotationMirror ? tile.RotationMirroring : 0;
            var angle = new Angle(turned % 4 * MathHelper.PiOver2);
            var tileMatrix = turned < 4
                ? Matrix3Helpers.CreateTransform(center, angle)
                : Matrix3Helpers.CreateTransform(center, -angle, new Vector2(-1, 1));

            handle.SetTransform(Matrix3x2.Multiply(tileMatrix, matrix));
            handle.DrawTextureRectRegion(
                _resources.GetResource<TextureResource>(sprite).Texture,
                tileQuad,
                Color.White.WithAlpha(Alpha),
                UIBox2.FromDimensions(
                    tile.Variant * EyeManager.PixelsPerMeter,
                    0,
                    EyeManager.PixelsPerMeter,
                    EyeManager.PixelsPerMeter));
        }

        _decals.Clear();
        foreach (var found in _decal.GetDecalsIntersecting(grid, visible))
        {
            if (_indices.Contains(found.Decal.Coordinates.Floored()))
                _decals.Add(found);
        }

        _decals.Sort((x, y) =>
            (x.Decal.ZIndex, x.Index.Id).CompareTo((y.Decal.ZIndex, y.Index.Id)));

        handle.SetTransform(matrix);
        var eyeRotation = args.Viewport.Eye?.Rotation ?? Angle.Zero;
        var cardinal = (eyeRotation + gridRotation).GetCardinalDir().ToAngle();
        foreach (var (_, decal) in _decals)
        {
            if (!_prototypes.TryIndex<DecalPrototype>(decal.Id, out var prototype))
                continue;

            var color = decal.Color ?? Color.White;
            handle.DrawTexture(
                _sprite.Frame0(prototype.Sprite),
                decal.Coordinates,
                prototype.SnapCardinals ? decal.Angle - cardinal : decal.Angle,
                color.WithAlpha(color.A * Alpha));
        }
    }

    private void DrawEntities(in OverlayDrawArgs args, HashSet<EntityUid> selected, EntityUid? movedGrid, Vector2 delta)
    {
        var visible = args.WorldAABB.Enlarged(2);

        _sprites.Clear();
        foreach (var uid in selected)
        {
            if (!_entities.TryGetComponent(uid, out SpriteComponent? sprite) || !sprite.Visible)
                continue;

            var transform = _entities.GetComponent<TransformComponent>(uid);
            if (transform.MapID != args.MapId || !visible.Contains(_transform.GetWorldPosition(transform) + delta))
                continue;

            // Stays on its own grid.
            if (movedGrid != null && transform.Anchored && transform.ParentUid != movedGrid)
                continue;

            _sprites.Add((uid, sprite));
        }

        _sprites.Sort((x, y) =>
            (x.Comp.DrawDepth, x.Comp.RenderOrder, x.Owner).CompareTo((y.Comp.DrawDepth, y.Comp.RenderOrder, y.Owner)));

        var eyeRotation = args.Viewport.Eye?.Rotation ?? Angle.Zero;
        foreach (var ent in _sprites)
        {
            var (position, rotation) = _transform.GetWorldPositionRotation(ent.Owner);
            var color = ent.Comp.Color;
            _sprite.SetColor(ent.AsNullable(), color.WithAlpha(color.A * Alpha));
            _sprite.RenderSprite(ent, args.WorldHandle, eyeRotation, rotation, position + delta);
            _sprite.SetColor(ent.AsNullable(), color);
        }
    }
}
