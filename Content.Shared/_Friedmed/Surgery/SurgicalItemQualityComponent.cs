using Robust.Shared.GameStates;

namespace Content.Shared._Friedmed.Surgery;

/// How good a surgical tool or consumable is, for the quality of procedures it's used in. Items without it count as 1.
[RegisterComponent, NetworkedComponent]
[Access(typeof(SurgerySystem))]
public sealed partial class SurgicalItemQualityComponent : Component
{
    [DataField]
    public float Quality = 1f;
}
