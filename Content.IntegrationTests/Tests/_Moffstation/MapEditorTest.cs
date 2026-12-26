#nullable enable
using System.Linq;
using Content.Client._Moffstation.Mapping;
using Content.Client.Gameplay;
using Content.Client.UserInterface.Screens;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Robust.Client.Placement;
using Robust.Client.State;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Input;
using Robust.Shared.Map;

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

    /// Searches for "a", which every kind of prototype has plenty of.
    private static int SearchCount(MapEditorPrototypeList list)
    {
        list.SearchBar.SetText("a", true);
        return list.SearchList.TotalItemCount;
    }
}
