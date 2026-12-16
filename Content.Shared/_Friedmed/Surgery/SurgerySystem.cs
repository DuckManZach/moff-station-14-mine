using System.Linq;
using Content.Shared._Friedmed.Stats;
using Content.Shared._Friedmed.Wounds;
using Content.Shared._Moffstation.Extensions;
using Content.Shared.Body;
using Content.Shared.DoAfter;
using Content.Shared.Examine;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Popups;
using Content.Shared.Stacks;
using Content.Shared.StatusEffectNew;
using Content.Shared.Tools.Systems;
using Content.Shared.Trigger.Systems;
using Content.Shared.Verbs;
using Content.Shared.Whitelist;
using JetBrains.Annotations;
using Robust.Shared.Containers;

namespace Content.Shared._Friedmed.Surgery;

public sealed partial class SurgerySystem : EntitySystem
{
    [Dependency] private BodyStatSystem _bodyStat = default!;
    [Dependency] private BodySystem _body = default!;
    [Dependency] private EntityWhitelistSystem _whitelist = default!;
    [Dependency] private SharedContainerSystem _container = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedStackSystem _stack = default!;
    [Dependency] private SharedToolSystem _tool = default!;
    [Dependency] private StatusEffectsSystem _statusEffects = default!;
    [Dependency] private TriggerSystem _trigger = default!;
    [Dependency] private WoundableSystem _woundable = default!;

    [Dependency] private EntityQuery<ActiveSurgeryComponent> _activeQuery;
    [Dependency] private EntityQuery<StackComponent> _stackQuery;
    [Dependency] private EntityQuery<SurgeryPatientComponent> _patientQuery;
    [Dependency] private EntityQuery<OrganComponent> _organQuery;
    [Dependency] private EntityQuery<RecoveringWoundComponent> _recoveringQuery;
    [Dependency] private EntityQuery<SurgicalItemQualityComponent> _itemQualityQuery;
    [Dependency] private EntityQuery<TendableWoundComponent> _tendableQuery;
    [Dependency] private EntityQuery<WoundComponent> _woundQuery;
    [Dependency] private EntityQuery<WoundableComponent> _woundableQuery;

    private static readonly VerbCategory SurgeryCategory = new("verb-categories-surgery", null);

    /// The part's Surgery verbs, reached by right-clicking it on the health doll.
    [SubscribeLocalEvent]
    private void OnGetVerbs(Entity<WoundableComponent> ent, ref GetVerbsEvent<Verb> args)
    {
        if (!args.CanAccess ||
            !args.CanInteract ||
            !_organQuery.TryComp(ent, out var organ) ||
            !_patientQuery.HasComp(organ.Body))
        {
            return;
        }

        var user = args.User;
        if (_activeQuery.TryComp(ent, out var active))
        {
            if (!ProtoMan.Resolve(active.Procedure, out var activeProcedure))
                return;

            args.Verbs.Add(new Verb
            {
                Text = Loc.GetString("surgery-verb-cancel", ("procedure", Loc.GetString(activeProcedure.Name))),
                Category = SurgeryCategory,
                Act = () => CancelProcedure((ent, active), user),
            });
            return;
        }

        foreach (var procedure in ProtoMan.EnumeratePrototypes<SurgeryProcedurePrototype>())
        {
            if (procedure.PartCategory is { } category && organ.Category != category)
                continue;

            if (procedure.RequiresWounds.Any(wound => !_statusEffects.HasStatusEffect(ent, wound)))
                continue;

            if (procedure.Tier is not { } tier)
            {
                args.Verbs.Add(new Verb
                {
                    Text = Loc.GetString("surgery-verb-start", ("procedure", Loc.GetString(procedure.Name))),
                    Category = SurgeryCategory,
                    Act = () => StartProcedure(ent.AsNullable(), procedure, null, user),
                });
                continue;
            }

            foreach (var wound in _woundable.GetTendableWounds(ent))
            {
                if (!Treats(procedure, wound) || !_woundable.CanTend(wound, tier))
                    continue;

                args.Verbs.Add(new Verb
                {
                    Text = Loc.GetString("surgery-verb-treat",
                        ("procedure", Loc.GetString(procedure.Name)),
                        ("wound", wound.Owner)),
                    Category = SurgeryCategory,
                    Act = () => StartProcedure(ent.AsNullable(), procedure, wound.Owner, user),
                });
            }
        }
    }

