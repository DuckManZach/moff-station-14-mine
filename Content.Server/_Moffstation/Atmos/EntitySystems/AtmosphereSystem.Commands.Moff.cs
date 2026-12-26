using Content.Shared.Atmos;
using Content.Shared.Atmos.Components;
using Content.Shared.Maps;
using JetBrains.Annotations;
using Robust.Shared.Map.Components;

// ReSharper disable once CheckNamespace
namespace Content.Server.Atmos.EntitySystems;

public sealed partial class AtmosphereSystem
{
    [Dependency] private TurfSystem _turf = default!;

    // Saved maps are rounded a little.
    private const float MolesTolerance = 0.1f;
    private const float TemperatureTolerance = 0.5f;

    /// Finds tiles that don't have the air fixgridatmos would give them.
    [PublicAPI]
    public IEnumerable<Vector2i> GetTilesWithWrongAir(Entity<GridAtmosphereComponent, MapGridComponent> grid)
    {
        var mixtures = GetRoundstartMixtures();
        var tiles = _map.GetAllTiles(grid, grid.Comp2);
        while (tiles.MoveNext(out var tile))
        {
            var indices = tile.Value.GridIndices;
            if (_turf.IsSpace(tile.Value) ||
                GetAirtightData(grid, grid.Comp2, indices) is { BlockedDirections: AtmosDirection.All, NoAirWhenBlocked: true })
            {
                continue;
            }

            var expected = mixtures[GetAtmosFixMode((grid.Owner, grid.Comp2), indices)];
            if (!grid.Comp1.Tiles.TryGetValue(indices, out var atmosphere) ||
                atmosphere.Air is not { } air ||
                !IsSimilar(air, expected))
            {
                yield return indices;
            }
        }
    }

    private int GetAtmosFixMode(Entity<MapGridComponent> grid, Vector2i tile)
    {
        var mode = 0;
        var anchored = _map.GetAnchoredEntities(grid, tile);
        while (anchored.MoveNext(out var uid))
        {
            if (_atmosFixMarkerQuery.TryComp(uid, out var marker))
                mode = marker.Mode;
        }

        return mode;
    }

    private static bool IsSimilar(GasMixture air, GasMixture expected)
    {
        for (var i = 0; i < Atmospherics.TotalNumberOfGases; i++)
        {
            if (!MathHelper.CloseTo(air.GetMoles(i), expected.GetMoles(i), MolesTolerance))
                return false;
        }

        // A vacuum has no temperature worth comparing.
        return expected.TotalMoles <= MolesTolerance ||
               MathHelper.CloseTo(air.Temperature, expected.Temperature, TemperatureTolerance);
    }
}
