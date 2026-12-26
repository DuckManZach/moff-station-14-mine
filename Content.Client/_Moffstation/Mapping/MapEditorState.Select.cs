using Content.Client._ES.Mapping;
using Content.Shared.Administration;
using Robust.Client.GameObjects;
using Robust.Shared.Input.Binding;
using Robust.Shared.Player;

namespace Content.Client._Moffstation.Mapping;

public sealed partial class MapEditorState
{
    private const string EditorInputContext = "editor";

    private ESSelectionSystem _selection = default!;
    private InputSystem _inputSystem = default!;
    private InputCmdHandler? _escapeCommand;

    private void ToggleSelect()
    {
        if (Meta.State == CursorState.Select)
            StopSelecting();
        else
            StartSelecting();
    }

    private void StartSelecting()
    {
        if (!_admin.HasFlag(AdminFlags.Mapping))
            return;

        Deselect();
        _placement.Clear();
        Screen.UnPressActionsExcept(null);

        Meta.State = CursorState.Select;
        _selection.SetSelecting(true);
        _input.Contexts.SetActiveContext(EditorInputContext);
    }

    /// Has to run before another tool starts, which may need the input context for itself.
    private void StopSelecting()
    {
        if (Meta.State != CursorState.Select)
            return;

        Meta.State = CursorState.None;
        _selection.SetSelecting(false);
        _inputSystem.SetEntityContextActive();
    }

    /// Drops the selection first if there is one, and only then stops the tool.
    private bool CancelSelectionOrTool()
    {
        return Meta.State == CursorState.Select && _selection.CancelSelection() || CancelTool();
    }

    private void HandleEscape(ICommonSession? session)
    {
        if (!_selection.CancelMove())
            _escapeCommand?.Enabled(session);
    }

    private bool HandlePlaceSelection(in PointerInputCmdHandler.PointerInputCmdArgs args)
    {
        return _selection.PlaceSelection();
    }

    private bool HandleToggleSelect(in PointerInputCmdHandler.PointerInputCmdArgs args)
    {
        ToggleSelect();
        return true;
    }
}
