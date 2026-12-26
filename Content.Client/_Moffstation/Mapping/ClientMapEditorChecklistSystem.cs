using Content.Shared._Moffstation.Mapping;
using Content.Shared.Roles;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.Client._Moffstation.Mapping;

/// Asks the server about checklists and rooms for the map editor.
public sealed partial class ClientMapEditorChecklistSystem : EntitySystem
{
    public event Action<MapEditorChecklistsEvent>? ChecklistsListed;
    public event Action<MapEditorCheckResultEvent>? Checked;
    public event Action<MapEditorRoomEvent>? RoomFound;

    [SubscribeNetworkEvent]
    private void OnChecklists(MapEditorChecklistsEvent args)
    {
        ChecklistsListed?.Invoke(args);
    }

    [SubscribeNetworkEvent]
    private void OnCheckResult(MapEditorCheckResultEvent args)
    {
        Checked?.Invoke(args);
    }

    [SubscribeNetworkEvent]
    private void OnRoom(MapEditorRoomEvent args)
    {
        RoomFound?.Invoke(args);
    }

    public void ListChecklists()
    {
        RaiseNetworkEvent(new MapEditorListChecklistsEvent());
    }

    public void Check(
        EntityUid grid,
        string checklist,
        string? map,
        int? players,
        Dictionary<ProtoId<JobPrototype>, int> slots)
    {
        RaiseNetworkEvent(new MapEditorCheckEvent(GetNetEntity(grid), checklist, map, players, slots));
    }

    public void SetTask(NetEntity grid, string task, bool done)
    {
        RaiseNetworkEvent(new MapEditorSetTaskEvent(grid, task, done));
    }

    public void GoTo(NetCoordinates coordinates)
    {
        RaiseNetworkEvent(new MapEditorGoToEvent(coordinates));
    }

    public void RequestRoom(NetEntity grid, Vector2i tile)
    {
        RaiseNetworkEvent(new MapEditorRoomRequestEvent(grid, tile));
    }
}
