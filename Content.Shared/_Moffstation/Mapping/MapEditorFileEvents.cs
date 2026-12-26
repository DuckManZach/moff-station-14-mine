using System.Numerics;
using Robust.Shared.Serialization;

namespace Content.Shared._Moffstation.Mapping;

/// Asks the server to save a map or grid into the repository it runs from.
[Serializable, NetSerializable]
public sealed class MapEditorSaveRequestEvent(NetEntity target, string path, bool overwrite) : EntityEventArgs
{
    public readonly NetEntity Target = target;
    public readonly string Path = path;
    public readonly bool Overwrite = overwrite;
}

[Serializable, NetSerializable]
public sealed class MapEditorSaveResultEvent(NetEntity target, string path, MapEditorSaveResult result) : EntityEventArgs
{
    public readonly NetEntity Target = target;
    public readonly string Path = path;
    public readonly MapEditorSaveResult Result = result;
}

/// Asks the server to open a map for mapping, or a new one if there is no path.
[Serializable, NetSerializable]
public sealed class MapEditorOpenMapEvent(string path) : EntityEventArgs
{
    public readonly string Path = path;
}

/// Asks the server which map files it has.
[Serializable, NetSerializable]
public sealed class MapEditorListFilesEvent : EntityEventArgs;

[Serializable, NetSerializable]
public sealed class MapEditorFilesEvent(string[] maps, string[] grids) : EntityEventArgs
{
    public readonly string[] Maps = maps;
    public readonly string[] Grids = grids;
}

/// Asks the server to add a grid to the map the player is on.
[Serializable, NetSerializable]
public sealed class MapEditorLoadGridEvent(string path, Vector2 offset) : EntityEventArgs
{
    public readonly string Path = path;
    public readonly Vector2 Offset = offset;
}

[Serializable, NetSerializable]
public enum MapEditorSaveResult : byte
{
    Saved,

    /// Saved, but the server's data folder has a file with the same path, which is loaded instead.
    SavedButHidden,
    FileExists,

    /// The file exists, but the server's data folder has another one with the same path, which is loaded instead.
    /// The map being saved probably came from there, and may be older than the file it would replace.
    HiddenFileExists,
    InvalidPath,
    InvalidTarget,
    MapInitialized,

    /// The server isn't running from a repository.
    NoRepository,
    Failed,
}
