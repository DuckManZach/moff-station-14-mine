using System.IO;
using System.Linq;
using System.Numerics;
using Content.Server.Administration.Managers;
using Content.Shared._Moffstation.Mapping;
using Content.Shared.Administration;
using JetBrains.Annotations;
using Robust.Server.Console;
using Robust.Shared.ContentPack;
using Robust.Shared.EntitySerialization;
using Robust.Shared.EntitySerialization.Systems;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Player;
using Robust.Shared.Utility;

namespace Content.Server._Moffstation.Mapping;

public sealed partial class ServerMapEditorFileSystem : MapEditorFileSystem
{
    private const string ResourcesFolder = "Resources";
    private const string EngineFolder = "RobustToolbox";
    private const string CategoryKey = "category: ";
    private const string MapComponentLine = "- type: Map";

    [Dependency] private IAdminManager _admin = default!;
    [Dependency] private IResourceManager _resources = default!;
    [Dependency] private IServerConsoleHost _console = default!;
    [Dependency] private MapLoaderSystem _loader = default!;
    [Dependency] private SharedMapSystem _map = default!;

    [Dependency] private EntityQuery<MapComponent> _mapQuery;
    [Dependency] private EntityQuery<MapGridComponent> _gridQuery;

    [SubscribeNetworkEvent]
    private void OnSaveRequest(MapEditorSaveRequestEvent args, EntitySessionEventArgs session)
    {
        if (!_admin.HasAdminFlag(session.SenderSession, AdminFlags.Mapping))
            return;

        var result = TryGetEntity(args.Target, out var target)
            ? Save(target.Value, args.Path, args.Overwrite)
            : MapEditorSaveResult.InvalidTarget;
        Log.Info($"{session.SenderSession} tried to save {ToPrettyString(target)} to {args.Path}: {result}");

        RaiseNetworkEvent(new MapEditorSaveResultEvent(args.Target, args.Path, result), session.SenderSession);
    }

    [SubscribeNetworkEvent]
    private void OnOpenMap(MapEditorOpenMapEvent args, EntitySessionEventArgs session)
    {
        // The mapping command checks permissions itself, since it runs as the player.
        var mapId = 1;
        while (_map.MapExists(new MapId(mapId)))
        {
            mapId++;
        }

        var command = string.IsNullOrWhiteSpace(args.Path)
            ? $"mapping {mapId}"
            : $"mapping {mapId} {CommandParsing.EscapeCommand(args.Path.Trim())}";
        _console.ExecuteCommand(session.SenderSession, command);
    }

    [SubscribeNetworkEvent]
    private void OnListFiles(MapEditorListFilesEvent args, EntitySessionEventArgs session)
    {
        if (!_admin.HasAdminFlag(session.SenderSession, AdminFlags.Mapping))
            return;

        var paths = _resources.ContentFindFiles(MapFolder)
            .Concat(FindDataFiles(ResPath.Root))
            .Where(path => path.Extension == MapExtension)
            .Distinct()
            .OrderBy(path => path.CanonPath)
            .ToLookup(GetCategory, path => path.CanonPath);
        RaiseNetworkEvent(new MapEditorFilesEvent(paths[FileCategory.Map].ToArray(), paths[FileCategory.Grid].ToArray()), session.SenderSession);
    }

    [SubscribeNetworkEvent]
    private void OnLoadGrid(MapEditorLoadGridEvent args, EntitySessionEventArgs session)
    {
        if (!_admin.HasAdminFlag(session.SenderSession, AdminFlags.Mapping) ||
            session.SenderSession.AttachedEntity is not { } player ||
            !args.Offset.IsValid())
        {
            return;
        }

        var shell = _console.GetSessionShell(session.SenderSession);
        var mapId = Transform(player).MapID;
        if (mapId == MapId.Nullspace ||
            !ResPath.IsValidPath(args.Path) ||
            LoadGrid(mapId, new ResPath(args.Path), args.Offset) is not { } grid)
        {
            shell.WriteError(Loc.GetString("map-editor-load-grid-failed", ("path", args.Path)));
            return;
        }

        Log.Info($"{session.SenderSession} loaded {args.Path} as {ToPrettyString(grid)} on map {mapId}");
        shell.WriteLine(Loc.GetString("map-editor-load-grid-success", ("path", args.Path)));
    }

