using Content.Server.Atmos.EntitySystems;
using Content.Shared.Atmos.Components;

namespace Content.Server._Moffstation.Mapping.Checklist;

/// Initialized maps have things on them that should only spawn during a round.
public sealed partial class MapInitializedCheck : MappingCheck
{
    public override IEnumerable<MappingProblem> Run(MappingCheckContext context)
    {
        if (EntMan.GetComponent<MetaDataComponent>(context.Map).EntityLifeStage >= EntityLifeStage.MapInitialized)
            yield return new MappingProblem(Loc.GetString("map-editor-check-initialized"));
    }
}

public sealed partial class MissingAtmosphereCheck : MappingCheck
{
    public override IEnumerable<MappingProblem> Run(MappingCheckContext context)
    {
        if (!EntMan.HasComponent<GridAtmosphereComponent>(context.Grid))
            yield return new MappingProblem(Loc.GetString("map-editor-check-no-atmosphere"));
    }
}

/// Finds tiles without the air they should start a round with.
public sealed partial class AirCheck : MappingCheck
{
    [Dependency] private AtmosphereSystem _atmosphere = default!;
    [Dependency] private SharedMapSystem _map = default!;

    public override IEnumerable<MappingProblem> Run(MappingCheckContext context)
    {
        if (!EntMan.TryGetComponent(context.Grid, out GridAtmosphereComponent? atmosphere))
            yield break;

        foreach (var tile in _atmosphere.GetTilesWithWrongAir((context.Grid, atmosphere, context.Grid)))
        {
            yield return new MappingProblem(Loc.GetString("map-editor-check-wrong-air"), _map.GridTileToLocal(context.Grid, context.Grid, tile));
        }
    }
}
