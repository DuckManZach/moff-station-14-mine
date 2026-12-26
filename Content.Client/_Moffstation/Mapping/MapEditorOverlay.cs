using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Shared.Enums;
using Robust.Shared.Prototypes;
using static Content.Client._Moffstation.Mapping.MapEditorState;

namespace Content.Client._Moffstation.Mapping;

public sealed partial class MapEditorOverlay : Robust.Client.Graphics.Overlay
{
    [Dependency] private IEntityManager _entities = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;

    private static readonly ProtoId<ShaderPrototype> UnshadedShader = "unshaded";

    private readonly SpriteSystem _sprite;
    private (EntityUid Entity, Color OldColor, Color Tint)? _tinted;

    private readonly MapEditorState _state;
    private readonly ShaderInstance _shader;

    public override OverlaySpace Space => OverlaySpace.WorldSpace;

    public MapEditorOverlay(MapEditorState state)
    {
        IoCManager.InjectDependencies(this);

        _sprite = _entities.System<SpriteSystem>();
        _state = state;
        _shader = _prototypes.Index(UnshadedShader).Instance();
    }

    public void RestoreColors()
    {
        // Leave the color alone if something else changed it in the meantime.
        if (_tinted is var (entity, oldColor, tint) &&
            _entities.TryGetComponent(entity, out SpriteComponent? sprite) &&
            sprite.Color == tint)
        {
            _sprite.SetColor((entity, sprite), oldColor);
        }

        _tinted = null;
    }

    private bool TryTintHovered()
    {
        if (_state.GetHoveredEntity() is not { } entity ||
            !_entities.TryGetComponent(entity, out SpriteComponent? sprite))
        {
            return false;
        }

        _tinted = (entity, sprite.Color, _state.Meta.Color);
        _sprite.SetColor((entity, sprite), _state.Meta.Color);
        return true;
    }

    protected override void Draw(in OverlayDrawArgs args)
    {
        RestoreColors();

        var handle = args.WorldHandle;
        handle.UseShader(_shader);

        switch (_state.Meta.State)
        {
            case CursorState.None:
            case CursorState.Select:
                break;
            case CursorState.Tile:
                if (_state.GetHoveredTileBox2() is { } tile)
                    handle.DrawRect(tile, _state.Meta.Color);
                break;
            case CursorState.Entity:
            case CursorState.EntityForTool:
                TryTintHovered();
                break;
            case CursorState.EntityOrTile:
                if (!TryTintHovered() && _state.GetHoveredTileBox2() is { } box)
                    handle.DrawRect(box, _state.Meta.SecondColor ?? _state.Meta.Color);
                break;
            default:
                throw new ArgumentOutOfRangeException();
        }
    }
}
