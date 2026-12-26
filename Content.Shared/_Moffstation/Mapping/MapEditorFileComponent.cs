using Robust.Shared.GameStates;
using Robust.Shared.Utility;

namespace Content.Shared._Moffstation.Mapping;

/// The file a map or grid was loaded from or last saved to, so the map editor can offer it when saving.
[RegisterComponent]
[NetworkedComponent]
[AutoGenerateComponentState]
[UnsavedComponent]
[Access(typeof(MapEditorFileSystem))]
public sealed partial class MapEditorFileComponent : Component
{
    [DataField]
    [AutoNetworkedField]
    public ResPath Path;
}
