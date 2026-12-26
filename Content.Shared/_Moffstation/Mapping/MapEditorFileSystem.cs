using System.Linq;
using JetBrains.Annotations;
using Robust.Shared.Utility;

namespace Content.Shared._Moffstation.Mapping;

/// Saves and loads maps for the map editor.
public abstract partial class MapEditorFileSystem : EntitySystem
{
    public static readonly ResPath MapFolder = new("/Maps");

    protected const string MapExtension = "yml";

    /// The path of a map file as the game sees it, or null if it isn't one that maps can be saved to.
    [PublicAPI]
    public static ResPath? GetMapPath(string text)
    {
        if (text.Any(character => !char.IsAsciiLetterOrDigit(character) && !"/._- ".Contains(character)))
            return null;

        var path = new ResPath(text.Trim()).ToRootedPath();
        if (!path.CanonPath.StartsWith($"{MapFolder}/") ||
            path != path.Clean() ||
            path.Extension != MapExtension)
        {
            return null;
        }

        return path;
    }
}
