#nullable enable
using System.IO;
using System.Linq;
using System.Numerics;
using Content.Client._Moffstation.Mapping;
using Content.Client.Gameplay;
using Content.Client.UserInterface.Screens;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.IntegrationTests.NUnit.Constraints;
using Content.IntegrationTests.Utility;
using Content.Server._Moffstation.Mapping;
using Content.Server._Moffstation.Mapping.Checklist;
using Content.Server.Administration.Managers;
using Content.Shared._ES.Mapping;
using Content.Shared._Moffstation.Mapping;
using Content.Shared.Input;
using Robust.Client.Input;
using Robust.Client.Placement;
using Robust.Client.State;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.CustomControls;
using Robust.Shared.EntitySerialization.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Input;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Utility;

namespace Content.IntegrationTests.Tests._Moffstation;

[TestOf(typeof(MapEditorState))]
public sealed class MapEditorTest : GameTest
{
    public override PoolSettings PoolSettings => new()
    {
        Connected = true,
        Dirty = true,
        DummyTicker = false,
    };

    [SidedDependency(Side.Client)] private PlacementSystem _cPlacement = null!;
    [SidedDependency(Side.Client)] private IStateManager _cState = null!;
    [SidedDependency(Side.Client)] private IUserInterfaceManager _cUi = null!;
    [SidedDependency(Side.Client)] private IInputManager _cInput = null!;
    [SidedDependency(Side.Client)] private ClientMapEditorChecklistSystem _cChecklist = null!;
    [SidedDependency(Side.Client)] private ClientMapEditorFileSystem _cFiles = null!;
    [SidedDependency(Side.Server)] private ServerMapEditorFileSystem _sFiles = null!;
    [SidedDependency(Side.Server)] private IAdminManager _sAdmin = null!;
    [SidedDependency(Side.Server)] private MapLoaderSystem _sLoader = null!;
    [SidedDependency(Side.Server)] private SharedMapSystem _sMap = null!;
    [SidedDependency(Side.Server)] private SharedTransformSystem _sTransform = null!;

    private const string GridPath = "/Maps/Shuttles/cargo.yml";

    private MapEditorScreen Screen => (MapEditorScreen) _cUi.ActiveScreen!;

    private async Task OpenEditor()
    {
        await Client.WaitPost(() => _cState.RequestStateChange<MapEditorState>());
        await Client.WaitRunTicks(5);
    }

    private async Task Click(Control control)
    {
        foreach (var state in new[] { BoundKeyState.Down, BoundKeyState.Up })
        {
            var center = new ScreenCoordinates(control.GlobalPixelPosition + control.PixelSize / 2, control.Window?.Id ?? default);
            var args = new GUIBoundKeyEventArgs(EngineKeyFunctions.UIClick, state, center, default, control.Size / 2, control.PixelSize / 2);
            await Client.DoGuiEvent(control, args);
            await Client.WaitRunTicks(1);
        }
    }

    [Test]
    [Description("The editor opens with entities, tiles and decals listed, and gives the normal screen back when left.")]
    public async Task OpenAndClose()
    {
        await OpenEditor();

        await Client.WaitAssertion(() =>
        {
            Assert.That(_cState.CurrentState, Is.TypeOf<MapEditorState>());
            Assert.That(_cUi.ActiveScreen, Is.TypeOf<MapEditorScreen>());

            using (Assert.EnterMultipleScope())
            {
                Assert.That(SearchCount(Screen.Entities), Is.GreaterThan(0), "No entities were listed.");
                Assert.That(SearchCount(Screen.Tiles), Is.GreaterThan(0), "No tiles were listed.");
                Assert.That(SearchCount(Screen.Decals), Is.GreaterThan(0), "No decals were listed.");
            }

            _cState.RequestStateChange<GameplayState>();
        });
        await Client.WaitRunTicks(5);

        await Client.WaitAssertion(() =>
        {
            Assert.That(_cState.CurrentState, Is.TypeOf<GameplayState>());
            Assert.That(_cUi.ActiveScreen, Is.InstanceOf<InGameScreen>().And.Not.TypeOf<MapEditorScreen>());
        });
    }

