namespace Content.Server._Moffstation.Mapping.Checklist;

/// The things on this grid's checklist that a mapper checked by hand. Not saved with the map.
[RegisterComponent]
[UnsavedComponent]
[Access(typeof(ServerMapEditorChecklistSystem))]
public sealed partial class MapEditorTasksComponent : Component
{
    [DataField]
    public HashSet<string> Done = new();
}
