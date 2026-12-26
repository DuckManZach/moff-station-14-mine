using Content.Shared.Administration;
using Content.Shared.Input;
using Robust.Client.Input;
using Robust.Client.Placement;
using Robust.Shared.Input;
using static Robust.Client.UserInterface.Controls.BaseButton;

namespace Content.Client._Moffstation.Mapping;

public sealed partial class MapEditorState
{
    private void StartHotkeys()
    {
        var hotkeys = Screen.Hotkeys;
        hotkeys.Pick.OnPressed += OnPickHotkey;
        hotkeys.Rotate.OnPressed += OnRotateHotkey;
        hotkeys.Flip.OnPressed += OnFlipHotkey;
        hotkeys.Cancel.OnPressed += OnCancelHotkey;
        hotkeys.Delete.OnPressed += OnDeleteHotkey;
        hotkeys.Select.OnPressed += OnSelectHotkey;
        hotkeys.Place.OnPressed += OnPlaceHotkey;
        hotkeys.Rooms.OnPressed += OnRoomsHotkey;
        hotkeys.Save.OnPressed += OnSaveHotkey;
    }

    private void StopHotkeys()
    {
        var hotkeys = Screen.Hotkeys;
        hotkeys.Pick.OnPressed -= OnPickHotkey;
        hotkeys.Rotate.OnPressed -= OnRotateHotkey;
        hotkeys.Flip.OnPressed -= OnFlipHotkey;
        hotkeys.Cancel.OnPressed -= OnCancelHotkey;
        hotkeys.Delete.OnPressed -= OnDeleteHotkey;
        hotkeys.Select.OnPressed -= OnSelectHotkey;
        hotkeys.Place.OnPressed -= OnPlaceHotkey;
        hotkeys.Rooms.OnPressed -= OnRoomsHotkey;
        hotkeys.Save.OnPressed -= OnSaveHotkey;
    }

    private void OnPickHotkey(ButtonEventArgs args)
    {
        if (Screen.Pick.Pressed)
            DisablePick();
        else
            EnablePick();
    }

    private void OnRotateHotkey(ButtonEventArgs args)
    {
        if (_decal.GetActiveDecal().Decal != null)
            Screen.ChangeDecalRotation(DecalRotation);
        else if (_placement.IsActive && !_placement.Eraser)
            _placement.Rotate();
    }

    private void OnFlipHotkey(ButtonEventArgs args)
    {
        if (CanFlip())
            _placement.Mirrored = !_placement.Mirrored;
    }

    private void OnCancelHotkey(ButtonEventArgs args)
    {
        CancelSelectionOrTool();
    }

    private void OnDeleteHotkey(ButtonEventArgs args)
    {
        ToggleEntityEraser();
    }

    private void OnSelectHotkey(ButtonEventArgs args)
    {
        ToggleSelect();
    }

    private void OnPlaceHotkey(ButtonEventArgs args)
    {
        _selection.PlaceSelection();
    }

    private void OnRoomsHotkey(ButtonEventArgs args)
    {
        SetShowRooms(!_showRooms);
    }

    private void OnSaveHotkey(ButtonEventArgs args)
    {
        OpenSaveWindow();
    }

    private void UpdateHotkeyNames()
    {
        var hotkeys = Screen.Hotkeys;
        hotkeys.Pick.Key = _input.GetKeyFunctionButtonString(ContentKeyFunctions.EditorCopyObject);
        hotkeys.Line.Key = _input.GetKeyFunctionButtonString(EngineKeyFunctions.EditorLinePlace);
        hotkeys.Group.Key = _input.GetKeyFunctionButtonString(EngineKeyFunctions.EditorGridPlace);
        hotkeys.Rotate.Key = _input.GetKeyFunctionButtonString(EngineKeyFunctions.EditorRotateObject);
        hotkeys.Flip.Key = _input.GetKeyFunctionButtonString(ContentKeyFunctions.EditorFlipObject);
        hotkeys.Cancel.Key = _input.GetKeyFunctionButtonString(ContentKeyFunctions.MappingUnselect);
        hotkeys.Delete.Key = _input.GetKeyFunctionButtonString(ContentKeyFunctions.MappingEnableDelete);
        hotkeys.Select.Key = _input.GetKeyFunctionButtonString(ContentKeyFunctions.MappingSelect);
        hotkeys.Place.Key = _input.GetKeyFunctionButtonString(ContentKeyFunctions.MappingPlaceSelection);
        hotkeys.Rooms.Key = _input.GetKeyFunctionButtonString(ContentKeyFunctions.MappingShowRooms);
        hotkeys.Save.Key = _input.GetKeyFunctionButtonString(ContentKeyFunctions.SaveMap);
    }

    private void UpdateHotkeys()
    {
        var hotkeys = Screen.Hotkeys;
        var erasing = _placement.Eraser;
        var mode = erasing ? null : _placement.CurrentMode;
        var placingDecal = _decal.GetActiveDecal().Decal != null;
        var placing = _placement.IsActive && !erasing;

        hotkeys.Pick.SetState(true, false, Screen.Pick.Pressed);
        hotkeys.Line.SetState(
            mode is { HasLineMode: true },
            IsModifierHeld(EngineKeyFunctions.EditorLinePlace),
            _placement.PlacementType == PlacementSystem.PlacementTypes.Line);
        hotkeys.Group.SetState(
            erasing || mode is { HasGridMode: true },
            IsModifierHeld(EngineKeyFunctions.EditorGridPlace),
            _placement.PlacementType == PlacementSystem.PlacementTypes.Grid || _placement.EraserRect != null);
        hotkeys.Rotate.SetState(placing || placingDecal, false, false);
        hotkeys.Flip.SetState(
            CanFlip(),
            IsModifierHeld(ContentKeyFunctions.EditorFlipObject),
            CanFlip() && _placement.Mirrored);
        hotkeys.Cancel.SetState(_placement.IsActive || placingDecal || Meta.State != CursorState.None, false, false);
        hotkeys.Delete.SetState(true, false, erasing);
        hotkeys.Select.SetState(_admin.HasFlag(AdminFlags.Mapping), false, Meta.State == CursorState.Select);
        hotkeys.Place.SetState(_selection.CanPlaceSelection(), false, false);
        hotkeys.Rooms.SetState(_admin.HasFlag(AdminFlags.Mapping), false, _showRooms);
        hotkeys.Save.SetState(true, IsModifierHeld(ContentKeyFunctions.SaveMap), false);
    }

    private bool IsModifierHeld(BoundKeyFunction function)
    {
        return _input.TryGetKeyBinding(function, out var binding) &&
               binding.Mod1 != Keyboard.Key.Unknown &&
               _input.IsKeyDown(binding.Mod1);
    }
}
