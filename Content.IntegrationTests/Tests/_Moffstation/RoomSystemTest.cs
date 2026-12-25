#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server._Moffstation.Rooms;
using Content.Shared._Moffstation.Rooms;
using Content.Shared.Doors.Components;
using Content.Shared.Doors.Systems;
using Content.Shared.Pinpointer;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._Moffstation;

[TestOf(typeof(RoomSystem))]
public sealed class RoomSystemTest : GameTest
{
    private const string Wall = "WallSolid";
    private const string ChemistryAirlock = "AirlockChemistryLocked";
    private const string PublicAirlock = "AirlockGlass";
    private const string ChemistryWindoor = "WindoorChemistryLocked";
    private const string Firelock = "Firelock";
    private const string Fan = "AtmosDeviceFanTiny";
    private const string EnergyGate = "EnergyGateGenpopEnter";
    private const string SmartFridge = "SmartFridge";
    private const string ChemistryBeacon = "DefaultStationBeaconChemistry";
    private const string SurgeryBeacon = "DefaultStationBeaconSurgery";
    private const string Item = "Crowbar";
    private const string Locker = "LockerSteel";

    private static readonly ProtoId<RoomTypePrototype> Chemistry = "Chemistry";
    private static readonly ProtoId<RoomTypePrototype> Surgery = "Surgery";

    // Markers for "any beacon", which say nothing about the room they are in.
    private static readonly HashSet<string> GenericBeacons =
    [
        "BaseStationBeacon",
        "TeleportStationBeacon",
        "DefaultStationBeacon",
        "DefaultStationBeaconUnanchored",
    ];

    // The room is a 5x5 square with walls around a 3x3 floor.
    private const int RoomSize = 5;
    private static readonly Vector2i Center = new(2, 2);
    private static readonly Vector2i EastDoor = new(4, 2);
    private static readonly Vector2i WestDoor = new(0, 2);

    [SidedDependency(Side.Server)] private RoomSystem _sRoom = null!;
    [SidedDependency(Side.Server)] private SharedContainerSystem _sContainer = null!;
    [SidedDependency(Side.Server)] private SharedDoorSystem _sDoor = null!;
    [SidedDependency(Side.Server)] private SharedMapSystem _sMap = null!;
    [SidedDependency(Side.Server)] private SharedTransformSystem _sTransform = null!;

    private EntityCoordinates At(Vector2i tile)
    {
        return new EntityCoordinates(TestMap!.Grid, tile.X + 0.5f, tile.Y + 0.5f);
    }

    private EntityUid Place(string id, Vector2i tile)
    {
        return SSpawnAtPosition(id, At(tile));
    }

    private void BuildRoom(params Vector2i[] doorways)
    {
        for (var x = 0; x < RoomSize; x++)
        {
            for (var y = 0; y < RoomSize; y++)
            {
                var tile = new Vector2i(x, y);
                _sMap.SetTile(TestMap!.Grid, tile, TestMap.Tile.Tile);

                if (x is 0 or RoomSize - 1 || y is 0 or RoomSize - 1)
                {
                    if (!doorways.Contains(tile))
                        Place(Wall, tile);
                }
            }
        }
    }

    [Test]
    [Description("A closed room has its floor tiles, door and beacon type, even with a fan in the doorway or the door open.")]
    public async Task ClosedRoom()
    {
        await CreateTestMap();
        await Server.WaitPost(() => BuildRoom(EastDoor));
        var door = await SpawnAtPosition(ChemistryAirlock, At(EastDoor));
        var beacon = await SpawnAtPosition(SurgeryBeacon, At(Center));

        await Server.WaitAssertion(() =>
        {
            AssertRoom();
            Place(Fan, EastDoor);
            AssertRoom();
            Assert.That(_sRoom.GetRoom(At(EastDoor)), Is.Null, "A doorway was treated as part of a room.");
            _sDoor.StartOpening(door);
        });

        await RunSeconds(2);

        await Server.WaitAssertion(() =>
        {
            Assume.That(SComp<DoorComponent>(door).State, Is.EqualTo(DoorState.Open));
            AssertRoom();
        });

        return;

        void AssertRoom()
        {
            var room = _sRoom.GetRoom(At(Center));
            Assert.That(room, Is.Not.Null, "No room was found.");
            using (Assert.EnterMultipleScope())
            {
                Assert.That(room.Tiles, Has.Count.EqualTo(9));
                Assert.That(room.Doors, Is.EquivalentTo(new[] { door }));
                Assert.That(room.Beacons.Select(ent => ent.Owner), Is.EquivalentTo(new[] { beacon }));
                Assert.That(room.Type, Is.EqualTo(Surgery));
            }
        }
    }

