using Content.Client._Moffstation.Mapping;
using Robust.Client.UserInterface.Controllers;

// ReSharper disable once CheckNamespace
namespace Content.Client.Verbs.UI;

public sealed partial class VerbMenuUIController : IOnStateChanged<MapEditorState>
{
    public void OnStateEntered(MapEditorState state)
    {
        _context.OnContextKeyEvent += OnKeyBindDown;
        _context.OnContextClosed += Close;
        _verbSystem.OnVerbsResponse += HandleVerbsResponse;
    }

    public void OnStateExited(MapEditorState state)
    {
        _context.OnContextKeyEvent -= OnKeyBindDown;
        _context.OnContextClosed -= Close;
        if (_verbSystem != null)
            _verbSystem.OnVerbsResponse -= HandleVerbsResponse;

        Close();
    }
}
