using Content.Shared.Roles;
using JetBrains.Annotations;
using Robust.Shared.Prototypes;

namespace Content.Shared._Moffstation.Rooms;

/// Something a map should have, in an amount that depends on how many people it is for.
[DataDefinition]
public sealed partial class RoomRequirement
{
    /// Any of these count, and so does everything that has one of them as a parent.
    [DataField]
    public List<EntProtoId> Entities = new();

    [DataField]
    public int Min = 1;

    /// How many to add for each slot of a job.
    [DataField]
    public Dictionary<ProtoId<JobPrototype>, float> PerJob = new();

    /// Adds one for every this many players.
    [DataField]
    public int? PerPlayers;

    /// Whether every room needs this many, instead of all rooms of the type together.
    [DataField]
    public bool PerRoom;

    [DataField]
    public bool Optional;

    /// What the mapper has to check by hand, for things that can't be counted.
    [DataField]
    public LocId? Manual;

    [PublicAPI]
    public int GetAmount(IReadOnlyDictionary<ProtoId<JobPrototype>, int> slots, int players)
    {
        // Decimal, so three times a tenth doesn't round up to a whole one more.
        var scaled = 0m;
        foreach (var (job, amount) in PerJob)
        {
            scaled += (decimal) amount * slots.GetValueOrDefault(job);
        }

        if (PerPlayers is > 0 and var perPlayers)
            scaled += (decimal) players / perPlayers;

        return Math.Max(Min, (int) Math.Ceiling(scaled));
    }
}
