using Content.Client.Humanoid;

// ReSharper disable once CheckNamespace
namespace Content.Client.Lobby.UI;

public sealed partial class HumanoidProfileEditor
{
    /// Moves the body and eye color controls out of their hidden holder into the Appearance nav.
    private void InitializeAppearanceNav()
    {
        BodyPage.Orphan();
        EyeColorPage.Orphan();
        Markings.AddFixedPage(MarkingPicker.MoffBodyCategory, "moff-appearance-page-body", BodyPage);
        Markings.AddFixedPage(MarkingPicker.MoffEyesCategory, "moff-appearance-page-eye-color", EyeColorPage);
    }
}
