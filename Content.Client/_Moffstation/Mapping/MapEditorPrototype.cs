using Content.Shared.Decals;
using Content.Shared.Maps;
using Robust.Shared.Prototypes;

namespace Content.Client._Moffstation.Mapping;

/// Used to represent a button's data in the mapping editor.
public sealed class MapEditorPrototype
{
    /// The prototype instance, if any.
    /// Can be one of EntityPrototype, ContentTileDefinition or DecalPrototype
    /// If null, this only groups others: a top-level button or an abstract parent
    public readonly IPrototype? Prototype;

    /// The text to display on the UI for this button.
    public readonly string Name;

    /// Whether the prototype is in the “Favorites” list.
    public bool Favorite;

    /// Which other prototypes (buttons) this one is nested inside of.
    public List<MapEditorPrototype>? Parents;

    /// Which other prototypes (buttons) are nested inside this one.
    public List<MapEditorPrototype>? Children;

    public MapEditorPrototype(IPrototype? prototype, string name)
    {
        Prototype = prototype;
        Name = name;
    }
}
