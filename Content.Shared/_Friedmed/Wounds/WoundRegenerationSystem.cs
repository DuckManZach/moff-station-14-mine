using Content.Shared.Body;
using Content.Shared.Body.Events;
using Robust.Shared.Timing;

namespace Content.Shared._Friedmed.Wounds;

public sealed partial class WoundRegenerationSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private BodySystem _body = default!;
    [Dependency] private WoundableSystem _woundable = default!;

    [Dependency] private EntityQuery<WoundableComponent> _woundableQuery;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<WoundRegenerationComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<WoundRegenerationComponent, ApplyMetabolicMultiplierEvent>(OnApplyMetabolicMultiplier);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        foreach (var ent in EntityQueryEnumerator<WoundRegenerationComponent, BodyComponent>())
        {
            if (ent.Comp1.LastUpdate is not { } last || last + ent.Comp1.AdjustedUpdateInterval >= _timing.CurTime)
                continue;

            ent.Comp1.LastUpdate = _timing.CurTime;
            DoUpdate(ent);
            Dirty(ent, ent.Comp1);
        }
    }

    private void OnMapInit(Entity<WoundRegenerationComponent> ent, ref MapInitEvent args)
    {
        ent.Comp.LastUpdate ??= _timing.CurTime;
        Dirty(ent);
    }

    private void OnApplyMetabolicMultiplier(Entity<WoundRegenerationComponent> ent, ref ApplyMetabolicMultiplierEvent args)
    {
        ent.Comp.UpdateIntervalMultiplier = args.Multiplier;
        Dirty(ent);
    }

    private void DoUpdate(Entity<WoundRegenerationComponent, BodyComponent> ent)
    {
        foreach (var organ in _body.EnumerateOrgans((ent, ent.Comp2), _woundableQuery))
        {
            foreach (var wound in _woundable.GetTendableWounds(organ))
            {
                _woundable.RegenerateWound(wound, ent.Comp1);
            }
        }

        _woundable.RefreshWounds(ent, false, null);
    }
}
