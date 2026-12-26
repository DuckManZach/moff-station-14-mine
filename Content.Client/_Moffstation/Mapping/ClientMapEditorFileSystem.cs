using System.Numerics;
using Content.Shared._Moffstation.Mapping;

namespace Content.Client._Moffstation.Mapping;

public sealed partial class ClientMapEditorFileSystem : MapEditorFileSystem
{
    public event Action<MapEditorSaveResultEvent>? SaveFinished;
    public event Action<MapEditorFilesEvent>? FilesListed;

    [SubscribeNetworkEvent]
    private void OnSaveResult(MapEditorSaveResultEvent args)
    {
        SaveFinished?.Invoke(args);
    }

    [SubscribeNetworkEvent]
    private void OnFiles(MapEditorFilesEvent args)
    {
        FilesListed?.Invoke(args);
    }

    public void ListFiles()
    {
        RaiseNetworkEvent(new MapEditorListFilesEvent());
    }

    public void Save(EntityUid target, string path, bool overwrite)
    {
        if (!Exists(target))
        {
            SaveFinished?.Invoke(new MapEditorSaveResultEvent(NetEntity.Invalid, path, MapEditorSaveResult.InvalidTarget));
            return;
        }

        RaiseNetworkEvent(new MapEditorSaveRequestEvent(GetNetEntity(target), path, overwrite));
    }

    public void OpenMap(string path)
    {
        RaiseNetworkEvent(new MapEditorOpenMapEvent(path));
    }

    public void LoadGrid(string path, Vector2 offset)
    {
        RaiseNetworkEvent(new MapEditorLoadGridEvent(path, offset));
    }
}
