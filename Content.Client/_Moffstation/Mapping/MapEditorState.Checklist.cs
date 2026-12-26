using Content.Shared._Moffstation.Mapping;
using Content.Shared.Administration;
using Robust.Client.UserInterface.CustomControls;
using Robust.Shared.Input.Binding;
using Robust.Shared.Map;

namespace Content.Client._Moffstation.Mapping;

public sealed partial class MapEditorState
{
    /// How long a room is shown before asking again, in case someone changed it.
    private static readonly TimeSpan RoomRefreshInterval = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan RoomRequestInterval = TimeSpan.FromSeconds(0.1);
    private static readonly TimeSpan TargetInterval = TimeSpan.FromSeconds(0.25);
    private static readonly List<NetCoordinates> NoHighlights = new();

    private ClientMapEditorChecklistSystem _checklist = default!;
    private MapEditorRoomOverlay _roomOverlay = default!;
    private MapEditorRoomEvent? _room;
    private (NetEntity Grid, Vector2i Tile)? _requestedTile;
    private TimeSpan _nextRoomRefresh;
    private TimeSpan _nextRoomRequest;
    private TimeSpan _nextTargetUpdate;
    private bool _showRooms;

    private void StartChecklist()
    {
        _checklist = _entityManager.System<ClientMapEditorChecklistSystem>();
        _checklist.RoomFound += OnRoomFound;
        Screen.Checklist.CheckPressed += OnCheckPressed;
        Screen.Checklist.RoomsToggled += SetShowRooms;

        _roomOverlay = new MapEditorRoomOverlay();
        _overlays.AddOverlay(_roomOverlay);
        SetShowRooms(false);
    }

    private void StopChecklist()
    {
        _checklist.RoomFound -= OnRoomFound;
        Screen.Checklist.CheckPressed -= OnCheckPressed;
        Screen.Checklist.RoomsToggled -= SetShowRooms;
        _overlays.RemoveOverlay(_roomOverlay);
    }

    private void OnCheckPressed()
    {
        Screen.Tools.UpdateGrids();
        if (Screen.Tools.Grid is { } grid)
            Screen.Checklist.Check(grid);
    }

    private void SetShowRooms(bool show)
    {
        _showRooms = show && _admin.HasFlag(AdminFlags.Mapping);
        _room = null;
        _requestedTile = null;
        Screen.Checklist.SetShowingRooms(_showRooms);
    }

    private bool HandleShowRooms(in PointerInputCmdHandler.PointerInputCmdArgs args)
    {
        SetShowRooms(!_showRooms);
        return true;
    }

    private void OnRoomFound(MapEditorRoomEvent args)
    {
        _room = args;
    }

    private void UpdateChecklist()
    {
        var isOpen = Screen.Checklist.VisibleInTree;
        _roomOverlay.Highlighted = isOpen ? Screen.Checklist.Highlighted : NoHighlights;
        _roomOverlay.Room = null;

        if (isOpen && _timing.RealTime >= _nextTargetUpdate)
        {
            _nextTargetUpdate = _timing.RealTime + TargetInterval;
            UpdateCheckTarget();
        }

        if (!_showRooms || GetHoveredTile() is not { } hovered)
            return;

        var isKnown = _room != null && _room.Grid == hovered.Grid && _room.Tiles.Contains(hovered.Tile);
        if (isKnown)
            _roomOverlay.Room = _room;

        if (_timing.RealTime < _nextRoomRequest ||
            (isKnown || _requestedTile == hovered) && _timing.RealTime < _nextRoomRefresh)
        {
            return;
        }

        _requestedTile = hovered;
        _nextRoomRequest = _timing.RealTime + RoomRequestInterval;
        _nextRoomRefresh = _timing.RealTime + RoomRefreshInterval;
        _checklist.RequestRoom(hovered.Grid, hovered.Tile);
    }

    private void UpdateCheckTarget()
    {
        Screen.Tools.UpdateGrids();
        var grid = Screen.Tools.Grid is { } uid ? Screen.Tools.GetName(uid) : null;
        var blockReason = !_admin.HasFlag(AdminFlags.Mapping)
            ? Loc.GetString("map-editor-checklist-no-permission")
            : grid == null
                ? Loc.GetString("map-editor-tools-needs-grid")
                : null;
        Screen.Checklist.SetTarget(grid, blockReason);
    }

    private (NetEntity Grid, Vector2i Tile)? GetHoveredTile()
    {
        if (GetHoveredGrid() is not { } grid || UserInterfaceManager.CurrentlyHovered is not IViewportControl viewport)
            return null;

        var position = viewport.PixelToMap(_input.MouseScreenPosition.Position);
        return (_entityManager.GetNetEntity(grid), _map.TileIndicesFor(grid, position));
    }
}
