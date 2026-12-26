using Content.Shared._Moffstation.Mapping;
using Content.Shared.Administration;
using Robust.Shared.Map.Components;

namespace Content.Client._Moffstation.Mapping;

public sealed partial class MapEditorState
{
    private ClientMapEditorFileSystem _files = default!;
    private MapEditorSaveWindow? _saveWindow;
    private Action<EntityUid>? _entityPicked;

    private void StartTools()
    {
        _files = _entityManager.System<ClientMapEditorFileSystem>();
        _files.SaveFinished += OnSaveFinished;
        Screen.Tools.SavePressed += OpenSaveWindow;
        Screen.Tools.EntityPickRequested += StartEntityPick;
    }

    private void StopTools()
    {
        _files.SaveFinished -= OnSaveFinished;
        Screen.Tools.SavePressed -= OpenSaveWindow;
        Screen.Tools.EntityPickRequested -= StartEntityPick;
        _saveWindow?.Close();
    }

    /// Offers to save the map, or the grid if that is what was loaded from a file.
    private void OpenSaveWindow()
    {
        Screen.Tools.UpdateGrids();
        var map = _entityManager.GetComponentOrNull<TransformComponent>(_player.LocalEntity)?.MapUid;
        OpenSaveWindow(!_entityManager.HasComponent<MapEditorFileComponent>(map) &&
                       _entityManager.HasComponent<MapEditorFileComponent>(Screen.Tools.Grid));
    }

    private void OpenSaveWindow(bool selectGrid)
    {
        if (!_admin.HasFlag(AdminFlags.Mapping) ||
            !_entityManager.TryGetComponent(_player.LocalEntity, out TransformComponent? xform) ||
            xform.MapUid is not { } map)
        {
            return;
        }

        if (_saveWindow is not { IsOpen: true })
        {
            _saveWindow = UserInterfaceManager.CreateWindow<MapEditorSaveWindow>();
            _saveWindow.SavePressed += _files.Save;
            _saveWindow.OpenCentered();
        }

        // On a planet the map is also a grid, and can only be saved as a map.
        var grid = Screen.Tools.Grid is { } uid && !_entityManager.HasComponent<MapComponent>(uid) ? uid : (EntityUid?) null;
        _saveWindow.SetTargets(
            (map, GetFile(map)),
            grid is { } target ? (target, GetFile(target)) : null,
            selectGrid);
    }

    private string GetFile(EntityUid uid)
    {
        return _entityManager.GetComponentOrNull<MapEditorFileComponent>(uid)?.Path.CanonPath
               ?? $"{MapEditorFileSystem.MapFolder}/";
    }

    private void OnSaveFinished(MapEditorSaveResultEvent args)
    {
        _saveWindow?.ShowResult(args.Path, args.Result);

#if !FULL_RELEASE
        // Only whole maps can be sent to the player as a file.
        if (args.Result == MapEditorSaveResult.NoRepository &&
            _admin.HasFlag(AdminFlags.Host) &&
            _entityManager.HasComponent<MapComponent>(_entityManager.GetEntity(args.Target)))
        {
            SaveMap();
        }
#endif
    }

    /// Lets the player click an entity, for tools that need one.
    private void StartEntityPick(Action<EntityUid> picked)
    {
        Deselect();
        _placement.Clear();
        Screen.UnPressActionsExcept(null);
        _entityPicked = picked;
        Meta.State = CursorState.EntityForTool;
        Meta.Color = PickColor;
    }

    private bool TryPickForTool(EntityUid uid)
    {
        if (Meta.State != CursorState.EntityForTool)
            return false;

        // Keep going after a missed click.
        if (!uid.IsValid())
            return true;

        Meta.State = CursorState.None;
        _entityPicked?.Invoke(uid);
        _entityPicked = null;
        return true;
    }
}
