using Content.Client._Moffstation.Mapping;
using Robust.Client.UserInterface.Controllers;

// ReSharper disable once CheckNamespace
namespace Content.Client.UserInterface.Systems.EscapeMenu;

public sealed partial class EscapeUIController : IOnStateChanged<MapEditorState>
{
    public void OnStateEntered(MapEditorState state)
    {
        OpenSetup();
    }

    public void OnStateExited(MapEditorState state)
    {
        CloseSetup();
    }
}
