using Content.Client._Moffstation.Mapping;
using Robust.Client.UserInterface.Controllers;
using Robust.Shared.Input.Binding;

// ReSharper disable once CheckNamespace
namespace Content.Client.ContextMenu.UI;

public sealed partial class EntityMenuUIController : IOnStateChanged<MapEditorState>
{
    public void OnStateEntered(MapEditorState state)
    {
        SetupMenu();
        CommandBinds.Unregister<EntityMenuUIController>(); // The editor opens this menu itself.
    }

    public void OnStateExited(MapEditorState state)
    {
        ShutdownMenu();
    }
}
