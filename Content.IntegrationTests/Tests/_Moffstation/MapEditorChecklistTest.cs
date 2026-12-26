#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server._Moffstation.Mapping.Checklist;
using Content.Server._Moffstation.Rooms;
using Content.Server.Atmos.EntitySystems;
using Content.Server.Construction.Commands;
using Content.Shared._Moffstation.Mapping;
using Content.Shared._Moffstation.Rooms;
using Content.Shared.Access;
using Content.Shared.Access.Components;
using Content.Shared.Access.Systems;
using Content.Shared.Atmos;
using Content.Shared.Atmos.Components;
using Content.Shared.Maps;
using Content.Shared.Roles;
using Content.Shared.Station.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._Moffstation;

[TestOf(typeof(ServerMapEditorChecklistSystem))]
public sealed class MapEditorChecklistTest : GameTest
{
    private const string TestAccess = "MapEditorChecklistTestAccess";
    private const string TestBoard = "MapEditorChecklistTestBoard";
    private const string TestDoor = "MapEditorChecklistTestDoor";
    private const string TestLocker = "MapEditorChecklistTestLocker";
    private const string TestRoom = "MapEditorChecklistTestRoom";
    private const string TestSharedBoard = "MapEditorChecklistTestSharedBoard";
    private const string TestSharedDoor = "MapEditorChecklistTestSharedDoor";
    private const string TestTask = "map-editor-check-air-name";

    [TestPrototypes]
    private const string Prototypes = $@"
- type: accessLevel
  id: {TestAccess}

- type: entity
  parent: DoorElectronics
  id: {TestBoard}
  components:
  - type: AccessReader
    access: [ [ {TestAccess} ] ]

- type: entity
  parent: Airlock
  id: {TestDoor}
  components:
  - type: ContainerFill
    containers:
      board: [ {TestBoard} ]

- type: entity
  parent: DoorElectronics
  id: {TestSharedBoard}
  components:
  - type: AccessReader
    access: [ [ {TestAccess} ], [ Medical ] ]

- type: entity
  parent: Airlock
  id: {TestSharedDoor}
  components:
  - type: ContainerFill
    containers:
      board: [ {TestSharedBoard} ]

- type: entity
  abstract: true
  parent: LockerSteel
  id: Base{TestLocker}

- type: entity
  parent: Base{TestLocker}
  id: {TestLocker}

- type: roomType
  abstract: true
  id: Base{TestRoom}
  requirements:
  - entities: [ AirAlarm ]

- type: roomType
  parent: Base{TestRoom}
  id: {TestRoom}
  access: [ {TestAccess} ]
  doorAccess: [ {TestAccess} ]
  requirements:
  - entities: [ LockerSteel ]
    min: 0
    perJob:
      Chemist: 1
  - manual: {TestTask}
";

    private static readonly ProtoId<MappingChecklistPrototype> Station = "Station";
    private static readonly ProtoId<MappingChecklistPrototype> Shuttle = "Shuttle";
    private static readonly ProtoId<JobPrototype> Chemist = "Chemist";
    private static readonly ProtoId<AccessLevelPrototype> Medical = "Medical";
    private static readonly ProtoId<ContentTileDefinition> Plating = "Plating";
    private static readonly ProtoId<ContentTileDefinition> Steel = "FloorSteel";

    private static readonly EntProtoId Wall = "WallSolid";
    private static readonly EntProtoId Locker = "LockerSteel";
    private static readonly EntProtoId AirAlarm = "AirAlarm";
    private static readonly EntProtoId PublicDoor = "AirlockGlass";
    private static readonly EntProtoId Apc = "APCBasic";
    private static readonly EntProtoId DeviceCable = "CableApcExtension";
    private static readonly EntProtoId Light = "PoweredSmallLight";
    private static readonly EntProtoId Spawner = "MoffStandardLawBoardSpawner";
    private static readonly EntProtoId VacuumMarker = "AtmosFixBlockerMarker";

    private const int Size = 7;
    private static readonly Vector2i Center = new(3, 3);
    private static readonly Vector2i Doorway = new(6, 3);
    private static readonly Vector2i NorthWall = new(3, 6);

    [SidedDependency(Side.Server)] private AccessReaderSystem _sAccess = null!;
    [SidedDependency(Side.Server)] private AtmosphereSystem _sAtmosphere = null!;
    [SidedDependency(Side.Server)] private ITileDefinitionManager _sTiles = null!;
    [SidedDependency(Side.Server)] private RoomSystem _sRoom = null!;
    [SidedDependency(Side.Server)] private ServerMapEditorChecklistSystem _sChecklist = null!;
    [SidedDependency(Side.Server)] private SharedMapSystem _sMap = null!;
    [SidedDependency(Side.Server)] private SharedTransformSystem _sTransform = null!;