    [Test]
    [Description("Doors, turnstiles and airtight machines split a room in two, but lone firelocks do not.")]
    [TestCase(Firelock, 9, 0)]
    [TestCase(ChemistryWindoor, 3, 3)]
    [TestCase(EnergyGate, 3, 3)]
    [TestCase(SmartFridge, 3, 0)]
    public async Task Dividers(string divider, int tiles, int doors)
    {
        await CreateTestMap();

        await Server.WaitAssertion(() =>
        {
            BuildRoom();
            for (var x = 1; x < RoomSize - 1; x++)
            {
                Place(divider, new Vector2i(x, Center.Y));
            }

            var room = _sRoom.GetRoom(At(new Vector2i(Center.X, 1)));
            Assert.That(room, Is.Not.Null, "No room was found.");
            using (Assert.EnterMultipleScope())
            {
                Assert.That(room.Tiles, Has.Count.EqualTo(tiles));
                Assert.That(room.Doors, Has.Count.EqualTo(doors));
            }
        });
    }

    [Test]
    [Description("An area with a gap leading to space is not a room.")]
    public async Task OpenToSpace()
    {
        await CreateTestMap();

        await Server.WaitAssertion(() =>
        {
            BuildRoom(EastDoor);
            Assert.That(_sRoom.GetRoom(At(Center)), Is.Null);
        });
    }

    [Test]
    [Description("Listing a room's entities reflects who is inside at that moment, without its walls and doors.")]
    public async Task Entities()
    {
        await CreateTestMap();

        await Server.WaitAssertion(() =>
        {
            BuildRoom(EastDoor);
            Place(ChemistryAirlock, EastDoor);
            var loose = Place(Item, Center);
            var locker = Place(Locker, new Vector2i(1, 1));
            var stored = Place(Item, new Vector2i(1, 1));
            var container = _sContainer.EnsureContainer<Container>(locker, "room-test");
            Assume.That(_sContainer.Insert(stored, container));

            var room = _sRoom.GetRoom(At(Center));
            Assert.That(room, Is.Not.Null, "No room was found.");
            using (Assert.EnterMultipleScope())
            {
                Assert.That(_sRoom.GetEntities(room), Is.EquivalentTo(new[] { loose, locker }));
                Assert.That(_sRoom.GetEntities(room, LookupFlags.All), Does.Contain(stored));
            }

            _sTransform.SetCoordinates(loose, At(EastDoor));
            Assert.That(_sRoom.GetEntities(room), Is.EquivalentTo(new[] { locker }));
        });
    }

    [Test]
    [Description("Doors settle which of two beacons names the room.")]
    public async Task DoorsBreakBeaconTie()
    {
        await CreateTestMap();

        await Server.WaitAssertion(() =>
        {
            BuildRoom(EastDoor);
            Place(ChemistryAirlock, EastDoor);
            Place(SurgeryBeacon, Center);
            Place(ChemistryBeacon, new Vector2i(1, 1));

            Assert.That(_sRoom.GetRoom(At(Center))?.Type, Is.EqualTo(Chemistry));
        });
    }

    [Test]
    [Description("Without a beacon, a room is named by its doors only if all of them agree.")]
    public async Task DoorsWithoutBeacon()
    {
        await CreateTestMap();

        await Server.WaitAssertion(() =>
        {
            BuildRoom(EastDoor, WestDoor);
            Place(ChemistryAirlock, EastDoor);
            var west = Place(ChemistryAirlock, WestDoor);
            Assert.That(_sRoom.GetRoom(At(Center))?.Type, Is.EqualTo(Chemistry));

            SDeleteNow(west);
            Place(PublicAirlock, WestDoor);
            var room = _sRoom.GetRoom(At(Center));
            Assert.That(room, Is.Not.Null, "No room was found.");
            Assert.That(room.Type, Is.Null, "A room with a public door was named after its other door.");
        });
    }

    [Test]
    [Description("Every specific station beacon marks exactly one room type, and no access level suggests two.")]
    public void RoomTypesCoverBeacons()
    {
        var types = SProtoMan.EnumeratePrototypes<RoomTypePrototype>().ToList();
        var marked = types.SelectMany(type => type.Beacons).Select(id => id.Id);
        var beacons = Pair.GetPrototypesWithComponent<ConfigurableNavMapBeaconComponent>(GenericBeacons)
            .Select(entry => entry.Item1.ID);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(marked, Is.EquivalentTo(beacons));
            Assert.That(types.SelectMany(type => type.Access), Is.Unique);
        }
    }
}
