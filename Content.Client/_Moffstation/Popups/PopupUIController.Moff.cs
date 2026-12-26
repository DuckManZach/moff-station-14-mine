using Content.Client._Moffstation.Mapping;
using Robust.Client.UserInterface.Controllers;

// ReSharper disable once CheckNamespace
namespace Content.Client.Popups;

public sealed partial class PopupUIController : IOnStateChanged<MapEditorState>
{
    public void OnStateEntered(MapEditorState state)
    {
        AddPopupControl();
    }

    public void OnStateExited(MapEditorState state)
    {
        RemovePopupControl();
    }
}