    private Entity<MapGridComponent> Grid => TestMap!.Grid;

    private EntityUid Place(EntProtoId id, Vector2i tile)
    {
        return SSpawnAtPosition(id, _sMap.GridTileToLocal(Grid, Grid, tile));
    }

    /// A closed room with air in it, on a map that isn't initialized, like the ones people map on.
    private async Task CreateRoom(params Vector2i[] doorways)
    {
        await Pair.CreateTestMap(false);
        await Server.WaitPost(() =>
        {
            for (var x = 0; x < Size; x++)
            {
                for (var y = 0; y < Size; y++)
                {
                    var tile = new Vector2i(x, y);
                    var isEdge = x is 0 or Size - 1 || y is 0 or Size - 1;
                    _sMap.SetTile(Grid, tile, new Tile(_sTiles[isEdge ? Plating : Steel].TileId));
                    if (isEdge && !doorways.Contains(tile))
                        Place(Wall, tile);
                }
            }

            SEntMan.EnsureComponent<GridAtmosphereComponent>(Grid);
            FixAir();
        });
    }

    private void FixAir()
    {
        _sAtmosphere.RebuildGridAtmosphere((Grid, SComp<GridAtmosphereComponent>(Grid), Grid));
    }

    private List<MapEditorSection> Check(ProtoId<MappingChecklistPrototype> checklist, params (ProtoId<JobPrototype>, int)[] slots)
    {
        var context = _sChecklist.CreateContext(Grid, null, null, slots.ToDictionary());
        return _sChecklist.Check(context, SProtoMan.Index(checklist));
    }

    private string[] Find<T>(ProtoId<MappingChecklistPrototype> checklist, params (ProtoId<JobPrototype>, int)[] slots) where T : MappingCheck
    {
        var index = SProtoMan.Index(checklist).Checks.FindIndex(check => check is T);
        return Check(checklist, slots)[index].Problems.Select(problem => $"{problem.Text} {problem.Count}").ToArray();
    }

    [Test]
    [Description("A finished room has nothing wrong with it.")]
    public async Task NoFalseAlarms()
    {
        await CreateRoom(Doorway);
        await Server.WaitPost(() =>
        {
            _sTransform.SetLocalRotation(Place(TestDoor, Doorway), Angle.FromDegrees(90));
            _sMap.SetTile(Grid, Doorway + Vector2i.Right, new Tile(_sTiles[Plating].TileId));
            Place(Wall, Doorway + Vector2i.Right);
            Place(Apc, NorthWall);
            Place(DeviceCable, NorthWall);
            Place(DeviceCable, Center);
            Place("CableMV", NorthWall);
            Place(Light, NorthWall + Vector2i.Down);
            Place(Locker, Center);
            FixAir();
        });
        await RunTicksSync(5);

        await Server.WaitAssertion(() =>
        {
            var wrong = Check(Shuttle)
                .Take(SProtoMan.Index(Shuttle).Checks.Count)
                .SelectMany(section => section.Problems.Select(problem => $"{section.Name}: {problem.Text}"));
            Assert.That(wrong, Is.Empty);
        });
    }

    [Test]
    [Description("Each check finds the mistake it is for.")]
    public async Task FindsMistakes()
    {
        await CreateRoom(Doorway);
        await Server.WaitPost(() =>
        {
            _sMap.SetTile(Grid, new Vector2i(0, 3), new Tile(_sTiles[Steel].TileId));
            _sTransform.SetLocalRotation(Place(Wall, new Vector2i(1, 5)), Angle.FromDegrees(90));
            Place("CableHV", new Vector2i(0, 1));
            Place(Apc, NorthWall);
            Place("SignalButton", new Vector2i(1, 6));
            Place(AirAlarm, new Vector2i(2, 6));
            Place(Light, new Vector2i(1, 1));
            Place("SurveillanceCameraEngineering", new Vector2i(5, 5));
            Place(Locker, Center);
            Place(Locker, Center);
            Place("NukeDisk", Center);
            _sTransform.Unanchor(Place("Grille", new Vector2i(4, 4)));
            Place(PublicDoor, Doorway);
            Place("DefaultStationBeaconChemistry", Doorway);
            SSpawnAtPosition(Locker, new EntityCoordinates(TestMap!.MapUid, 50, 50));
            _sAtmosphere.GetTileMixture(Grid.Owner, TestMap.MapUid, new Vector2i(2, 2), true)?.Clear();
        });
        await RunTicksSync(5);

        await Server.WaitAssertion(() =>
        {
            using (Assert.EnterMultipleScope())
            {
                Assert.That(Find<AirCheck>(Station), Is.EqualTo(new[] { "Tile without the right air 1" }));
                Assert.That(Find<WallPlatingCheck>(Station), Has.Length.EqualTo(1));
                Assert.That(Find<WallSubFloorCheck>(Station), Is.EqualTo(new[] { "HV power cable 1" }));
                Assert.That(Find<RotationCheck>(Station), Is.EqualTo(new[] { "solid wall 1" }));
                Assert.That(Find<PowerCableCheck>(Station), Has.Length.EqualTo(2));
                Assert.That(Find<PowerReceiverCheck>(Station), Does.Contain("small light 1"));
                Assert.That(Find<DeviceLinkCheck>(Station), Is.EqualTo(new[] { "signal button 1" }));
                Assert.That(Find<AlarmCheck>(Station), Is.EqualTo(new[] { "air alarm 1" }));
                Assert.That(Find<CameraCheck>(Station), Has.Length.EqualTo(1));
                Assert.That(Find<ForbiddenEntityCheck>(Station), Has.Length.EqualTo(1));
                Assert.That(Find<LooseCheck>(Station), Is.EqualTo(new[] { "grille 1" }));
                Assert.That(Find<FloatingCheck>(Station), Has.Length.EqualTo(1));
                Assert.That(Find<SpaceDoorCheck>(Station), Has.Length.EqualTo(1));
                Assert.That(Find<BeaconCheck>(Station), Has.Length.EqualTo(1));
                Assert.That(Find<UnknownRoomCheck>(Station), Has.Length.EqualTo(1));
                Assert.That(Find<DockCheck>(Station), Has.Length.EqualTo(2));
                Assert.That(Find<StationCheck>(Station), Has.Length.EqualTo(1));
                Assert.That(Find<MapInitializedCheck>(Station), Is.Empty);
            }
        });
    }

