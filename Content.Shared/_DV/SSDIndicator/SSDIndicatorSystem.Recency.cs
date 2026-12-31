using Content.Shared._DV.CCVars;
using Content.Shared._DV.Mind;
using Content.Shared.Examine;
using Content.Shared.Mind.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.StatusIcon;
using JetBrains.Annotations;
using Robust.Shared.Prototypes;

// ReSharper disable once CheckNamespace
namespace Content.Shared.SSDIndicator;

public sealed partial class SSDIndicatorSystem
{
    [Dependency] private MobStateSystem _mobState = default!;

    private TimeSpan _recentAfter;
    private TimeSpan _cryoableAfter;

    private void InitializeRecency()
    {
        Subs.CVar(_cfg, DCCVars.SsdIndicatorRecentAfterSeconds, v => _recentAfter = TimeSpan.FromSeconds(v), true);
        Subs.CVar(_cfg, DCCVars.SsdIndicatorCryoableAfterSeconds, v => _cryoableAfter = TimeSpan.FromSeconds(v), true);
    }

    [SubscribeLocalEvent]
    private void OnMindStateUpdated(Entity<SSDIndicatorComponent> ent, ref MindStateUpdatedEvent args)
    {
        var disconnected = args.State is MindState.SSD or MindState.DeadSSD;
        if (disconnected == (ent.Comp.SsdSince != null))
            return;

        ent.Comp.SsdSince = disconnected ? _timing.CurTime : null;
        Dirty(ent);
    }

    [SubscribeLocalEvent]
    private void OnExamined(Entity<SSDIndicatorComponent> ent, ref ExaminedEvent args)
    {
        if (!args.IsInDetailsRange || ent.Comp.SsdSince is not { } ssdSince || _mobState.IsDead(ent))
            return;

        using (args.PushGroup(nameof(SSDIndicatorComponent)))
        {
            var time = (_timing.CurTime - ssdSince).ToString(@"hh\:mm\:ss");
            args.PushMarkup(Loc.GetString("ssd-examine-duration", ("time", time)));
            args.PushMarkup(Loc.GetString("ssd-examine-stage", ("stage", GetStage(ent))));
        }
    }

    [PublicAPI]
    public ProtoId<StatusIconPrototype> GetIcon(Entity<SSDIndicatorComponent> ent)
    {
        return GetStage(ent) switch
        {
            SsdStage.VeryRecent => ent.Comp.VeryRecentIcon,
            SsdStage.Recent => ent.Comp.RecentIcon,
            _ => ent.Comp.Icon,
        };
    }

    private SsdStage GetStage(Entity<SSDIndicatorComponent> ent)
    {
        // Null for bodies nobody disconnected from, which fails both comparisons.
        var elapsed = _timing.CurTime - ent.Comp.SsdSince;
        if (elapsed <= _recentAfter)
            return SsdStage.VeryRecent;

        return elapsed <= _cryoableAfter ? SsdStage.Recent : SsdStage.Cryoable;
    }
}

/// The names are the selectors in ssd-examine-stage.
public enum SsdStage : byte
{
    VeryRecent,
    Recent,
    Cryoable,
}
