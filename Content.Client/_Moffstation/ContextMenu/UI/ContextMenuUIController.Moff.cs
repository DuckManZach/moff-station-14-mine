using Content.Client._Moffstation.Mapping;
using Robust.Client.UserInterface.Controllers;

// ReSharper disable once CheckNamespace
namespace Content.Client.ContextMenu.UI;

public sealed partial class ContextMenuUIController : IOnStateChanged<MapEditorState>
{
    public void OnStateEntered(MapEditorState state)
    {
        Setup();
    }

    public void OnStateExited(MapEditorState state)
    {
        Shutdown();
    }
}