    [Test]
    [Description("A starred prototype is still a favorite after the editor is closed and opened again.")]
    public async Task FavoritesAreSaved()
    {
        await OpenEditor();
        await Client.WaitPost(() => SearchCount(Screen.Entities));
        await Client.WaitRunTicks(1);

        var button = Screen.Entities.SearchList.Children.OfType<MapEditorSpawnButton>().First();
        var id = button.Prototype?.Prototype?.ID;
        Assume.That(id, Is.Not.Null);
        await Click(button.FavoriteButton);

        await Client.WaitPost(() => _cState.RequestStateChange<GameplayState>());
        await Client.WaitRunTicks(5);
        await OpenEditor();

        var favorites = Screen.Entities.FavoritesPrototype.Children;
        Assert.That(favorites, Is.Not.Null);
        Assert.That(favorites.Select(favorite => favorite.Prototype?.ID), Is.EqualTo(new[] { id }));
    }

    [Test]
    [Description("Choosing a tile while an entity is chosen drops the entity, so only one thing is being placed.")]
    public async Task OneSelectionAcrossLists()
    {
        await OpenEditor();
        await Client.WaitPost(() =>
        {
            SearchCount(Screen.Entities);
            SearchCount(Screen.Tiles);
        });
        await Client.WaitRunTicks(1);

        await Click(Screen.Entities.SearchList.Children.OfType<MapEditorSpawnButton>().First().Button);
        Assert.That(_cPlacement.CurrentPermission?.IsTile, Is.False, "The entity was not chosen.");

        await Click(Screen.Tiles.SearchList.Children.OfType<MapEditorSpawnButton>().First().Button);
        await Client.WaitRunTicks(5);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(_cPlacement.CurrentPermission?.IsTile, Is.True, "The tile was not chosen.");
            Assert.That(Screen.Entities.Selected, Is.Null);
            Assert.That(Screen.Tiles.Selected, Is.Not.Null);
        }
    }

    [Test]
    [Description("The chat is hidden in the editor, but shows up while the player types in it.")]
    public async Task ChatShowsWhileTyping()
    {
        await OpenEditor();

        await Client.WaitAssertion(() =>
        {
            Assert.That(Screen.ChatBox.Visible, Is.False);
            Screen.ChatBox.Focus();
            Assert.That(Screen.ChatBox.Visible, Is.True, "The player would be typing into a hidden chat.");
            Screen.ChatBox.ChatInput.Input.ReleaseKeyboardFocus();
        });
        await Client.WaitRunTicks(5);

        Assert.That(Screen.ChatBox.Visible, Is.False);
    }

    [Test]
    [Description("A tool that is on when the editor is closed is off when it opens again.")]
    public async Task ReopeningResetsTools()
    {
        await OpenEditor();
        await Click(Screen.EraseDecalButton);
        Assert.That(Screen.EraseDecalButton.Pressed, Is.True, "The decal eraser did not start.");

        await Client.WaitPost(() => _cState.RequestStateChange<GameplayState>());
        await Client.WaitRunTicks(5);
        await OpenEditor();

        Assert.That(Screen.EraseDecalButton.Pressed, Is.False, "Clicking in the world would still erase decals.");
    }

    [Test]
    [Description("Going from the tile eraser to the entity eraser leaves only the entity eraser on.")]
    public async Task SwitchErasers()
    {
        await OpenEditor();

        await Click(Screen.EraseTileButton);
        Assert.That(_cPlacement.CurrentPermission?.IsTile, Is.True, "The tile eraser did not start.");

        await Click(Screen.EraseEntityButton);
        await Client.WaitRunTicks(5);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(_cPlacement.Eraser, Is.True, "The entity eraser was turned off again.");
            Assert.That(Screen.EraseEntityButton.Pressed, Is.True);
            Assert.That(Screen.EraseTileButton.Pressed, Is.False);
        }
    }

    [Test]
    [Description("Choosing a tile while another tab is open shows the tile list.")]
    public async Task ChoosingSwitchesTab()
    {
        await OpenEditor();
        Assert.That(Screen.Entities.VisibleInTree, Is.True, "The editor should open on the entity list.");

        await Client.WaitPost(() => SearchCount(Screen.Tiles));
        await Client.WaitRunTicks(1);

        // The double click leaves the search and shows the tile where it is listed.
        var button = Screen.Tiles.SearchList.Children.OfType<MapEditorSpawnButton>().First().Button;
        await Click(button);
        await Click(button);
        await Client.WaitRunTicks(1);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(Screen.Tiles.VisibleInTree, Is.True, "The tile list is still hidden.");
            Assert.That(Screen.Entities.VisibleInTree, Is.False);
        }
    }

    [Test]
    [Description("The key for the tile spawn window opens the editor's tile list instead of that window.")]
    public async Task SpawnWindowKeyOpensTab()
    {
        await OpenEditor();
        await Client.WaitPost(() => _cInput.GetInputCommand(ContentKeyFunctions.OpenTileSpawnWindow)?.Enabled(null));
        await Client.WaitRunTicks(1);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(Screen.Tiles.VisibleInTree, Is.True, "The tile list was not opened.");
            Assert.That(_cUi.WindowRoot.Children.OfType<TileSpawnWindow>(), Is.Empty, "The separate window opened as well.");
        }
    }

    [Test]
    [Description("A map is saved into the repository, isn't overwritten without asking, and can be loaded again.")]
    public async Task SaveIntoRepository()
    {
        const string path = "/Maps/_MapEditorTest/Save.yml";
        const string folder = "/Maps/_MapEditorTest";
        DeleteFolder(folder); // A run that was killed leaves it behind.

        try
        {
            await Server.WaitAssertion(() =>
            {
                var map = _sMap.CreateMap(out _, runMapInit: false);

                Assert.That(_sFiles.Save(map, path, false), Is.EqualTo(MapEditorSaveResult.Saved));
                Assert.That(GameDataScrounger.GetContentPathOnDisk(path), Does.Exist);
                Assert.That(SComp<MapEditorFileComponent>(map).Path, Is.EqualTo(new ResPath(path)));

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(_sFiles.Save(map, path, false), Is.EqualTo(MapEditorSaveResult.FileExists));
                    Assert.That(_sFiles.Save(map, path, true), Is.EqualTo(MapEditorSaveResult.Saved));
                    Assert.That(File.ReadAllText(GameDataScrounger.GetContentPathOnDisk(path)), Does.Not.Contain("MapEditorFile"), "The path was saved into the map.");
                    Assert.That(_sLoader.TryLoadMap(new ResPath(path), out _, out _), Is.True, "The saved map doesn't load.");
                }
            });
        }
        finally
        {
            DeleteFolder(folder);
        }
    }

    private static void DeleteFolder(string folder)
    {
        var path = GameDataScrounger.GetContentPathOnDisk(folder);
        if (Directory.Exists(path))
            Directory.Delete(path, true);
    }

    [Test]
    [Description("Saving offers the file of the map the player is on now, even if they changed maps with the Tools tab closed.")]
    public async Task SaveOffersCurrentFile()
    {
        const string path = "/Maps/_MapEditorTestCurrent.yml";
        await OpenEditor();

        var map = await MovePlayerToNewMap(false);
        await Server.WaitPost(() => _sFiles.RememberFile(map, path));
        await Pair.RunTicksSync(5);
        await Click(Screen.Hotkeys.Save);

        var window = _cUi.WindowRoot.Children.OfType<MapEditorSaveWindow>().Single();
        Assert.That(window.FilePath, Is.EqualTo(path));
    }

    [Test]
    [Description("A map that is already initialized isn't saved.")]
    public async Task InitializedMapIsRefused()
    {
        const string path = "/Maps/_MapEditorTestInitialized.yml";
        await Server.WaitAssertion(() =>
        {
            var map = _sMap.CreateMap(out _);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(_sFiles.Save(map, path, false), Is.EqualTo(MapEditorSaveResult.MapInitialized));
                Assert.That(GameDataScrounger.GetContentPathOnDisk(path), Does.Not.Exist);
            }
        });
    }

    [Test]
    [Description("Only players with the mapping permission can save maps and load grids.")]
    public async Task FilesNeedPermission()
    {
        const string path = "/Maps/_MapEditorTestPermission.yml";
        MapEditorSaveResult? result = null;
        await Client.WaitPost(() => _cFiles.SaveFinished += args => result = args.Result);

        // An initialized map gets an answer without writing anything.
        var map = await MovePlayerToNewMap(true);
        await Client.WaitPost(() => _cFiles.Save(CEntMan.GetEntity(SEntMan.GetNetEntity(map)), path, false));
        await Pair.RunTicksSync(5);
        Assert.That(result, Is.EqualTo(MapEditorSaveResult.MapInitialized), "An admin's request was never answered.");

        await Client.WaitPost(() => _cFiles.LoadGrid(GridPath, Vector2.Zero));
        await Pair.RunTicksSync(5);
        Assert.That(GridsOn(map), Is.EqualTo(1), "An admin couldn't load a grid.");

        result = null;
        map = await MovePlayerToNewMap(false);
        await Server.WaitPost(() => _sAdmin.DeAdmin(ServerSession!));
        await Pair.RunTicksSync(5);

        try
        {
            await Client.WaitPost(() =>
            {
                _cFiles.Save(CEntMan.GetEntity(SEntMan.GetNetEntity(map)), path, false);
                _cFiles.LoadGrid(GridPath, Vector2.Zero);
            });
            await Pair.RunTicksSync(5);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(GameDataScrounger.GetContentPathOnDisk(path), Does.Not.Exist);
                Assert.That(result, Is.Null);
                Assert.That(GridsOn(map), Is.Zero);
            }
        }
        finally
        {
            File.Delete(GameDataScrounger.GetContentPathOnDisk(path));
        }
    }

    [Test]
    [Description("Opening a new map from the editor moves the player to an uninitialized map.")]
    public async Task OpenNewMap()
    {
        var before = SEntMan.GetComponent<TransformComponent>(ServerSession!.AttachedEntity!.Value).MapUid;

        await Client.WaitPost(() => _cFiles.OpenMap(string.Empty));
        await Pair.RunTicksSync(10);

        var after = SEntMan.GetComponent<TransformComponent>(ServerSession!.AttachedEntity!.Value).MapUid;
        Assert.That(after, Is.Not.EqualTo(before), "The player is still on the old map.");
        Assert.That(_sMap.IsInitialized(after), Is.False);
    }

    [Test]
    [Description("A map file on the server can be chosen from the list and opened, and grids have their own list.")]
    public async Task OpenListedMap()
    {
        const string path = "/Maps/Test/empty.yml";
        await OpenEditor();
        await Pair.RunTicksSync(10);

        var files = Screen.Tools.FindControl<OptionButton>("OpenMapFile");
        await Client.WaitPost(() =>
        {
            var index = Enumerable.Range(0, files.ItemCount).Where(i => files.GetItemMetadata(i) as string == path).ToArray();
            Assert.That(index, Has.Length.EqualTo(1), "The map isn't listed exactly once.");
            files.Select(index[0]);

            var grids = Screen.Tools.FindControl<OptionButton>("LoadGridFile");
            var gridPaths = Enumerable.Range(0, grids.ItemCount).Select(i => grids.GetItemMetadata(i) as string).ToArray();
            Assert.That(gridPaths, Has.Member(GridPath).And.No.Member(path), "Maps and grids aren't listed separately.");
        });
        await Click(Screen.Tools.FindControl<Button>("OpenMapButton"));
        await Pair.RunTicksSync(10);

        var map = SEntMan.GetComponent<TransformComponent>(ServerSession!.AttachedEntity!.Value).MapUid;
        Assert.That(map, Is.Not.Null);
        Assert.That(SComp<MapEditorFileComponent>(map.Value).Path.CanonPath, Is.EqualTo(path));
    }

    [Test]
    [Description("Pausing a map from the Tools tab pauses it on the server, not only for the player.")]
    public async Task PauseReachesServer()
    {
        await OpenEditor();
        var map = await MovePlayerToNewMap(true);
        Assume.That(_sMap.IsPaused(map), Is.False);

        await Client.WaitPost(() => Screen.Tools.UpdateGrids());
        await Click(Screen.Tools.FindControl<Button>("PauseButton"));
        await Pair.RunTicksSync(5);

        Assert.That(_sMap.IsPaused(map), Is.True);
    }

    [Test]
    [Description("The Checklist tab checks the grid the player is on, clicking a problem goes there, and none of it works without permission.")]
    public async Task ChecklistTab()
    {
        await OpenEditor();
        var map = await MovePlayerToNewMap(false);
        await Client.WaitPost(() => _cFiles.LoadGrid(GridPath, Vector2.Zero));
        await Pair.RunTicksSync(5);

        var player = ServerSession!.AttachedEntity!.Value;
        var grid = SEntMan.AllEntities<MapGridComponent>().Single(ent => SEntMan.GetComponent<TransformComponent>(ent).MapUid == map);
        await Server.WaitPost(() =>
        {
            SSpawnAtPosition("NukeDisk", new EntityCoordinates(grid, 1.5f, 1.5f));
            _sTransform.SetCoordinates(player, new EntityCoordinates(grid, 0.5f, 0.5f));
        });
        await Pair.RunTicksSync(10);

        MapEditorCheckResultEvent? result = null;
        MapEditorRoomEvent? room = null;
        _cChecklist.Checked += args => result = args;
        _cChecklist.RoomFound += args => room = args;

        await Client.WaitPost(() => Screen.Checklist.Check(CEntMan.GetEntity(SEntMan.GetNetEntity(grid))));
        await Pair.RunTicksSync(5);
        Assert.That(result, Is.Not.Null, "The server didn't answer.");
        Assert.That(Screen.Checklist.FindControl<BoxContainer>("Results").ChildCount, Is.EqualTo(result.Sections.Count));

        var disk = result.Sections.SelectMany(section => section.Problems).Single(problem => problem.Text.Contains("disk"));
        await Client.WaitPost(() =>
        {
            _cChecklist.GoTo(disk.Locations.Single());
            _cChecklist.RequestRoom(result.Grid, Vector2i.Zero);
        });
        await Pair.RunTicksSync(5);
        Assume.That(result.Sections.Select(section => section.Fix), Has.Some.EqualTo($"fixgridatmos {result.Grid}"));
        using (Assert.EnterMultipleScope())
        {
            Assert.That(SEntMan.GetComponent<TransformComponent>(player).LocalPosition, Is.EqualTo(disk.Locations.Single().Position));
            Assert.That(room, Is.Not.Null, "The server didn't say what room it is.");
        }

        result = null;
        room = null;
        await Server.WaitPost(() => _sAdmin.DeAdmin(ServerSession));
        await Pair.RunTicksSync(5);
        await Client.WaitPost(() =>
        {
            var target = CEntMan.GetEntity(SEntMan.GetNetEntity(grid));
            Screen.Checklist.Check(target);
            _cChecklist.RequestRoom(SEntMan.GetNetEntity(grid), Vector2i.Zero);
            _cChecklist.SetTask(SEntMan.GetNetEntity(grid), "Test", true);
            _cChecklist.GoTo(new NetCoordinates(SEntMan.GetNetEntity(grid), Vector2.Zero));
        });
        await Pair.RunTicksSync(5);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(SEntMan.HasComponent<MapEditorTasksComponent>(grid), Is.False);
            Assert.That(SEntMan.GetComponentOrNull<TransformComponent>(player)?.LocalPosition, Is.Not.EqualTo(Vector2.Zero));
            Assert.That(result, Is.Null);
            Assert.That(room, Is.Null);
        }
    }

    [Test]
    [Description("The select tool selects what is in the box but not the player, cancels one step at a time, and stops when any eraser starts.")]
    public async Task SelectTool()
    {
        var testMap = await CreateTestMap();
        var player = ServerSession!.AttachedEntity!.Value;
        var center = testMap.GridCoords.Offset(new Vector2(0.5f));
        EntityUid cable = default;
        await Server.WaitPost(() =>
        {
            cable = SSpawnAtPosition("CableHV", center);
            _sTransform.SetCoordinates(player, center);
        });
        await OpenEditor();
        await Pair.RunTicksSync(5);

        await Click(Screen.Hotkeys.Select);
        await Pair.RunTicksSync(5);
        Assert.That(player, Has.Comp<ESMapperComponent>(Server), "The tool didn't start.");

        Assume.That(SComp<TransformComponent>(player).LocalPosition, Is.EqualTo(center.Position), "The player isn't in the box.");

        // What the client sends while a box is dragged around the only tile.
        await Client.WaitPost(() =>
        {
            var grid = CEntMan.GetNetEntity(testMap.CGridUid);
            CEntMan.RaisePredictiveEvent(new ESMappingStartSelectionMessage(new NetCoordinates(grid, new Vector2(0.1f)), Angle.Zero));
            CEntMan.RaisePredictiveEvent(new ESMappingMidSelectionMessage(new NetCoordinates(grid, new Vector2(0.9f))));
            CEntMan.RaisePredictiveEvent(new ESMappingStopSelectionMessage());
        });
        await Pair.RunTicksSync(5);
        Assert.That(SComp<ESMapperComponent>(player).ActiveEntitySelection, Is.EquivalentTo(new[] { cable }));

        await Click(Screen.Hotkeys.Cancel);
        await Pair.RunTicksSync(5);
        Assert.That(SComp<ESMapperComponent>(player).ActiveEntitySelection, Is.Null, "The selection wasn't dropped.");

        await Click(Screen.Hotkeys.Cancel);
        await Pair.RunTicksSync(5);
        Assert.That(player, Has.No.Comp<ESMapperComponent>(Server), "The tool is still on.");

        foreach (var eraser in new[] { Screen.EraseEntityButton, Screen.EraseTileButton, Screen.EraseDecalButton })
        {
            await Click(Screen.Hotkeys.Select);
            await Pair.RunTicksSync(5);
            Assert.That(player, Has.Comp<ESMapperComponent>(Server), $"The tool didn't start before {eraser.Name}.");

            await Click(eraser);
            await Pair.RunTicksSync(5);
            Assert.That(player, Has.No.Comp<ESMapperComponent>(Server), $"Clicking would also select while {eraser.Name} is on.");
        }
    }

    private async Task<EntityUid> MovePlayerToNewMap(bool initialized)
    {
        var map = EntityUid.Invalid;
        await Server.WaitPost(() =>
        {
            map = _sMap.CreateMap(out _, runMapInit: initialized);
            _sTransform.SetCoordinates(ServerSession!.AttachedEntity!.Value, new EntityCoordinates(map, 0, 0));
        });
        await Pair.RunTicksSync(10);
        return map;
    }

    private int GridsOn(EntityUid map)
    {
        return _sMap.GetAllGrids(SEntMan.GetComponent<MapComponent>(map).MapId).Count();
    }

    /// Searches for "a", which every kind of prototype has plenty of.
    private static int SearchCount(MapEditorPrototypeList list)
    {
        list.SearchBar.SetText("a", true);
        return list.SearchList.TotalItemCount;
    }
}