    [Test]
    [Description("Two of the same thing on one tile are found, but not if they face different ways or are spawners.")]
    public async Task Duplicates()
    {
        await CreateRoom();
        await Server.WaitAssertion(() =>
        {
            Place(Light, Center);
            var other = Place(Light, Center);
            Assert.That(Find<DuplicateCheck>(Station), Has.Length.EqualTo(1));

            _sTransform.SetLocalRotation(other, Angle.FromDegrees(90));
            Place(Spawner, Center);
            Place(Spawner, Center);
            Assert.That(Find<DuplicateCheck>(Station), Is.Empty);
        });
    }

    [Test]
    [Description("A door that doesn't line up with its walls is left to the alignment check, and one that does isn't turned by fixrotations.")]
    public async Task Doors()
    {
        await CreateRoom(Doorway);
        await Server.WaitAssertion(() =>
        {
            var door = Place(TestDoor, Doorway);
            using (Assert.EnterMultipleScope())
            {
                Assert.That(Find<AlignmentCheck>(Station), Has.Length.EqualTo(1));
                Assert.That(Find<RotationCheck>(Station), Is.Empty);
            }

            _sTransform.SetLocalRotation(door, Angle.FromDegrees(90));
            using (Assert.EnterMultipleScope())
            {
                Assert.That(Find<AlignmentCheck>(Station), Is.Empty);
                Assert.That(FixRotationsCommand.HasFixedRotation(door, SEntMan), Is.False);
            }
        });
    }

    [Test]
    [Description("A grid without an atmosphere is found.")]
    public async Task MissingAtmosphere()
    {
        await CreateRoom();
        await Server.WaitAssertion(() =>
        {
            Assert.That(Find<MissingAtmosphereCheck>(Station), Is.Empty);
            SEntMan.RemoveComponent<GridAtmosphereComponent>(Grid);
            Assert.That(Find<MissingAtmosphereCheck>(Station), Has.Length.EqualTo(1));
        });
    }

    [Test]
    [Description("The air check agrees with fixgridatmos about marked tiles and new tiles.")]
    public async Task AirMatchesFixGridAtmos()
    {
        await CreateRoom();
        await Server.WaitAssertion(() =>
        {
            Place(VacuumMarker, Center);
            Assert.That(Find<AirCheck>(Station), Has.Length.EqualTo(1), "A marked tile kept normal air.");

            FixAir();
            Assert.That(Find<AirCheck>(Station), Is.Empty);

            _sMap.SetTile(Grid, new Vector2i(20, 20), new Tile(_sTiles[Steel].TileId));
            Assert.That(Find<AirCheck>(Station), Has.Length.EqualTo(1), "A new tile without air wasn't found.");
        });
    }

    [Test]
    [Description("A room with a gap in its wall is found, but not bare plating outside or a ruin marked to have no air.")]
    public async Task OpenRooms()
    {
        await CreateRoom(Doorway);
        await Server.WaitAssertion(() =>
        {
            _sMap.SetTile(Grid, new Vector2i(20, 20), new Tile(_sTiles[Plating].TileId));
            var ruin = new Vector2i(30, 30);
            _sMap.SetTile(Grid, ruin, new Tile(_sTiles[Steel].TileId));
            Place(VacuumMarker, ruin);
            Assert.That(Find<OpenRoomCheck>(Station), Has.Length.EqualTo(1));

            Place(Wall, Doorway);
            Assert.That(Find<OpenRoomCheck>(Station), Is.Empty);
        });
    }

