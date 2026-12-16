using Content.Shared.Damage;
using Robust.Shared.GameStates;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Shared._Friedmed.Wounds;

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState, AutoGenerateComponentPause]
public sealed partial class WoundRegenerationComponent : Component
{
    /// <summary>
    /// Damage to attempt to heal every interval
    /// </summary>
    [DataField(required: true)]
    public DamageSpecifier Damage;

    /// Healing rate multipliers, keyed by how far a wound's tend quality is above the quality it needs; the highest key reached wins
    [DataField(required: true)]
    public SortedDictionary<float, float> HealingBands = new();

    /// Worsening rate of a wound below the lowest band with no tend; a better tend worsens it proportionally slower
    [DataField(required: true)]
    public float WorsenMultiplier;

    [DataField]
    public TimeSpan UpdateInterval = TimeSpan.FromSeconds(1);

    [DataField, AutoNetworkedField]
    public float UpdateIntervalMultiplier = 1f;

    [ViewVariables]
    public TimeSpan AdjustedUpdateInterval => UpdateInterval * UpdateIntervalMultiplier;

    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    [AutoNetworkedField]
    public TimeSpan? LastUpdate;
}
