namespace Content.Client.Lobby.UI;

/// <summary>
/// A character only records <i>whether</i> it will take a job. The priority applied to that job is
/// player-global and lives in the job priority editor, so the job cards are a plain on/off toggle.
/// </summary>
public sealed partial class HumanoidProfileEditor
{
    /// <summary>
    /// Superseded by the player-global priority editor, which has a Passenger priority of its own.
    /// Kept visible-false rather than removed so the setting and its DB column still load.
    /// </summary>
    private void HideMoffPreferenceUnavailable()
    {
        RolesEditor.PreferenceUnavailablePanel.Visible = false;
    }
}
