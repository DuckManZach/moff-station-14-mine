using Content.Shared.Body;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Markings;
using Content.Shared.Humanoid.Prototypes;
using JetBrains.Annotations;
using Robust.Shared.Prototypes;

// ReSharper disable once CheckNamespace
namespace Content.Client.Humanoid;

public sealed partial class MarkingsViewModel
{
    [Dependency] private IEntityManager _entity = default!;
    [Dependency] private IComponentFactory _factory = default!;

    /// The species whose usual organs the marking cards draw under the markings, when there is no real body to read.
    [PublicAPI]
    public ProtoId<SpeciesPrototype>? MoffSpecies { get; set; }

    /// The body whose own organs the marking cards draw under the markings.
    [PublicAPI]
    public EntityUid? MoffTarget { get; set; }

    /// The organ a marking card draws under the marking: the target's own organ, else the species' usual one.
    [PublicAPI]
    public VisualOrganComponent? GetOrganVisuals(ProtoId<OrganCategoryPrototype> organ)
    {
        if (MoffTarget is { } target)
        {
            foreach (var organEnt in _entity.System<BodySystem>().EnumerateOrgans<VisualOrganComponent>(target))
            {
                if (organEnt.Comp1.Category == organ)
                    return organEnt.Comp2;
            }

            return null;
        }

        if (MoffSpecies is not { } species ||
            !_marking.GetOrgans(species).TryGetValue(organ, out var organProto) ||
            !_prototype.Resolve(organProto, out var proto) ||
            !proto.TryComp<VisualOrganComponent>(out var visuals, _factory))
        {
            return null;
        }

        return visuals;
    }

    /// The colors a marking shows with: its own if it's picked, else the ones picking it now would give it.
    [PublicAPI]
    public IReadOnlyList<Color> GetPreviewColors(ProtoId<OrganCategoryPrototype> organ,
        HumanoidVisualLayers layer,
        MarkingPrototype marking)
    {
        if (GetMarking(organ, layer, marking.ID) is { } picked)
            return picked.MarkingColors;

        if (_previousColors.GetValueOrDefault(marking.ID) is { } previous)
            return previous;

        var profile = _organProfileData.GetValueOrDefault(organ);
        return MarkingColoring.GetMarkingLayerColors(marking,
            profile.SkinColor,
            profile.EyeColor,
            SelectedMarkings(organ, layer) ?? []);
    }
}
