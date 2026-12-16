using Content.Shared._Friedmed.Organs;
using Content.Shared._Friedmed.Stats;
using Content.Shared.Body;
using Content.Shared.DoAfter;
using Content.Shared.IdentityManagement;
using Content.Shared.Interaction.Events;
using Content.Shared.Interaction;
using Content.Shared.Medical.Healing;
using Content.Shared.Popups;
using Content.Shared.Stacks;
using Content.Shared.StatusEffectNew;
using Content.Shared.Whitelist;
using Robust.Shared.Audio.Systems;

namespace Content.Shared._Friedmed.Wounds;

public sealed partial class TendingSystem : EntitySystem
{
    [Dependency] private BodyStatSystem _bodyStat = default!;
    [Dependency] private EntityWhitelistSystem _entityWhitelist = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedStackSystem _stack = default!;
    [Dependency] private StatusEffectsSystem _statusEffects = default!;
    [Dependency] private WoundableSystem _woundable = default!;

    [SubscribeLocalEvent(before: [typeof(HealingSystem)])]
    private void OnUseInHand(Entity<TendingComponent> ent, ref UseInHandEvent args)
    {
        if (args.Handled)
            return;

        if (TryTend(ent, args.User, args.User))
            args.Handled = true;
    }

    [SubscribeLocalEvent(before: [typeof(HealingSystem)])]
    private void OnAfterInteract(Entity<TendingComponent> ent, ref AfterInteractEvent args)
    {
        if (args.Handled || !args.CanReach || args.Target == null)
            return;

        if (TryTend(ent, args.Target.Value, args.User))
            args.Handled = true;
    }

    /// An untended wound first, else one whose tend this would improve on.
    private Entity<TendableWoundComponent, WoundComponent>? GetWoundToTend(Entity<TendingComponent> ent, Entity<WoundableBodyComponent?> target, float quality)
    {
        if (!TryComp<BodyComponent>(target, out var body))
            return null;

        Entity<TendableWoundComponent>? improvable = null;
        foreach (var organ in body.Organs?.ContainedEntities ?? [])
        {
            if (!HasComp<WoundTargetComponent>(organ))
                continue;

            if (!_statusEffects.TryEffectsWithComp<TendableWoundComponent>(organ, out var effects))
                continue;

            foreach (var wound in effects)
            {
                if (!_entityWhitelist.CheckBoth(wound, ent.Comp.WoundBlacklist, ent.Comp.WoundWhitelist))
                    continue;

                if (!wound.Comp1.Tended)
                    return (wound.Owner, wound.Comp1, Comp<WoundComponent>(wound));

                if (improvable == null &&
                    wound.Comp1.Quality < quality &&
                    _woundable.CanTend((wound.Owner, wound.Comp1), TendTier.Topical))
                {
                    improvable = (wound.Owner, wound.Comp1);
                }
            }
        }

        return improvable is { } found ? (found.Owner, found.Comp, Comp<WoundComponent>(found)) : null;
    }

    private bool TryTend(Entity<TendingComponent> ent, Entity<WoundableBodyComponent?> target, EntityUid user, bool isRepeat = false)
    {
        if (!Resolve(target, ref target.Comp, false))
            return false;

        var woundToTend = GetWoundToTend(ent, target, ent.Comp.Quality * _bodyStat.GetStat(user, ent.Comp.QualityStat));
        if (woundToTend is not { } foundWound)
        {
            if (isRepeat)
                _popup.PopupEntity(Loc.GetString(ent.Comp.NothingToTendRepeat, ("target", Identity.Entity(target, EntityManager)), ("tending", ent)), user);
            else
                _popup.PopupEntity(Loc.GetString(ent.Comp.NothingToTend, ("target", Identity.Entity(target, EntityManager)), ("tending", ent)), user);

            return true;
        }

        if (user != target.Owner && !_interaction.InRangeUnobstructed(user, target.Owner, popup: true))
            return false;

        if (TryComp<StackComponent>(ent, out var stack) && stack.Count < 1)
            return false;

        _audio.PlayPredicted(ent.Comp.TendingBeginSound, ent, user);

        var differentTarget = user != target.Owner;

        var delay = ent.Comp.Delay;
        if (!differentTarget)
            delay *= ent.Comp.SelfTendPenaltyModifier;

        if (differentTarget)
        {
            _popup.PopupPredicted(
                Loc.GetString(ent.Comp.UserPopup, ("target", Identity.Entity(target, EntityManager)), ("tending", ent), ("wound", foundWound)),
                Loc.GetString(ent.Comp.OtherPopup, ("user", Identity.Entity(user, EntityManager)), ("target", Identity.Entity(target, EntityManager)), ("tending", ent), ("wound", foundWound)),
                target,
                user
            );
        }
        else
        {
            _popup.PopupClient(Loc.GetString(ent.Comp.SelfPopup, ("tending", ent), ("wound", foundWound)), user);
        }

        var args =
            new DoAfterArgs(EntityManager, user, delay, new TendingDoAfterEvent(), foundWound, target: target, used: ent)
            {
                NeedHand = true,
                BreakOnMove = true,
                BreakOnWeightlessMove = false,
            };

        _doAfter.TryStartDoAfter(args);
        return true;
    }

    [SubscribeLocalEvent]
    private void OnTendingDoAfter(Entity<TendableWoundComponent> ent, ref TendingDoAfterEvent args)
    {
        if (args.Handled || args.Cancelled || args.Args.Target is not { } target)
            return;

        if (!TryComp<TendingComponent>(args.Used, out var tending) || !_woundable.CanTend(ent, TendTier.Topical))
            return;

        _woundable.TendWound(ent, tending.Quality * _bodyStat.GetStat(args.User, tending.QualityStat), TendTier.Topical, TimeSpan.Zero, tending.Damage);

        var hasMoreItems = true;
        if (TryComp<StackComponent>(args.Used.Value, out var stackComp))
        {
            _stack.ReduceCount((args.Used.Value, stackComp), 1);

            if (_stack.GetCount((args.Used.Value, stackComp)) <= 0)
                hasMoreItems = false;
        }
        else
        {
            hasMoreItems = false;
            PredictedQueueDel(args.Used.Value);
        }

        _audio.PlayPredicted(tending.TendingEndSound, target, args.User);

        if (hasMoreItems)
        {
            TryTend((args.Used.Value, tending), target, args.Args.User, true);
        }
        else
        {
            _popup.PopupClient(Loc.GetString(tending.UsedUp, ("tending", args.Used.Value)), args.Args.User);
        }
    }
}
