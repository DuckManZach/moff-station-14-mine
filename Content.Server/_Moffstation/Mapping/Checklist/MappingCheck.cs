using System.Linq;
using Content.Server._Moffstation.Rooms;
using Content.Shared.Maps;
using Content.Shared.Roles;
using JetBrains.Annotations;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Prototypes;

namespace Content.Server._Moffstation.Mapping.Checklist;

/// Looks for one kind of mistake on a map.
[ImplicitDataDefinitionForInheritors]
public abstract partial class MappingCheck
{
    public const string GridToken = "$grid";
    public const string MapToken = "$map";

    [Dependency] protected IEntityManager EntMan = default!;

    [DataField(required: true)]
    public LocId Name;

    /// Console command that fixes everything this finds. $grid and $map stand for the grid and map being checked.
    [DataField]
    public string? Fix;

    [PublicAPI]
    public abstract IEnumerable<MappingProblem> Run(MappingCheckContext context);

    /// A problem with an entity, for checks where the name of the check says what is wrong with it.
    protected MappingProblem Report(EntityUid uid, bool optional = false)
    {
        return new MappingProblem(GetName(uid), EntMan.GetComponent<TransformComponent>(uid).Coordinates, optional);
    }

    protected string GetName(EntityUid uid)
    {
        var meta = EntMan.GetComponent<MetaDataComponent>(uid);
        return string.IsNullOrWhiteSpace(meta.EntityName) ? meta.EntityPrototype?.ID ?? string.Empty : meta.EntityName;
    }
}

/// Something wrong with a map. Problems with the same text are shown as one.
public readonly record struct MappingProblem(string Text, EntityCoordinates? Location = null, bool Optional = false);

/// The grid being checked, and who it is for.
public sealed record MappingCheckContext(
    EntityUid Map,
    Entity<MapGridComponent> Grid,
    List<Room> Areas,
    List<EntityUid> Entities,
    GameMapPrototype? MapPrototype,
    Dictionary<ProtoId<JobPrototype>, int> Slots,
    int Players)
{
    public readonly List<Room> Rooms = Areas.Where(area => area.Opening == null).ToList();
}
