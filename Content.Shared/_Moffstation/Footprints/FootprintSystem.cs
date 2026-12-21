using System.Linq;
using System.Numerics;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared._Moffstation.Fluids;
using Content.Shared.Decals;
using Content.Shared.FixedPoint;
using Content.Shared.Fluids;
using Content.Shared.Inventory;
using Content.Shared.Popups;
using Content.Shared.Random.Helpers;
using Content.Shared.Standing;
using Content.Shared.Timing.Components;
using Content.Shared.Timing.Systems;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Random;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Shared._Moffstation.Footprints;

public sealed partial class FootprintSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedDecalSystem _decals = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedPuddleSystem _puddle = default!;
    [Dependency] private SharedSolutionContainerSystem _solutionContainer = default!;
    [Dependency] private StandingStateSystem _standing = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private UseDelaySystem _useDelay = default!;

    [Dependency] private EntityQuery<MapGridComponent> _gridQuery;
    [Dependency] private EntityQuery<NoFootprintsComponent> _noFootprintsQuery;

    private const string FootprintDecalTag = "footprint";

    /// A move longer than this many strides is a teleport, not a step.
    private const float MaxStridesPerMove = 4f;

    [SubscribeLocalEvent]
    private void OnEntityMoved(Entity<FootprintOwnerComponent> ent, ref MoveEvent args)
    {
        // Moves that arrive in server state (other players, thrown bodies) bring their prints with them.
        if (_timing.ApplyingState)
            return;

        if (args.Component.GridUid is not { } gridUid || !_gridQuery.TryComp(gridUid, out var grid))
            return;

        // Buckling, lockers and other parent changes aren't steps; measuring restarts on the next one.
        if (args.OldPosition.EntityId != gridUid || args.NewPosition.EntityId != gridUid)
        {
            if (ent.Comp.LastPrintPosition != null)
            {
                ent.Comp.LastPrintPosition = null;
                Dirty(ent);
            }

            return;
        }

        // Puddles are only looked up when entering a tile, so walkers without prints never touch their state.
        var newCoords = args.NewPosition;
        var enteredTile = _map.CoordinatesToTile(gridUid, grid, args.OldPosition) !=
            _map.CoordinatesToTile(gridUid, grid, newCoords);
        if (!enteredTile && ent.Comp.PrintsLeft <= 0)
            return;

        if (_noFootprintsQuery.HasComp(ent) ||
            (_inventory.TryGetSlotEntity(ent.Owner, "shoes", out var shoes) && _noFootprintsQuery.HasComp(shoes)))
            return;

        var isStanding = !_standing.IsDown(ent.Owner);
        if (enteredTile && _puddle.GetTilePuddle(newCoords).FirstOrNull() is { } puddle)
        {
            if (_solutionContainer.ResolveSolution(puddle.Owner, puddle.Comp.SolutionName, ref puddle.Comp.Solution, out var solution))
            {
                ent.Comp.PrintColor = solution.GetColor(ProtoMan);
                ent.Comp.PrintsLeft = isStanding ? ent.Comp.MaxFootprints : ent.Comp.MaxBodyprints;
                ent.Comp.PrintsFromPuddle = ent.Comp.PrintsLeft;
                ent.Comp.LastPrintPosition = newCoords;
                Dirty(ent);
            }

            return;
        }

        if (ent.Comp.PrintsLeft <= 0)
            return;

        var requiredDistance = isStanding ? ent.Comp.FootstepDistance : ent.Comp.DragDistance;
        if (ent.Comp.LastPrintPosition is not { } last ||
            last.EntityId != gridUid ||
            (newCoords.Position - last.Position).Length() > requiredDistance * MaxStridesPerMove)
        {
            // First move after loading, a grid change or a teleport: measure from here instead of printing.
            ent.Comp.LastPrintPosition = newCoords;
            Dirty(ent);
            return;
        }

        var stride = newCoords.Position - last.Position;
        if (stride.Length() < requiredDistance)
            return;

        var walkAngle = stride.ToAngle();
        var rotation = walkAngle + Angle.FromDegrees(90);

        // Feet alternate by print count, which is networked, so the client picks the same side.
        var stepOffset = isStanding ? ent.Comp.AlternateStepOffset * (ent.Comp.PrintsLeft % 2 == 0 ? 1 : -1) : 0f;
        var rightVector = new Angle(walkAngle.Theta - Math.PI / 2).ToVec();
        var coords = new EntityCoordinates(gridUid, newCoords.Position + rightVector * stepOffset);

        ent.Comp.LastPrintPosition = newCoords;
        if (!_puddle.GetTilePuddle(coords).Any())
            CreateFootprint(ent, (gridUid, grid), coords, rotation, isStanding);

        Dirty(ent);
    }

    [SubscribeLocalEvent]
    private void OnAbsorbentFloorInteract(Entity<AbsorbentComponent> ent, ref AbsorbentFloorInteractEvent args)
    {
        if (TryComp<UseDelayComponent>(ent, out var useDelay) && _useDelay.IsDelayed((ent.Owner, useDelay)))
            return;

        if (_transform.GetGrid(args.ClickLocation) is not { } gridUid)
            return;

        var position = _transform.WithEntityId(args.ClickLocation, gridUid).Position;
        var prints = _decals.GetDecalsInRange(gridUid, position, ent.Comp.FootprintCleaningRange, IsFootprint);
        if (prints.Count == 0)
            return;

        args.Handled = true;

        if (ent.Comp.UseAbsorberSolution &&
            (!_solutionContainer.TryGetSolution(ent.Owner, ent.Comp.SolutionName, out _, out var solution) ||
            solution.GetTotalPrototypeQuantity(_puddle.GetAbsorbentReagents(solution)) == FixedPoint2.Zero))
        {
            _popup.PopupEntity(Loc.GetString("mopping-system-no-water", ("used", ent)), ent, args.User);
            return;
        }

        var cleaned = 0;
        foreach (var (index, _) in prints)
        {
            if (cleaned >= ent.Comp.MaxCleanedFootprints)
                break;

            _decals.RemoveDecal(gridUid, index);
            cleaned++;
        }

        _audio.PlayPredicted(ent.Comp.PickupSound, args.User, args.User);
        if (useDelay != null)
            _useDelay.TryResetDelay((ent.Owner, useDelay));
    }

    private void CreateFootprint(
        Entity<FootprintOwnerComponent> ent,
        Entity<MapGridComponent> grid,
        EntityCoordinates coords,
        Angle rotation,
        bool isStanding)
    {
        var alpha = Math.Clamp((float) ent.Comp.PrintsLeft / ent.Comp.PrintsFromPuddle, 0f, 1f);
        ent.Comp.PrintsLeft--;

        // Decals sit at their bottom-left corner, so this tile's prints lie within half a tile of its origin.
        var tile = (Vector2) _map.CoordinatesToTile(grid, grid, coords) * grid.Comp.TileSize;
        var tileBounds = new Box2(tile - new Vector2(0.5f), tile + new Vector2(0.5f));
        var random = SharedRandomExtensions.PredictedRandom(_timing, GetNetEntity(ent));
        var printsOnTile = new List<DecalIndex>();
        foreach (var (index, decal) in _decals.GetDecalsIntersecting(grid, tileBounds))
        {
            if (IsFootprint(decal))
                printsOnTile.Add(index);
        }

        // Decals carry no age, so a full tile replaces a random print. Sorted so client and server pick the same one.
        if (printsOnTile.Count >= ent.Comp.MaxPrintsPerTile)
        {
            printsOnTile.Sort(CompareDecalIndex);
            _decals.RemoveDecal(grid, printsOnTile[random.Next(printsOnTile.Count)]);
        }

        var decalId = isStanding ? ent.Comp.FootDecal : random.Pick(ent.Comp.DragDecals);
        var decalPos = coords.Position - new Vector2(0.5f);
        var color = ent.Comp.PrintColor.WithAlpha(alpha);
        _decals.TryAddDecal(new Decal(decalPos, decalId.Id, color, rotation, 0, true), coords, out _);
    }

    private static int CompareDecalIndex(DecalIndex a, DecalIndex b)
    {
        var x = a.Chunk.X.CompareTo(b.Chunk.X);
        if (x != 0)
            return x;

        var y = a.Chunk.Y.CompareTo(b.Chunk.Y);
        return y != 0 ? y : a.Id.CompareTo(b.Id);
    }

    private bool IsFootprint(Decal decal)
    {
        return ProtoMan.TryIndex<DecalPrototype>(decal.Id, out var proto) && proto.Tags.Contains(FootprintDecalTag);
    }
}
