using System.Numerics;
using Content.Client.Stylesheets.Fonts;
using Content.Shared._Moffstation.Mapping;
using Robust.Client.Graphics;
using Robust.Client.Input;
using Robust.Client.ResourceManagement;
using Robust.Client.UserInterface;
using Robust.Shared.Enums;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;

namespace Content.Client._Moffstation.Mapping;

/// Tints the room under the mouse, says what it is, and marks the places with a problem from the checklist.
public sealed partial class MapEditorRoomOverlay : Robust.Client.Graphics.Overlay
{
    private const float TintAlpha = 0.25f;
    private const float HighlightSize = 1.2f;
    private const int FontSize = 12;

    private static readonly Vector2 TextOffset = new(16, 16);
    private static readonly Color HighlightColor = Color.Orange;

    [Dependency] private IEntityManager _entities = default!;
    [Dependency] private IInputManager _input = default!;
    [Dependency] private IResourceCache _cache = default!;
    [Dependency] private IUserInterfaceManager _ui = default!;

    private readonly EntityLookupSystem _lookup;
    private readonly SharedTransformSystem _transform;
    private readonly Font _font;

    /// The room under the mouse, or null if it isn't known yet.
    public MapEditorRoomEvent? Room;

    public List<NetCoordinates> Highlighted = new();

    public override OverlaySpace Space => OverlaySpace.WorldSpace | OverlaySpace.ScreenSpace;

    public MapEditorRoomOverlay()
    {
        IoCManager.InjectDependencies(this);
        _lookup = _entities.System<EntityLookupSystem>();
        _transform = _entities.System<SharedTransformSystem>();
        _font = new NotoFontFamilyStack(_cache).GetFont(FontSize);
    }

    protected override void Draw(in OverlayDrawArgs args)
    {
        if (args.Space == OverlaySpace.ScreenSpace)
        {
            DrawName(args);
            return;
        }

        DrawRoom(args);
        DrawHighlights(args);
    }

    private void DrawName(in OverlayDrawArgs args)
    {
        if (Room is not { } room)
            return;

        var scale = _ui.RootControl.UIScale;
        var name = room.Name ?? GetName(room.Kind);
        if (room is { Name: not null, Kind: MapEditorRoomKind.OpenToSpace })
            name = $"{name} ({GetName(room.Kind)})";

        args.ScreenHandle.DrawString(_font, _input.MouseScreenPosition.Position + TextOffset * scale, name, scale, GetColor(room.Kind));
    }

    private void DrawRoom(in OverlayDrawArgs args)
    {
        if (Room is not { } room ||
            !_entities.TryGetEntity(room.Grid, out var uid) ||
            !_entities.TryGetComponent(uid, out MapGridComponent? grid) ||
            !_entities.TryGetComponent(uid, out TransformComponent? xform) ||
            xform.MapID != args.MapId)
        {
            return;
        }

        var (_, _, matrix, inverse) = _transform.GetWorldPositionRotationMatrixWithInv(xform);
        var visible = inverse.TransformBox(args.WorldBounds);
        var color = GetColor(room.Kind);
        var handle = args.WorldHandle;
        handle.SetTransform(matrix);

        foreach (var tile in room.Tiles)
        {
            var box = _lookup.GetLocalBounds(tile, grid.TileSize);
            if (visible.Intersects(box))
                handle.DrawRect(box, color.WithAlpha(TintAlpha));
        }

        foreach (var door in room.Doors)
        {
            handle.DrawRect(_lookup.GetLocalBounds(door, grid.TileSize), color, false);
        }

        handle.SetTransform(Matrix3x2.Identity);
    }

    private void DrawHighlights(in OverlayDrawArgs args)
    {
        foreach (var location in Highlighted)
        {
            var coordinates = _entities.GetCoordinates(location);
            if (!coordinates.IsValid(_entities))
                continue;

            var position = _transform.ToMapCoordinates(coordinates);
            if (position.MapId != args.MapId)
                continue;

            // Turned like the grid it is on.
            var box = Box2.CenteredAround(position.Position, new Vector2(HighlightSize));
            var rotation = _transform.GetWorldRotation(coordinates.EntityId);
            args.WorldHandle.DrawRect(new Box2Rotated(box, rotation, position.Position), HighlightColor, false);
        }
    }

    private static string GetName(MapEditorRoomKind kind)
    {
        return Loc.GetString(kind switch
        {
            MapEditorRoomKind.Room or MapEditorRoomKind.Unknown => "map-editor-room-unknown",
            MapEditorRoomKind.OpenToSpace => "map-editor-room-open-to-space",
            MapEditorRoomKind.Wall => "map-editor-room-wall",
            MapEditorRoomKind.Doorway => "map-editor-room-doorway",
            MapEditorRoomKind.Space => "map-editor-room-space",
            _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, null),
        });
    }

    private static Color GetColor(MapEditorRoomKind kind)
    {
        return kind switch
        {
            MapEditorRoomKind.Room => Color.LimeGreen,
            MapEditorRoomKind.Unknown => Color.Yellow,
            MapEditorRoomKind.OpenToSpace => Color.Red,
            MapEditorRoomKind.Wall or MapEditorRoomKind.Doorway or MapEditorRoomKind.Space => Color.LightGray,
            _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, null),
        };
    }
}
