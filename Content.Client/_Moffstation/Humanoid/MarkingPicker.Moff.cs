using System.Linq;
using Content.Client._Moffstation.Humanoid;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Markings;
using JetBrains.Annotations;
using Robust.Client.UserInterface;
using Robust.Shared.Utility;
using static Content.Shared.Humanoid.HumanoidVisualLayers;

// ReSharper disable once CheckNamespace
namespace Content.Client.Humanoid;

public sealed partial class MarkingPicker
{
    [Dependency] private MarkingManager _marking = default!;
    [Dependency] private ILocalizationManager _loc = default!;

    public static readonly LocId MoffBodyCategory = "moff-appearance-category-body";
    public static readonly LocId MoffEyesCategory = "moff-appearance-category-eyes";

    /// Room for each category's pages in the sort order: fixed pages first, then layers in table order.
    private const int MoffCategoryStride = 100;

    /// Nav categories in display order, with the marking layers each one holds.
    private static readonly (LocId Category, HumanoidVisualLayers[] Layers)[] MoffCategories =
    [
        (MoffBodyCategory, []),
        ("moff-appearance-category-hair", [Hair, FacialHair]),
        ("moff-appearance-category-head", [Head, Snout, SnoutCover, HeadSide, HeadTop, Special]),
        (MoffEyesCategory, [Eyes, Eyelids, OverEyes]),
        ("moff-appearance-category-torso", [Chest, Tail, TailOverlay, Overlay]),
        ("moff-appearance-category-underwear", [UndergarmentTop, UndergarmentBottom]),
        ("moff-appearance-category-arms", [LArm, RArm, LHand, RHand]),
        ("moff-appearance-category-legs", [LLeg, RLeg, LFoot, RFoot]),
    ];

    private readonly List<(LocId Category, LocId Title, Control Page)> _moffFixedPages = new();

    private void OnMoffOrganProfileDataChanged(bool refresh)
    {
        if (refresh)
            UpdateMoffNav();
    }

    /// Adds a page the host owns to a category, listed before that category's marking layers.
    [PublicAPI]
    public void AddFixedPage(LocId category, LocId title, Control page)
    {
        _moffFixedPages.Add((category, title, page));
        UpdateMoffNav();
    }

    private void UpdateMoffNav()
    {
        Nav.Clear();

        var pages = new List<(int Order, string CategoryKey, string CategoryTitle, string Key, string Title, Control Page)>();
        foreach (var (category, title, page) in _moffFixedPages)
        {
            var index = Array.FindIndex(MoffCategories, entry => entry.Category == category);
            DebugTools.Assert(index >= 0, $"Appearance nav category {category} is not in the category table");
            pages.Add((index * MoffCategoryStride, category.Id, Loc.GetString(category.Id), title.Id, Loc.GetString(title.Id), page));
        }

        if (_markingsModel != null)
        {
            foreach (var (organ, organData) in _markingsModel.OrganData)
            {
                if (!_markingsModel.OrganProfileData.TryGetValue(organ, out var organProfileData))
                    continue;

                foreach (var layer in organData.Layers)
                {
                    var allMarkings = _markingsModel.EnforceGroupAndSexRestrictions
                        ? _marking.MarkingsByLayerAndGroupAndSex(layer, organData.Group, organProfileData.Sex)
                        : _marking.MarkingsByLayer(layer);

                    if (allMarkings.Count == 0)
                        continue;

                    var key = $"{organ.Id}-{layer}";
                    var title = _loc.TryGetString($"markings-layer-{layer}-{organData.Group.Id}", out var groupTitle)
                        ? groupTitle
                        : Loc.GetString($"markings-layer-{layer}");
                    var page = new MoffLayerMarkingPicker(_markingsModel, organ, layer, allMarkings);

                    var index = Array.FindIndex(MoffCategories, entry => entry.Layers.Contains(layer));
                    if (index >= 0)
                    {
                        var (category, layers) = MoffCategories[index];
                        var order = index * MoffCategoryStride + Array.IndexOf(layers, layer) + 1;
                        pages.Add((order, category.Id, Loc.GetString(category.Id), key, title, page));
                    }
                    else
                    {
                        // A layer the table doesn't know gets a category named after its organ, after the known ones.
                        var organKey = $"markings-organ-{organ.Id}";
                        pages.Add((MoffCategories.Length * MoffCategoryStride, organKey, Loc.GetString(organKey), key, title, page));
                    }
                }
            }
        }

        foreach (var (_, categoryKey, categoryTitle, key, title, page) in pages.OrderBy(page => page.Order))
        {
            Nav.AddPage(categoryKey, categoryTitle, key, title, page);
        }
    }
}