    /// Adds a grid from a file to a map, or returns null if that file can't be loaded as one.
    [PublicAPI]
    public EntityUid? LoadGrid(MapId map, ResPath path, Vector2 offset)
    {
        try
        {
            // Keeping the IDs from the file keeps the changes small when it is saved again.
            var options = new DeserializationOptions { StoreYamlUids = true };
            if (!_loader.TryLoadGrid(map, path, out var grid, options, offset))
                return null;

            RememberFile(grid.Value, path.CanonPath);
            return grid.Value;
        }
        catch (Exception e)
        {
            // Broken files, such as ones with merge conflicts in them, throw.
            Log.Error($"Failed to load a grid from {path}:\n{e}");
            return null;
        }
    }

    /// Remembers which file a map or grid belongs to. Files outside the map folder are ignored.
    [PublicAPI]
    public void RememberFile(EntityUid target, string file)
    {
        if (GetMapPath(file) is not { } path)
            return;

        var comp = EnsureComp<MapEditorFileComponent>(target);
        comp.Path = path;
        Dirty(target, comp);
    }

    /// Saves a map or grid into the repository the server runs from.
    [PublicAPI]
    public MapEditorSaveResult Save(EntityUid target, string file, bool overwrite)
    {
        var isMap = _mapQuery.HasComp(target);
        if (!isMap && !_gridQuery.HasComp(target))
            return MapEditorSaveResult.InvalidTarget;

        if (GetMapPath(file) is not { } path)
            return MapEditorSaveResult.InvalidPath;

        if (LifeStage(target) >= EntityLifeStage.MapInitialized)
            return MapEditorSaveResult.MapInitialized;

        if (FindRepository() is not { } repository)
            return MapEditorSaveResult.NoRepository;

        var diskPath = Path.Combine(repository, ResourcesFolder, path.ToRelativeSystemPath());
        var hidden = _resources.UserData.Exists(path);
        if (!overwrite && File.Exists(diskPath))
            return hidden ? MapEditorSaveResult.HiddenFileExists : MapEditorSaveResult.FileExists;

        // Written to memory first, so a map that fails to save doesn't leave half a file behind.
        using var writer = new StringWriter();
        if (!(isMap ? _loader.TrySaveMap(target, writer) : _loader.TrySaveGrid(target, writer)))
            return MapEditorSaveResult.Failed;

        // Swapped in once it is complete, so a full disk or a crash can't ruin the old file.
        var unfinishedPath = $"{diskPath}.tmp";
        try
        {
            Directory.CreateDirectory(Path.Combine(repository, ResourcesFolder, path.Directory.ToRelativeSystemPath()));
            File.WriteAllText(unfinishedPath, writer.ToString());
            File.Move(unfinishedPath, diskPath, true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Log.Error($"Failed to write {ToPrettyString(target)} to {diskPath}:\n{e}");
            return MapEditorSaveResult.Failed;
        }

        Log.Info($"Saved {ToPrettyString(target)} to {diskPath}");
        RememberFile(target, file);
        return hidden ? MapEditorSaveResult.SavedButHidden : MapEditorSaveResult.Saved;
    }

    /// Whether a file holds a map or a grid, reading no more of it than needed.
    private FileCategory GetCategory(ResPath path)
    {
        // Files in the data folder are loaded instead of the game's own.
        using var reader = _resources.UserData.Exists(path)
            ? _resources.UserData.OpenText(path)
            : _resources.ContentFileReadText(path);

        while (reader.ReadLine() is { } line)
        {
            line = line.Trim();
            if (line.StartsWith(CategoryKey))
                return Enum.TryParse<FileCategory>(line[CategoryKey.Length..], out var category) ? category : FileCategory.Unknown;

            // Older files don't say what they are, but only maps have a map entity.
            if (line == MapComponentLine)
                return FileCategory.Map;
        }

        return FileCategory.Grid;
    }

    /// Everything in the server's data folder, which is where autosaves and savemap put maps.
    private IEnumerable<ResPath> FindDataFiles(ResPath folder)
    {
        foreach (var entry in _resources.UserData.DirectoryEntries(folder))
        {
            var path = folder / entry;
            if (!_resources.UserData.IsDir(path))
            {
                yield return path;
                continue;
            }

            foreach (var file in FindDataFiles(path))
            {
                yield return file;
            }
        }
    }

    /// The folder of the repository the server was built in, or null if it was installed some other way.
    private static string? FindRepository()
    {
        for (var folder = new DirectoryInfo(AppContext.BaseDirectory); folder != null; folder = folder.Parent)
        {
            if (Directory.Exists(Path.Combine(folder.FullName, ResourcesFolder)) &&
                Directory.Exists(Path.Combine(folder.FullName, EngineFolder)))
            {
                return folder.FullName;
            }
        }

        return null;
    }
}
