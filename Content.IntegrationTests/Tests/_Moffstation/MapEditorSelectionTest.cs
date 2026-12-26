#nullable enable
using System.Linq;
using System.Numerics;
using Content.Client._ES.Mapping;
using Content.Client.IconSmoothing;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.IntegrationTests.NUnit.Constraints;
using Content.Server.Administration.Managers;
using Content.Server.Decals;
using Content.Server.Power.Components;
using Content.Shared._ES.Mapping;
using Content.Shared.Decals;
using Content.Shared.DeviceLinking;
using Content.Shared.DeviceLinking.Systems;
using Content.Shared.Maps;
using Content.Shared.NodeContainer;
using Content.Shared.NodeContainer.NodeGroups;
using Content.Shared.SubFloor;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._Moffstation;

[TestOf(typeof(ESSharedSelectionSystem))]
public sealed class MapEditorSelectionTest : GameTest
{
    public override PoolSettings PoolSettings => new()
    {
        Connected = true,
        Dirty = true,
        DummyTicker = false,
    };

    [SidedDependency(Side.Client)] private ESSelectionSystem _cSelection = null!;
    [SidedDependency(Side.Server)] private Server._ES.Mapping.ESSelectionSystem _sSelection = null!;
    [SidedDependency(Side.Server)] private DecalSystem _sDecal = null!;
    [SidedDependency(Side.Server)] private DeviceLinkSystem _sLink = null!;
    [SidedDependency(Side.Server)] private IAdminManager _sAdmin = null!;
    [SidedDependency(Side.Server)] private ITileDefinitionManager _sTiles = null!;
    [SidedDependency(Side.Server)] private MetaDataSystem _sMeta = null!;
    [SidedDependency(Side.Server)] private SharedMapSystem _sMap = null!;
    [SidedDependency(Side.Server)] private SharedTransformSystem _sTransform = null!;
    [SidedDependency(Side.Server)] private TileSystem _sTile = null!;

    private static readonly ProtoId<ContentTileDefinition> Plating = "Plating";
    private static readonly ProtoId<ContentTileDefinition> Steel = "FloorSteel";
    private static readonly ProtoId<ContentTileDefinition> White = "FloorWhite";
    private static readonly EntProtoId Wall = "WallSolid";
    private static readonly EntProtoId ReinforcedWall = "WallReinforced";
    private static readonly EntProtoId Button = "SignalButton";
    private static readonly EntProtoId Door = "BlastDoor";
    private static readonly EntProtoId PowerCable = "CableHV";
    private static readonly EntProtoId DeviceCable = "CableApcExtension";
    private static readonly EntProtoId Light = "PoweredSmallLight";
    private static readonly ProtoId<DecalPrototype> Decal = "Bot";

    private static readonly Vector2i Source = new(1, 0);
    private static readonly Vector2i Offset = new(0, -5);

    private Entity<MapGridComponent> Grid => TestMap!.Grid;

    /// A strip of plating along the left, with the tile that gets moved next to it.
    private async Task CreateGrid()
    {
        await CreateTestMap();
        await Server.WaitPost(() =>
        {
            for (var y = Offset.Y; y <= 1; y++)
            {
                _sMap.SetTile(Grid, new Vector2i(0, y), new Tile(_sTiles[Plating].TileId));
            }

            _sMap.SetTile(Grid, Source, new Tile(_sTiles[Steel].TileId));
            _sMap.SetTile(Grid, Source + Vector2i.Up, new Tile(_sTiles[Steel].TileId));
        });
    }

    private EntityUid SpawnOn(EntProtoId id, Vector2i tile)
    {
        return SSpawnAtPosition(id, _sMap.GridTileToLocal(Grid, Grid, tile));
    }

    private void MoveSource()
    {
        var box = new ESSelectionBox(Grid, Source + new Vector2(0.1f), Source + new Vector2(0.9f), Angle.Zero);
        _sSelection.Move(box, _sSelection.SelectEntities(box), new ESLine(Grid, Vector2.Zero, Offset));
    }

