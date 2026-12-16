using Content.Shared._Friedmed.Stats;
using Content.Shared._Friedmed.Wounds;
using Content.Shared.Body;
using Content.Shared.Damage;
using Content.Shared.Damage.Prototypes;
using Content.Shared.FixedPoint;
using Content.Shared.Stacks;
using Content.Shared.Tools;
using Content.Shared.Whitelist;
using Robust.Shared.Prototypes;

namespace Content.Shared._Friedmed.Surgery;

/// A surgical procedure on one body part: a checklist of steps that can be done in any order, with a penalty for skipping ahead.
[Prototype]
public sealed partial class SurgeryProcedurePrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    [DataField(required: true)]
    public LocId Name;

    /// Set on wound treatments, which tend one wound with this tier when done
    [DataField]
    public TendTier? Tier;

    /// A treatment is offered on wounds whose main damage type is one of these
    [DataField]
    public HashSet<ProtoId<DamageTypePrototype>> DamageTypes = new();

    /// The damage type a specialized treatment is made for; its other damage types take the wrong-type penalty
    [DataField]
    public ProtoId<DamageTypePrototype>? DamageType;

    /// A treatment is offered on these wounds whatever their damage
    [DataField]
    public HashSet<EntProtoId> Wounds = new();

    /// The kind of body part this is done on, any when null
    [DataField]
    public ProtoId<OrganCategoryPrototype>? PartCategory;

    /// Wounds the part needs for this to be offered
    [DataField]
    public HashSet<EntProtoId> RequiresWounds = new();

    /// Wounds taken off the part when this is done
    [DataField]
    public HashSet<EntProtoId> RemovesWounds = new();

    [DataField]
    public float BaseQuality;

    /// Weight of the average quality of the tools and consumables used
    [DataField]
    public float ItemWeight = 0.4f;

    /// Weight of the surgeons' average stat
    [DataField]
    public float StatWeight = 0.4f;

    [DataField]
    public ProtoId<BodyStatPrototype> QualityStat = BodyStatSystem.Manipulation;

    /// Taken off for each step done while an earlier one wasn't
    [DataField]
    public float SkipPenalty = 0.1f;

    [DataField]
    public float WrongTypePenalty = 0.4f;

    /// How long a treatment's tend keeps tends of a lower tier from replacing it
    [DataField]
    public TimeSpan BlockLowerFor;

    /// Finishing below this quality gives the part the failure wound
    [DataField]
    public float? FailureThreshold;

    [DataField]
    public SurgeryWound? FailureWound;

    [DataField(required: true)]
    public List<SurgeryStep> Steps = new();
}

/// One checklist entry. It needs exactly one of a tool, a consumable or an item to insert.
[DataDefinition]
public sealed partial class SurgeryStep
{
    [DataField]
    public ProtoId<ToolQualityPrototype>? Tool;

    /// Stack used up by the step
    [DataField]
    public ProtoId<StackPrototype>? Consumable;

    /// For a treatment, one unit of the consumable per this much damage on the wound, instead of the amount
    [DataField]
    public FixedPoint2? DamagePerUnit;

    [DataField]
    public int Amount = 1;

    /// An item put into the patient's cavity
    [DataField]
    public EntityWhitelist? Insert;

    [DataField]
    public EntityWhitelist? InsertBlacklist;

    /// Takes everything out of the patient's cavity, triggering it first
    [DataField]
    public bool IsCavityRemoval;

    [DataField]
    public TimeSpan Delay = TimeSpan.FromSeconds(1);

    /// Wound the part gets when the step is done
    [DataField]
    public SurgeryWound? Wound;

    /// The step counts as done while its wound is on the part, so procedures can share it
    [DataField]
    public bool IsSetup;
}

[DataDefinition]
public sealed partial class SurgeryWound
{
    [DataField(required: true)]
    public EntProtoId Id;

    [DataField]
    public DamageSpecifier? Damage;
}
