using System.Linq;
using JetBrains.Annotations;
using Robust.Shared.Map.Components;
using Robust.Shared.Prototypes;

// ReSharper disable once CheckNamespace
namespace Content.Shared.Maps;

public sealed partial class TileSystem
{
    /// Moves what is underneath some tiles, replacing what was underneath the tiles they land on.
    [PublicAPI]
    public void MoveHistory(Entity<TileHistoryComponent?> grid, IEnumerable<Vector2i> tiles, Vector2i offset)
    {
        if (!Resolve(grid, ref grid.Comp, false))
            return;

        // All of it is picked up first, since the tiles can land on each other.
        var taken = tiles.Select(tile => (Target: tile + offset, Stack: ReplaceHistory(grid.Comp, tile, null))).ToList();
        foreach (var (target, stack) in taken)
        {
            ReplaceHistory(grid.Comp, target, stack);
        }

        Dirty(grid);
    }

    private List<ProtoId<ContentTileDefinition>>? ReplaceHistory(
        TileHistoryComponent history,
        Vector2i tile,
        List<ProtoId<ContentTileDefinition>>? stack)
    {
        var chunkIndices = SharedMapSystem.GetChunkIndices(tile, ChunkSize);
        if (!history.ChunkHistory.TryGetValue(chunkIndices, out var chunk))
        {
            if (stack == null)
                return null;

            history.ChunkHistory[chunkIndices] = chunk = new TileHistoryChunk();
        }

        chunk.History.Remove(tile, out var old);
        if (stack != null)
            chunk.History[tile] = stack;

        chunk.LastModified = _timing.CurTick;
        if (chunk.History.Count == 0)
            history.ChunkHistory.Remove(chunkIndices);

        return old;
    }
}
