using Content.Shared.DoAfter;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared._Friedmed.Surgery;

/// A procedure in progress on this body part.
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
[Access(typeof(SurgerySystem))]
public sealed partial class ActiveSurgeryComponent : Component
{
    [DataField(required: true), AutoNetworkedField]
    public ProtoId<SurgeryProcedurePrototype> Procedure;

    /// The wound a treatment tends
    [DataField, AutoNetworkedField]
    public EntityUid? Wound;

    /// Units each step still needs, by step index
    [DataField, AutoNetworkedField]
    public List<int> Remaining = new();

    /// Steps done while an earlier step wasn't
    [DataField, AutoNetworkedField]
    public int Skips;

    [DataField, AutoNetworkedField]
    public float ItemQualityTotal;

    [DataField, AutoNetworkedField]
    public int ItemsUsed;

    /// Sum of the surgeon's stat over each step done
    [DataField, AutoNetworkedField]
    public float StatTotal;

    [DataField, AutoNetworkedField]
    public int StepsDone;
}

[Serializable, NetSerializable]
public sealed partial class SurgeryStepDoAfterEvent : DoAfterEvent
{
    [DataField]
    public NetEntity Part;

    /// The procedure the step belongs to, so a step from a cancelled one doesn't land on the next
    [DataField]
    public ProtoId<SurgeryProcedurePrototype> Procedure;

    [DataField]
    public int Step;

    private SurgeryStepDoAfterEvent()
    {
    }

    public SurgeryStepDoAfterEvent(NetEntity part, ProtoId<SurgeryProcedurePrototype> procedure, int step)
    {
        Part = part;
        Procedure = procedure;
        Step = step;
    }

    public override DoAfterEvent Clone() => this;
}
