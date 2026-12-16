using Robust.Shared.GameStates;

namespace Content.Shared._Friedmed.Surgery;

/// Can have surgery procedures done on its body parts.
[RegisterComponent, NetworkedComponent]
[Access(typeof(SurgerySystem))]
public sealed partial class SurgeryPatientComponent : Component
{
    [DataField]
    public string CavityContainer = "cavity_slot";
}
