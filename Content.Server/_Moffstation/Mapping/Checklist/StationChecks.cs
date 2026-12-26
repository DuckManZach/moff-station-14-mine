using System.Linq;
using Content.Server.Shuttles.Components;
using Content.Shared.Roles;
using Content.Shared.Spawners.Components;
using Content.Shared.Station.Components;
using Content.Shared.Tag;
using Robust.Shared.Prototypes;

namespace Content.Server._Moffstation.Mapping.Checklist;

/// Finds jobs that nobody can spawn as.
public sealed partial class SpawnPointCheck : MappingCheck
{
    [Dependency] private IPrototypeManager _prototype = default!;

    [Dependency] private EntityQuery<ContainerSpawnPointComponent> _containerQuery;
    [Dependency] private EntityQuery<SpawnPointComponent> _spawnQuery;

    /// Jobs that spawn some other way.
    [DataField]
    public HashSet<ProtoId<JobPrototype>> IgnoredJobs = new();

    public override IEnumerable<MappingProblem> Run(MappingCheckContext context)
    {
        var counts = new Dictionary<ProtoId<JobPrototype>, int>();
        var hasLateJoin = false;
        foreach (var uid in context.Entities)
        {
            var (type, job) = _spawnQuery.TryComp(uid, out var spawn)
                ? (spawn.SpawnType, spawn.Job)
                : _containerQuery.TryComp(uid, out var container)
                    ? (container.SpawnType == SpawnPointType.Unset ? SpawnPointType.Job : container.SpawnType, container.Job)
                    : default;

            hasLateJoin |= type == SpawnPointType.LateJoin;
            if (type == SpawnPointType.Job && job is { } id)
                counts[id] = counts.GetValueOrDefault(id) + 1;
        }

        if (!hasLateJoin)
            yield return new MappingProblem(Loc.GetString("map-editor-check-no-late-join"));

        foreach (var (job, slots) in context.Slots)
        {
            var count = counts.GetValueOrDefault(job);
            if (IgnoredJobs.Contains(job) || count > 0 && count >= slots || !_prototype.Resolve(job, out var proto))
                continue;

            yield return new MappingProblem(
                Loc.GetString("map-editor-check-spawns", ("job", proto.LocalizedName), ("count", count), ("slots", slots)),
                Optional: count > 0);
        }
    }
}

/// Checks that the map prototype knows which grid is the station.
public sealed partial class StationCheck : MappingCheck
{
    public override IEnumerable<MappingProblem> Run(MappingCheckContext context)
    {
        if (!EntMan.TryGetComponent(context.Grid, out BecomesStationComponent? station))
        {
            yield return new MappingProblem(Loc.GetString("map-editor-check-no-station"));
        }
        else if (context.MapPrototype is { } map && !map.Stations.ContainsKey(station.Id))
        {
            yield return new MappingProblem(Loc.GetString("map-editor-check-station-id",
                ("id", station.Id),
                ("expected", string.Join(", ", map.Stations.Keys))));
        }
    }
}

/// Checks that shuttles have an airlock to dock to.
public sealed partial class DockCheck : MappingCheck
{
    /// The kinds of docks there should be at least one of.
    [DataField(required: true)]
    public HashSet<ProtoId<TagPrototype>> Docks = new();

    public override IEnumerable<MappingProblem> Run(MappingCheckContext context)
    {
        var found = context.Entities
            .Select(uid => EntMan.GetComponentOrNull<PriorityDockComponent>(uid)?.Tag)
            .ToHashSet();

        foreach (var dock in Docks)
        {
            if (!found.Contains(dock))
                yield return new MappingProblem(Loc.GetString("map-editor-check-no-dock", ("dock", dock.Id)));
        }
    }
}