    /// Using an item on a part through the health doll.
    [SubscribeLocalEvent]
    private void OnPartInteractUsing(Entity<ActiveSurgeryComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled ||
            _organQuery.CompOrNull(ent)?.Body is not { } body ||
            !_patientQuery.TryComp(body, out var patient) ||
            GetStepFor(ent, args.Used) is not { } step)
        {
            return;
        }

        args.Handled = TryStartStep((body, patient), ent, step, args.Used, args.User);
    }

    [SubscribeLocalEvent]
    private void OnStepDoAfter(Entity<SurgeryPatientComponent> ent, ref SurgeryStepDoAfterEvent args)
    {
        if (args.Handled || args.Cancelled || args.Used is not { } used)
            return;

        args.Handled = true;

        var part = GetEntity(args.Part);
        if (!_activeQuery.TryComp(part, out var active) ||
            active.Procedure != args.Procedure ||
            !ProtoMan.Resolve(active.Procedure, out var procedure) ||
            args.Step >= procedure.Steps.Count ||
            IsStepDone((part, active), procedure, args.Step))
        {
            return;
        }

        if (procedure.Tier is { } tier)
        {
            if (active.Wound is not { } wound || !_tendableQuery.TryComp(wound, out var tendable))
            {
                _popup.PopupEntity(Loc.GetString("surgery-wound-gone"), ent, args.User);
                RemComp(part, active);
                return;
            }

            if (!_woundable.CanTend((wound, tendable), tier))
            {
                _popup.PopupEntity(Loc.GetString("surgery-wound-blocked"), ent, args.User);
                RemComp(part, active);
                return;
            }
        }

        var step = procedure.Steps[args.Step];
        if (step.Insert != null && (GetCavity(ent) is not { } cavity || !_container.Insert(used, cavity)))
            return;

        for (var i = 0; i < args.Step; i++)
        {
            if (IsStepDone((part, active), procedure, i))
                continue;

            active.Skips++;
            break;
        }

        var units = step.Consumable != null ? Math.Min(_stack.GetCount(used), active.Remaining[args.Step]) : 1;
        active.Remaining[args.Step] -= units;
        active.ItemQualityTotal += (_itemQualityQuery.CompOrNull(used)?.Quality ?? 1f) * units;
        active.ItemsUsed += units;
        active.StatTotal += _bodyStat.GetStat(args.User, procedure.QualityStat);
        active.StepsDone++;

        if (step.Consumable != null)
            _stack.ReduceCount(used, units);
        else if (step.IsCavityRemoval && GetCavity(ent) is { } cavityToEmpty)
            EmptyCavity(cavityToEmpty, args.User);

        if (step.Wound is { } stepWound && _woundableQuery.TryComp(part, out var woundable))
            _woundable.TryWound((part, woundable), stepWound.Id, stepWound.Damage, unique: step.IsSetup);

        Dirty(part, active);

        if (Enumerable.Range(0, procedure.Steps.Count).All(i => IsStepDone((part, active), procedure, i)))
            CompleteProcedure(ent, (part, active), procedure, args.User);
    }

    [SubscribeLocalEvent]
    private void OnPatientExamined(Entity<SurgeryPatientComponent> ent, ref ExaminedEvent args)
    {
        if (!args.IsInDetailsRange)
            return;

        using (args.PushGroup(nameof(SurgeryPatientComponent)))
        {
            foreach (var organ in _body.EnumerateOrgans(ent.Owner, _activeQuery))
            {
                args.PushMarkup(GetChecklist((organ.Owner, organ.Comp2)));
            }
        }
    }

    /// Examining a part through the health doll.
    [SubscribeLocalEvent]
    private void OnPartExamined(Entity<ActiveSurgeryComponent> ent, ref ExaminedEvent args)
    {
        if (!args.IsInDetailsRange)
            return;

        args.PushMarkup(GetChecklist(ent));
    }

    /// Starts a procedure on a part, for a treatment on the given wound.
    [PublicAPI]
    public void StartProcedure(Entity<WoundableComponent?> part,
        SurgeryProcedurePrototype procedure,
        EntityUid? wound,
        EntityUid user)
    {
        if (!Resolve(part, ref part.Comp, false) || _activeQuery.HasComp(part))
            return;

        var woundDamage = wound is { } target ? _woundQuery.CompOrNull(target)?.Damage.GetTotal() : null;

        var active = EnsureComp<ActiveSurgeryComponent>(part);
        active.Procedure = procedure.ID;
        active.Wound = wound;
        active.Remaining = procedure.Steps
            .Select(step => step.DamagePerUnit is { } perUnit && woundDamage is { } damage && perUnit > 0
                ? Math.Max(1, (int) Math.Ceiling((damage / perUnit).Double()))
                : step.Amount)
            .ToList();
        Dirty(part, active);

        _popup.PopupEntity(Loc.GetString("surgery-procedure-started", ("procedure", Loc.GetString(procedure.Name)), ("part", part)),
            user,
            user);
    }

    [PublicAPI]
    public void CancelProcedure(Entity<ActiveSurgeryComponent?> part, EntityUid user)
    {
        if (!Resolve(part, ref part.Comp, false))
            return;

        if (ProtoMan.Resolve(part.Comp.Procedure, out var procedure))
        {
            _popup.PopupEntity(Loc.GetString("surgery-procedure-cancelled", ("procedure", Loc.GetString(procedure.Name)), ("part", part)),
                user,
                user);
        }

        RemComp(part, part.Comp);
    }

    private void CompleteProcedure(Entity<SurgeryPatientComponent> patient,
        Entity<ActiveSurgeryComponent> part,
        SurgeryProcedurePrototype procedure,
        EntityUid user)
    {
        var quality = GetQuality(part, procedure);

        if (procedure.Tier is { } tier &&
            part.Comp.Wound is { } woundUid &&
            _tendableQuery.TryComp(woundUid, out var tendable) &&
            _woundable.CanTend((woundUid, tendable), tier))
        {
            _woundable.TendWound((woundUid, tendable), quality, tier, procedure.BlockLowerFor);
        }

        foreach (var wound in procedure.RemovesWounds)
        {
            _statusEffects.TryRemoveStatusEffect(part, wound);
        }

        if (quality < procedure.FailureThreshold &&
            procedure.FailureWound is { } failure &&
            _woundableQuery.TryComp(part, out var woundable))
        {
            _woundable.TryWound((part, woundable), failure.Id, failure.Damage);
            _popup.PopupEntity(Loc.GetString("surgery-procedure-failed", ("procedure", Loc.GetString(procedure.Name))), patient, user, PopupType.MediumCaution);
        }
        else
        {
            _popup.PopupEntity(Loc.GetString("surgery-procedure-done", ("procedure", Loc.GetString(procedure.Name))), patient, user);
        }

        RemComp(part, part.Comp);
    }

    private float GetQuality(Entity<ActiveSurgeryComponent> ent, SurgeryProcedurePrototype procedure)
    {
        var items = ent.Comp.ItemsUsed > 0 ? ent.Comp.ItemQualityTotal / ent.Comp.ItemsUsed : 1f;
        var stat = ent.Comp.StepsDone > 0 ? ent.Comp.StatTotal / ent.Comp.StepsDone : 1f;

        var quality = procedure.BaseQuality +
                      procedure.ItemWeight * items +
                      procedure.StatWeight * stat -
                      procedure.SkipPenalty * ent.Comp.Skips;

        if (procedure.DamageType is { } type &&
            ent.Comp.Wound is { } woundUid &&
            _woundQuery.TryComp(woundUid, out var wound) &&
            _woundable.GetMainDamageType((woundUid, wound)) != type)
        {
            quality -= procedure.WrongTypePenalty;
        }

        return quality;
    }

    private bool TryStartStep(Entity<SurgeryPatientComponent> patient,
        EntityUid part,
        int stepIndex,
        EntityUid used,
        EntityUid user)
    {
        if (!ProtoMan.Resolve(_activeQuery.Comp(part).Procedure, out var procedure))
            return false;

        var step = procedure.Steps[stepIndex];
        var ev = new SurgeryStepDoAfterEvent(GetNetEntity(part), procedure.ID, stepIndex);

        if (step.Insert != null && GetCavity(patient) is { ContainedEntities.Count: > 0 })
        {
            _popup.PopupEntity(Loc.GetString("surgery-cavity-full"), patient, user);
            return true;
        }

        if (step.IsCavityRemoval && GetCavity(patient) is not { ContainedEntities.Count: > 0 })
        {
            _popup.PopupEntity(Loc.GetString("surgery-cavity-empty"), patient, user);
            return true;
        }

        if (step.Tool is { } tool)
            return _tool.UseTool(used, user, patient.Owner, (float) step.Delay.TotalSeconds, tool, ev);

        return _doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, user, step.Delay, ev, patient.Owner, target: patient.Owner, used: used)
        {
            BreakOnMove = true,
            BreakOnDamage = true,
            NeedHand = true,
        });
    }

    /// The first unfinished step of the procedure that the item can do.
    private int? GetStepFor(Entity<ActiveSurgeryComponent> ent, EntityUid item)
    {
        if (!ProtoMan.Resolve(ent.Comp.Procedure, out var procedure))
            return null;

        var earlierUndone = false;
        for (var i = 0; i < procedure.Steps.Count; i++)
        {
            if (IsStepDone(ent, procedure, i))
                continue;

            // Cavity steps wait for every earlier step: inserting takes any small item, and removal shares its tool with clamping
            var step = procedure.Steps[i];
            if (step.IsCavityRemoval && earlierUndone)
                continue;

            if (step.Tool is { } tool && _tool.HasQuality(item, tool.Id) ||
                step.Consumable is { } stack && _stackQuery.CompOrNull(item)?.StackTypeId == stack ||
                step.Insert != null && !earlierUndone && _whitelist.CheckBoth(item, step.InsertBlacklist, step.Insert))
            {
                return i;
            }

            earlierUndone = true;
        }

        return null;
    }

    private bool IsStepDone(Entity<ActiveSurgeryComponent> ent, SurgeryProcedurePrototype procedure, int index)
    {
        var step = procedure.Steps[index];
        if (step.IsSetup && step.Wound is { } wound)
            return _statusEffects.HasStatusEffect(ent, wound.Id);

        return ent.Comp.Remaining[index] <= 0;
    }

    private bool Treats(SurgeryProcedurePrototype procedure, Entity<TendableWoundComponent> wound)
    {
        if (Prototype(wound) is { } woundProto && procedure.Wounds.Contains(woundProto.ID))
            return true;

        // Internal wounds such as arterial bleeding need their own procedure, whatever damage they carry
        if (_recoveringQuery.HasComp(wound))
            return false;

        return _woundQuery.TryComp(wound, out var comp) &&
               _woundable.GetMainDamageType((wound.Owner, comp)) is { } type &&
               procedure.DamageTypes.Contains(type);
    }

    private string GetChecklist(Entity<ActiveSurgeryComponent> ent)
    {
        if (!ProtoMan.Resolve(ent.Comp.Procedure, out var procedure))
            return string.Empty;

        var lines = new List<string>
        {
            ent.Comp.Wound is { } wound && !TerminatingOrDeleted(wound)
                ? Loc.GetString("surgery-examine-treatment", ("procedure", Loc.GetString(procedure.Name)), ("wound", wound), ("part", ent.Owner))
                : Loc.GetString("surgery-examine-procedure", ("procedure", Loc.GetString(procedure.Name)), ("part", ent.Owner)),
        };

        for (var i = 0; i < procedure.Steps.Count; i++)
        {
            lines.Add(Loc.GetString(IsStepDone(ent, procedure, i) ? "surgery-examine-step-done" : "surgery-examine-step-todo",
                ("step", GetStepText(procedure.Steps[i])),
                ("remaining", ent.Comp.Remaining[i])));
        }

        return string.Join('\n', lines);
    }

    /// What the step takes: a tool quality, a stack, or the sizes of item that can be inserted.
    private string GetStepText(SurgeryStep step)
    {
        if (step.Tool is { } toolId && ProtoMan.Resolve(toolId, out var tool))
            return Loc.GetString("surgery-step-tool", ("quality", Loc.GetString(tool.Name)));

        if (step.Consumable is { } stackId && ProtoMan.Resolve(stackId, out var stack))
            return Loc.GetString("surgery-step-consumable", ("stack", Loc.GetString(stack.Name)));

        var sizes = ProtoMan.ResolveAll(step.Insert?.Sizes ?? []).Select(size => Loc.GetString(size.Name)).ToList();
        return sizes.Count > 0
            ? Loc.GetString("surgery-step-insert", ("sizes", string.Join("/", sizes)))
            : Loc.GetString("surgery-step-insert-any");
    }

    private BaseContainer? GetCavity(Entity<SurgeryPatientComponent> patient)
    {
        return _container.TryGetContainer(patient, patient.Comp.CavityContainer, out var container) ? container : null;
    }

    private void EmptyCavity(BaseContainer cavity, EntityUid user)
    {
        foreach (var item in cavity.ContainedEntities.ToList())
        {
            _trigger.Trigger(item, user);
        }

        foreach (var item in _container.EmptyContainer(cavity))
        {
            _hands.PickupOrDrop(user, item);
        }
    }
}