    [Test]
    [Description("Jobs without a spawn point are found, and one with too few is only a warning.")]
    public async Task SpawnPoints()
    {
        await CreateRoom();
        await Server.WaitAssertion(() =>
        {
            Assert.That(Find<SpawnPointCheck>(Station, (Chemist, 2)), Has.Length.EqualTo(2));

            Place("SpawnPointLatejoin", Center);
            Place("SpawnPointChemist", Center);
            var index = SProtoMan.Index(Station).Checks.FindIndex(check => check is SpawnPointCheck);
            var problems = Check(Station, (Chemist, 2))[index].Problems;
            Assert.That(problems.Select(problem => problem.Optional), Is.EqualTo(new[] { true }));

            Assert.That(Find<SpawnPointCheck>(Station, (Chemist, 1)), Is.Empty);
        });
    }

    [Test]
    [Description("The station grid needs an ID that the map prototype knows.")]
    public async Task StationIds()
    {
        await CreateRoom();
        await Server.WaitAssertion(() =>
        {
            var map = SProtoMan.EnumeratePrototypes<GameMapPrototype>().First(proto => proto.Stations.Count == 1);
            var check = SProtoMan.Index(Station).Checks.OfType<StationCheck>().Single();
            var context = _sChecklist.CreateContext(Grid, map, null, []);
            _sChecklist.Check(context, SProtoMan.Index(Station));

            var station = SEntMan.AddComponent<BecomesStationComponent>(Grid);
#pragma warning disable RA0002
            station.Id = "Wrong";
            Assert.That(check.Run(context).Count(), Is.EqualTo(1));

            station.Id = map.Stations.Keys.Single();
            Assert.That(check.Run(context), Is.Empty);
#pragma warning restore RA0002
        });
    }

    [Test]
    [Description("A room is recognized by its door before the map is initialized, and lists what it and its parent type are missing.")]
    public async Task RoomRequirements()
    {
        await CreateRoom(Doorway);
        await Server.WaitAssertion(() =>
        {
            Place(TestDoor, Doorway);
            Place(Locker, Center);
            Assert.That(_sRoom.GetRoom(Grid.AsNullable(), Center)?.Type?.Id, Is.EqualTo(TestRoom));

            // Two lockers are needed and there is one, and the alarm from the parent is missing.
            var room = Check(Shuttle, (Chemist, 2)).Last();
            using (Assert.EnterMultipleScope())
            {
                Assert.That(room.Name, Is.EqualTo(TestRoom));
                Assert.That(room.Problems, Has.Count.EqualTo(2));
                Assert.That(room.Tasks.Select(task => task.Done), Is.EqualTo(new[] { false }));
            }

            Place(TestLocker, new Vector2i(2, 2));
            Place(AirAlarm, NorthWall);
            Assert.That(Check(Shuttle, (Chemist, 2)).Last().Problems, Is.Empty);
        });
    }

    [Test]
    [Description("Doors that let in people who don't belong in the room are found, and so is access that does nothing.")]
    public async Task DoorAccess()
    {
        var second = new Vector2i(3, 0);
        await CreateRoom(Doorway, second);
        await Server.WaitAssertion(() =>
        {
            var type = SProtoMan.Index<RoomTypePrototype>(TestRoom);
            var door = Place(TestDoor, Doorway);
            Assert.That(_sRoom.GetAccess(door).Single(), Is.EquivalentTo(type.DoorAccess));

            _sAccess.TrySetAccesses((door, SComp<AccessReaderComponent>(door)), new List<ProtoId<AccessLevelPrototype>> { Medical });
            using (Assert.EnterMultipleScope())
            {
                Assert.That(Find<DoorAccessCheck>(Station), Has.Length.EqualTo(1));
                Assert.That(_sRoom.GetAccess(door).Single(), Is.EquivalentTo(type.DoorAccess));
            }

            Place(TestSharedDoor, second);
            var problems = Check(Shuttle).Last(section => section.Name == TestRoom).Problems;
            Assert.That(problems.Select(problem => problem.Text), Has.One.Contains("don't belong here"));

            _sMap.InitializeMap(TestMap!.MapId);
            using (Assert.EnterMultipleScope())
            {
                Assert.That(_sRoom.GetAccess(door).Single(), Is.EquivalentTo(type.DoorAccess), "Access set while mapping was used after all.");
                Assert.That(Find<MapInitializedCheck>(Station), Has.Length.EqualTo(1));
            }
        });
    }
}
