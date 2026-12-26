using Content.Client._Moffstation.Mapping;
using Robust.Client.UserInterface.Controllers;

// ReSharper disable once CheckNamespace
namespace Content.Client.UserInterface.Systems.Guidebook;

public sealed partial class GuidebookUIController : IOnStateChanged<MapEditorState>
{
    public void OnStateEntered(MapEditorState state)
    {
        HandleStateEntered(state);
    }

    public void OnStateExited(MapEditorState state)
    {
        HandleStateExited();
    }
}