    private void AssertAnchoredAt(EntityUid uid, Vector2i tile)
    {
        Assert.That(SEntMan.EntityExists(uid), Is.True, "It was deleted or replaced.");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(SComp<TransformComponent>(uid).Anchored, Is.True, $"{SToPrettyString(uid)} came loose.");
            Assert.That(_sMap.IsAnchored(Grid, tile, uid), Is.True, $"{SToPrettyString(uid)} isn't at {tile}.");
        }
    }

    [Test]
    [Description("Moving a tile takes along the same entities with their edits, the decals on it and what is underneath it, and leaves nothing behind.")]
    public async Task KeepsEverything()
    {
        await CreateGrid();
        await Server.WaitAssertion(() =>
        {
            Assume.That(_sTile.ReplaceTile(_sMap.GetTileRef(Grid, Source), SProtoMan.Index(White)), Is.True);
            var tile = _sMap.GetTileRef(Grid, Source).Tile;

            var wall = SpawnOn(Wall, Source);
            _sMeta.SetEntityName(wall, "Edited wall");
            var button = SpawnOn(Button, Source);
            _sTransform.SetLocalRotation(button, Angle.FromDegrees(90));
            var door = SpawnOn(Door, Vector2i.Zero);
            _sLink.LinkDefaults(null, button, door);
            var links = _sLink.GetLinks(button, door);
            Assume.That(links, Is.Not.Empty);

            var decal = new Decal(Source, Decal, Color.Red, Angle.FromDegrees(90), 3, true);
            Assume.That(_sDecal.TryAddDecal(decal, new EntityCoordinates(Grid, Source), out _), Is.True);
            // Clearing the tile below this one would delete it, since it sits exactly on the edge.
            var neighbor = Source + Vector2i.Up;
            Assume.That(_sDecal.TryAddDecal(Decal, new EntityCoordinates(Grid, neighbor), out _), Is.True);

            MoveSource();

            AssertAnchoredAt(wall, Source + Offset);
            AssertAnchoredAt(button, Source + Offset);
            using (Assert.EnterMultipleScope())
            {
                Assert.That(SComp<MetaDataComponent>(wall).EntityName, Is.EqualTo("Edited wall"));
                Assert.That(SComp<TransformComponent>(button).LocalRotation.Degrees, Is.EqualTo(90).Within(0.1));
                Assert.That(_sLink.GetLinks(button, door), Is.EquivalentTo(links));

                Assert.That(_sMap.GetTileRef(Grid, Source + Offset).Tile, Is.EqualTo(tile));
                Assert.That(_sMap.GetTileRef(Grid, Source).Tile.IsEmpty, Is.True, "The old tile is still there.");
                Assert.That(_sMap.GetAnchoredEntities(Grid, Grid, Source), Is.Empty);
                Assert.That(_sMap.GetAllGrids(TestMap!.MapId).Count(), Is.EqualTo(1), "The grid was split.");

                var decals = _sDecal.GetDecalsIntersecting(Grid, new Box2(-10, -10, 10, 10)).Select(entry => entry.Decal).ToArray();
                Assert.That(decals, Has.Length.EqualTo(2));
                Assert.That(decals.Select(entry => entry.Coordinates), Is.EquivalentTo(new Vector2[] { Source + Offset, neighbor }));
                var moved = decals.Single(entry => entry.Coordinates == Source + Offset);
                Assert.That(moved.Color, Is.EqualTo(Color.Red));
                Assert.That(moved.Angle, Is.EqualTo(decal.Angle));
                Assert.That(moved.ZIndex, Is.EqualTo(decal.ZIndex));
                Assert.That(moved.Cleanable, Is.True);
            }

            _sTile.DeconstructTile(_sMap.GetTileRef(Grid, Source + Offset), false);
            Assert.That(_sMap.GetTileRef(Grid, Source + Offset).Tile.TypeId, Is.EqualTo(_sTiles[Steel].TileId), "What was underneath the tile was lost.");
        });
    }

    [Test]
    [Description("Moved cables, powered devices and walls work with what is around them now, not with what was around them before.")]
    public async Task RefreshesConnections()
    {
        await CreateGrid();
        EntityUid cable = default, oldCable = default, newCable = default, newDeviceCable = default, light = default, wall = default;
        await Server.WaitPost(() =>
        {
            cable = SpawnOn(PowerCable, Source);
            oldCable = SpawnOn(PowerCable, Vector2i.Zero);
            newCable = SpawnOn(PowerCable, Offset);
            SpawnOn(DeviceCable, Vector2i.Zero);
            newDeviceCable = SpawnOn(DeviceCable, Offset);
            light = SpawnOn(Light, Source);
            wall = SpawnOn(Wall, Source);
        });
        await Pair.RunTicksSync(5);
        Assume.That(GetGroup(cable), Is.SameAs(GetGroup(oldCable)));
        Assume.That(IsSmoothed(Source), Is.True);

        await Server.WaitPost(MoveSource);
        await Pair.RunTicksSync(5);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(GetGroup(cable), Is.SameAs(GetGroup(newCable)), "The cable isn't connected to its new neighbor.");
            Assert.That(GetGroup(cable), Is.Not.SameAs(GetGroup(oldCable)), "The cable is still connected to its old neighbor.");
            Assert.That(SComp<ExtensionCableReceiverComponent>(light).Provider?.Owner, Is.EqualTo(newDeviceCable));

            var cWall = CComp<TransformComponent>(ToClientUid(wall));
            Assert.That(cWall.Anchored, Is.True, "The wall came loose for the player.");
            Assert.That(cWall.ParentUid, Is.EqualTo(TestMap!.CGridUid), "The wall left the grid for the player.");
            Assert.That(IsSmoothed(Source + Offset), Is.True, "Other walls don't join up with the wall.");
            Assert.That(IsSmoothed(Source), Is.False, "Other walls still join up with where the wall was.");
        }
    }

    [Test]
    [Description("A selection moved by less than its own size keeps its order, and the player sees walls join up where they are now.")]
    public async Task OverlappingItself()
    {
        await CreateGrid();
        EntityUid wall = default, covered = default, uncovered = default;
        await Server.WaitPost(() =>
        {
            covered = SpawnOn(PowerCable, Source);
            uncovered = SpawnOn(PowerCable, Vector2i.Zero);
            wall = SpawnOn(Wall, Source);
            _sDecal.TryAddDecal(Decal, new EntityCoordinates(Grid, Vector2.Zero), out _, zIndex: 1);
            _sDecal.TryAddDecal(Decal, new EntityCoordinates(Grid, Source), out _, zIndex: 2);
        });
        await Pair.RunTicksSync(5);
        Assume.That(IsSmoothed(Source), Is.True);

        await Server.WaitPost(() =>
        {
            var box = new ESSelectionBox(Grid, new Vector2(0.1f), Source + new Vector2(0.9f), Angle.Zero);
            _sSelection.Move(box, _sSelection.SelectEntities(box), new ESLine(Grid, Vector2.Zero, Vector2i.Right));
        });
        await Pair.RunTicksSync(5);

        var target = Source + Vector2i.Right;
        AssertAnchoredAt(wall, target);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(_sMap.GetTileRef(Grid, Source).Tile.TypeId, Is.EqualTo(_sTiles[Plating].TileId));
            Assert.That(_sMap.GetTileRef(Grid, target).Tile.TypeId, Is.EqualTo(_sTiles[Steel].TileId));

            var decals = _sDecal.GetDecalsIntersecting(Grid, new Box2(-10, -10, 10, 10)).Select(entry => (entry.Decal.Coordinates, entry.Decal.ZIndex));
            Assert.That(decals, Is.EquivalentTo(new (Vector2, int)[] { (Source, 1), (target, 2) }));

            foreach (var (cable, isCovered) in new[] { (covered, true), (uncovered, false) })
            {
                Assert.That(SComp<SubFloorHideComponent>(cable).IsUnderCover, Is.EqualTo(isCovered), "A cable is wrongly shown or hidden.");
                Assert.That(CComp<SubFloorHideComponent>(ToClientUid(cable)).IsUnderCover, Is.EqualTo(isCovered), "A cable is wrongly shown or hidden for the player.");
            }

            Assert.That(IsSmoothed(target), Is.True, "Other walls don't join up with the wall.");
            Assert.That(IsSmoothed(Source), Is.False, "Other walls still join up with where the wall was.");
        }
    }

    private INodeGroup? GetGroup(EntityUid cable)
    {
        return SComp<NodeContainerComponent>(cable).Nodes.Values.Single().NodeGroup;
    }

    private bool IsSmoothed(Vector2i tile)
    {
        var chunks = CComp<IconSmoothGridComponent>(TestMap!.CGridUid).Chunks;
        return chunks.TryGetValue(SharedMapSystem.GetChunkIndices(tile, MapGridComponent.DefaultChunkSize), out var chunk) &&
               chunk.TryGetTileCache(SharedMapSystem.GetChunkRelative(tile, MapGridComponent.DefaultChunkSize), out _);
    }

    [Test]
    [Description("Where the selection lands, a wall replaces a wall, other things stay, and empty tiles don't remove anything.")]
    public async Task LandingOnOtherThings()
    {
        await CreateGrid();
        await Server.WaitPost(() => _sMap.SetTile(Grid, Source + Offset, new Tile(_sTiles[Plating].TileId)));

        EntityUid wall = default, oldWall = default, cable = default;
        await Server.WaitPost(() =>
        {
            wall = SpawnOn(ReinforcedWall, Source);
            oldWall = SpawnOn(Wall, Source + Offset);
            cable = SpawnOn(PowerCable, Source + Offset);
            _sMap.SetTile(Grid, Source + Offset + Vector2i.Right, new Tile(_sTiles[Plating].TileId));

            // Covers the empty tile to the right as well.
            var box = new ESSelectionBox(Grid, Source + new Vector2(0.1f), Source + new Vector2(1.9f, 0.9f), Angle.Zero);
            _sSelection.Move(box, _sSelection.SelectEntities(box), new ESLine(Grid, Vector2.Zero, Offset));
        });
        await Server.WaitRunTicks(1);

        await Server.WaitAssertion(() =>
        {
            AssertAnchoredAt(wall, Source + Offset);
            AssertAnchoredAt(cable, Source + Offset);
            using (Assert.EnterMultipleScope())
            {
                Assert.That(SEntMan.EntityExists(oldWall), Is.False, "Two walls are on the same tile.");
                Assert.That(_sMap.GetTileRef(Grid, Source + Offset + Vector2i.Right).Tile.IsEmpty, Is.False, "An empty tile in the selection removed a tile.");
            }
        });
    }

    [Test]
    [Description("Only the grid the box was started on moves, so a docked shuttle under the same box stays as it is.")]
    public async Task LeavesOtherGridsAlone()
    {
        await CreateGrid();
        Entity<MapGridComponent> shuttle = default;
        EntityUid wall = default, cable = default;
        await Server.WaitPost(() =>
        {
            wall = SpawnOn(Wall, Source);
            shuttle = _sMap.CreateGridEntity(TestMap!.MapId);
            _sTransform.SetLocalPosition(shuttle, Source + Vector2i.Right);
            _sMap.SetTile(shuttle, Vector2i.Zero, new Tile(_sTiles[Plating].TileId));
            cable = SSpawnAtPosition(PowerCable, _sMap.GridTileToLocal(shuttle, shuttle, Vector2i.Zero));
        });
        await Server.WaitRunTicks(1);

        await Server.WaitAssertion(() =>
        {
            var box = new ESSelectionBox(Grid, Source + new Vector2(0.1f), Source + new Vector2(1.9f, 0.9f), Angle.Zero);
            var selected = _sSelection.SelectEntities(box);
            Assert.That(selected, Has.Member(cable), $"Only selected {string.Join(", ", selected.Select(uid => SToPrettyString(uid)))}.");
            _sSelection.Move(box, selected, new ESLine(Grid, Vector2.Zero, Offset));

            AssertAnchoredAt(wall, Source + Offset);
            Assert.That(_sMap.IsAnchored(shuttle, Vector2i.Zero, cable), Is.True, "The shuttle's cable was moved.");
        });
    }

    [Test]
    [Description("A dragged selection only moves once it is placed, by all drags together, and cancelling leaves everything where it was.")]
    public async Task MovesOnlyWhenPlaced()
    {
        await CreateGrid();
        var player = ServerSession!.AttachedEntity!.Value;
        EntityUid wall = default;
        await Server.WaitPost(() => wall = SpawnOn(Wall, Source));
        await Client.WaitPost(() => _cSelection.SetSelecting(true));
        await Pair.RunTicksSync(5);

        await Client.WaitPost(() =>
        {
            CEntMan.RaisePredictiveEvent(new ESMappingStartSelectionMessage(At(Source + new Vector2(0.1f)), Angle.Zero));
            CEntMan.RaisePredictiveEvent(new ESMappingMidSelectionMessage(At(Source + new Vector2(0.9f))));
            CEntMan.RaisePredictiveEvent(new ESMappingStopSelectionMessage());
        });
        await Pair.RunTicksSync(5);
        var mapper = SComp<ESMapperComponent>(player);
        Assume.That(mapper.ActiveEntitySelection, Is.EquivalentTo(new[] { wall }));

        await DragBy(Offset);
        Assert.That(mapper.SelectionState, Is.TypeOf<ESSelectionState.Placing>(), "Letting go didn't keep the preview.");
        AssertAnchoredAt(wall, Source);

        await Client.WaitAssertion(() => Assert.That(_cSelection.CancelSelection(), Is.True));
        await Pair.RunTicksSync(5);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(mapper.SelectionState, Is.TypeOf<ESSelectionState.Idle>(), "Cancelling didn't drop the preview.");
            Assert.That(mapper.ActiveEntitySelection, Is.EquivalentTo(new[] { wall }), "Cancelling the preview dropped the selection too.");
        }

        AssertAnchoredAt(wall, Source);

        await DragBy(Offset);
        await DragBy(Vector2i.Right);
        AssertAnchoredAt(wall, Source);

        await Client.WaitAssertion(() => Assert.That(_cSelection.PlaceSelection(), Is.True, "There was nothing to place."));
        await Pair.RunTicksSync(5);
        var target = Source + Offset + Vector2i.Right;
        AssertAnchoredAt(wall, target);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(_sMap.GetTileRef(Grid, target).Tile.TypeId, Is.EqualTo(_sTiles[Steel].TileId));
            Assert.That(_sMap.GetTileRef(Grid, Source).Tile.IsEmpty, Is.True, "The old tile is still there.");
            Assert.That(mapper.SelectionState, Is.TypeOf<ESSelectionState.Idle>());
        }

        await Client.WaitAssertion(() => Assert.That(_cSelection.PlaceSelection(), Is.False, "It could be placed twice."));
    }

    private NetCoordinates At(Vector2 position)
    {
        return new NetCoordinates(CEntMan.GetNetEntity(TestMap!.CGridUid), position);
    }

    /// What the client sends while the selection is dragged and let go.
    private async Task DragBy(Vector2 offset)
    {
        await Client.WaitPost(() =>
        {
            CEntMan.RaisePredictiveEvent(new ESMappingStartMovingMessage(At(Vector2.Zero)));
            CEntMan.RaisePredictiveEvent(new ESMappingMidMovingMessage(At(offset)));
            CEntMan.RaisePredictiveEvent(new ESMappingStopMovingMessage());
        });
        await Pair.RunTicksSync(5);
    }

    [Test]
    [Description("Losing the mapping permission stops the select tool, and it can't be started without it.")]
    public async Task SelectingNeedsPermission()
    {
        var player = ServerSession!.AttachedEntity!.Value;
        await Client.WaitPost(() => _cSelection.SetSelecting(true));
        await Pair.RunTicksSync(5);
        Assert.That(player, Has.Comp<ESMapperComponent>(Server), "An admin couldn't select.");

        await Server.WaitPost(() => _sAdmin.DeAdmin(ServerSession!));
        await Pair.RunTicksSync(5);
        Assert.That(player, Has.No.Comp<ESMapperComponent>(Server), "The tool stayed on.");

        await Client.WaitPost(() => _cSelection.SetSelecting(true));
        await Pair.RunTicksSync(5);
        Assert.That(player, Has.No.Comp<ESMapperComponent>(Server), "The tool started without permission.");
    }
}
