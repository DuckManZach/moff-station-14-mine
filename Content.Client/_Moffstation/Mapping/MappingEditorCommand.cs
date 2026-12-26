using Content.Client.Gameplay;
using Content.Shared._Moffstation.CCVar;
using Robust.Client.State;
using Robust.Shared.Configuration;
using Robust.Shared.Console;

namespace Content.Client._Moffstation.Mapping;

/// Switches between the map editor and the normal game screen.
public sealed partial class MappingEditorCommand : LocalizedCommands
{
    public const string CommandName = "mappingeditor";

    /// Sent by the mapping command: only opens the editor, and only if the player wants that.
    private const string AutoArgument = "auto";

    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IStateManager _state = default!;

    public override string Command => CommandName;

    public override void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        var auto = args is [AutoArgument];
        if (args.Length != 0 && !auto)
        {
            shell.WriteError(Loc.GetString("shell-wrong-arguments-number"));
            return;
        }

        if (auto && !_cfg.GetCVar(MoffCCVars.MappingEditorAutoOpen))
            return;

        // Replays have their own kinds of GameplayState, which leaving the editor couldn't go back to.
        if (_state.CurrentState.GetType() == typeof(GameplayState))
            _state.RequestStateChange<MapEditorState>();
        else if (auto)
            return;
        else if (_state.CurrentState is MapEditorState)
            _state.RequestStateChange<GameplayState>();
        else
            shell.WriteError(Loc.GetString("cmd-mappingeditor-not-in-game"));
    }
}
