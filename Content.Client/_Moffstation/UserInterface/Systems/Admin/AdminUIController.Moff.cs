using Content.Client._Moffstation.Mapping;
using Robust.Client.UserInterface.Controllers;

// ReSharper disable once CheckNamespace
namespace Content.Client.UserInterface.Systems.Admin;

public sealed partial class AdminUIController : IOnStateEntered<MapEditorState>
{
    public void OnStateEntered(MapEditorState state)
    {
        EnsureWindow();
        AdminStatusUpdated();
    }
}
