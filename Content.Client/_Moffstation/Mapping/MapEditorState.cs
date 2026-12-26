using System.Linq;
using System.Numerics;
using Content.Client.Administration.Managers;
using Content.Client.Construction;
using Content.Client.ContextMenu.UI;
using Content.Client.Decals;
using Content.Client.Gameplay;
using Content.Client._ES.Mapping;
using Content.Client.Mapping;
using Content.Client.UserInterface.Controls;
using Content.Client.UserInterface.Systems.Gameplay;
using Content.Client.Verbs;
using Content.Client.Viewport;
using Content.Shared.Administration;
using Content.Shared.Decals;
using Content.Shared.Input;
using Content.Shared.Maps;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.Input;
using Robust.Client.Placement;
using Robust.Client.Placement.Modes;
using Robust.Client.Player;
using Robust.Client.ResourceManagement;
using Robust.Client.State;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.CustomControls;
using Robust.Shared.ContentPack;
using Robust.Shared.Enums;
using Robust.Shared.Input;
using Robust.Shared.Input.Binding;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.Markdown.Sequence;
using Robust.Shared.Serialization.Markdown.Value;
using Robust.Shared.Timing;
using Robust.Shared.Utility;
using static Robust.Client.UserInterface.Controls.BaseButton;
using static Robust.Client.UserInterface.Controls.OptionButton;
using static Robust.Shared.Input.Binding.PointerInputCmdHandler;

namespace Content.Client._Moffstation.Mapping;

/// A full-screen map editor, based on space-wizards/space-station-14#34302 by poeMota.
public sealed partial class MapEditorState : GameplayStateBase, IMainViewportState
{
    [Dependency] private IClientAdminManager _admin = default!;
    [Dependency] private IEntityManager _entityManager = default!;
    [Dependency] private IEyeManager _eye = default!;
    [Dependency] private IInputManager _input = default!;
    [Dependency] private ILogManager _log = default!;
    [Dependency] private MappingManager _mapping = default!;
    [Dependency] private IOverlayManager _overlays = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private IPrototypeManager _prototypeManager = default!;
    [Dependency] private IResourceCache _resources = default!;
    [Dependency] private ITileDefinitionManager _tiles = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IStateManager _stateManager = default!;

    private EntityMenuUIController _entityMenuController = default!;

    private DecalPlacementSystem _decal = default!;
    private MapSystem _map = default!;
    private PlacementSystem _placement = default!;
    private SpriteSystem _sprite = default!;
    private TransformSystem _transform = default!;
    private TurfSystem _turf = default!;
    private VerbSystem _verbs = default!;

    private static readonly Color PickColor = new(1, 255, 0);
    private static readonly Color DeleteColor = new(255, 1, 0);
    private static readonly Color EraseDecalColor = Color.Red.WithAlpha(0.2f);

    private const float DecalRotation = 90f;

    private static readonly TimeSpan DoubleClickTime = TimeSpan.FromSeconds(0.333);
    private static readonly ResPath FavoritesPath = new("/map_editor_favorites.txt");

    private readonly ISawmill _sawmill;
    private readonly GameplayStateLoadController _loadController;
    private MapEditorOverlay _overlay = default!;
    private readonly Dictionary<Type, List<MapEditorPrototype>> _allPrototypes = new();
    private readonly Dictionary<IPrototype, MapEditorPrototype> _allPrototypesDict = new();
    private readonly Dictionary<Type, Dictionary<string, MapEditorPrototype>> _idDict = new();
    private (TimeSpan At, MapEditorSpawnButton Button)? _lastClicked;
    private (Control, MapEditorPrototypeList)? _scrollTo;
    private bool _updatePlacement;

    /// Saved favorites that don't exist in this version of the game, kept so they aren't lost.
    private HashSet<string> _unknownFavorites = new();

    private MapEditorScreen Screen => (MapEditorScreen) UserInterfaceManager.ActiveScreen!;
    private MapEditorPrototypeList[] Lists => [Screen.Entities, Screen.Tiles, Screen.Decals];

    public MainViewport Viewport => UserInterfaceManager.ActiveScreen!.GetWidget<MainViewport>()!;

    public CursorMeta Meta { get; }

    public MapEditorState()
    {
        IoCManager.InjectDependencies(this);

        _sawmill = _log.GetSawmill("mapping");
        _loadController = UserInterfaceManager.GetUIController<GameplayStateLoadController>();

        Meta = new CursorMeta();
    }

    protected override void Startup()
    {
        base.Startup();

        _entityMenuController = UserInterfaceManager.GetUIController<EntityMenuUIController>();

        _decal = _entityManager.System<DecalPlacementSystem>();
        _sprite = _entityManager.System<SpriteSystem>();
        _transform = _entityManager.System<TransformSystem>();
        _verbs = _entityManager.System<VerbSystem>();
        _map = _entityManager.System<MapSystem>();
        _placement = _entityManager.System<PlacementSystem>();
        _turf = _entityManager.System<TurfSystem>();
        _selection = _entityManager.System<ESSelectionSystem>();
        _inputSystem = _entityManager.System<InputSystem>();

        UserInterfaceManager.LoadScreen<MapEditorScreen>();
        _loadController.LoadScreen();

        // Screens are reused, so a tool that was on when the editor was last closed still has its button pressed.
        Screen.UnPressActionsExcept(null);
        Screen.EntityPlacementMode.Disabled = false;

        var context = _input.Contexts.GetContext("common");
        context.AddFunction(ContentKeyFunctions.MappingUnselect);
        context.AddFunction(ContentKeyFunctions.SaveMap);
        context.AddFunction(ContentKeyFunctions.MappingEnablePick);
        context.AddFunction(ContentKeyFunctions.MappingEnableDelete);
        context.AddFunction(ContentKeyFunctions.MappingSelect);
        context.AddFunction(ContentKeyFunctions.MappingPlaceSelection);
        context.AddFunction(ContentKeyFunctions.MappingShowRooms);
        context.AddFunction(ContentKeyFunctions.MappingPick);
        context.AddFunction(ContentKeyFunctions.MappingRemoveDecal);
        context.AddFunction(ContentKeyFunctions.MappingOpenContextMenu);

        Screen.DecalSystem = _decal;

        foreach (var list in Lists)
        {
            list.GetPrototypeData += OnGetData;
            list.SelectionChanged += OnSelected;
            list.FavoritesChanged += SaveFavorites;
        }

        Screen.Pick.OnPressed += OnPickPressed;
        Screen.Exit.OnPressed += OnExitPressed;
        Screen.EntityReplaceButton.Pressed = _placement.Replacement;
        Screen.EntityReplaceButton.OnToggled += OnEntityReplacePressed;
        Screen.EntityPlacementMode.OnItemSelected += OnEntityPlacementSelected;
        Screen.EraseEntityButton.OnToggled += OnEraseEntityPressed;
        Screen.EraseTileButton.OnToggled += OnEraseTilePressed;
        Screen.EraseDecalButton.OnToggled += OnEraseDecalPressed;
        _placement.PlacementChanged += OnPlacementChanged;

        CommandBinds.Builder
            .Bind(ContentKeyFunctions.MappingUnselect, new PointerInputCmdHandler(HandleMappingUnselect, outsidePrediction: true))
            .Bind(ContentKeyFunctions.SaveMap, new PointerInputCmdHandler(HandleSaveMap, outsidePrediction: true))
            .Bind(ContentKeyFunctions.MappingEnablePick, new PointerStateInputCmdHandler(HandleEnablePick, HandleDisablePick, outsidePrediction: true))
            .Bind(ContentKeyFunctions.MappingEnableDelete, new PointerInputCmdHandler(HandleToggleDelete, outsidePrediction: true))
            .Bind(ContentKeyFunctions.MappingSelect, new PointerInputCmdHandler(HandleToggleSelect, outsidePrediction: true))
            .Bind(ContentKeyFunctions.MappingPlaceSelection, new PointerInputCmdHandler(HandlePlaceSelection, outsidePrediction: true))
            .Bind(ContentKeyFunctions.MappingShowRooms, new PointerInputCmdHandler(HandleShowRooms, outsidePrediction: true))
            .Bind(ContentKeyFunctions.MappingPick, new PointerInputCmdHandler(HandlePick, outsidePrediction: true))
            .Bind(ContentKeyFunctions.MappingRemoveDecal, new PointerInputCmdHandler(HandleEraseDecal, outsidePrediction: true))
            .Bind(ContentKeyFunctions.MappingOpenContextMenu, new PointerInputCmdHandler(HandleOpenContextMenu, outsidePrediction: true))
            .Bind(ContentKeyFunctions.EditorCopyObject, new PointerInputCmdHandler(HandleCopy, outsidePrediction: true))
            .BindBefore(EngineKeyFunctions.EditorRotateObject, new PointerInputCmdHandler(HandleRotateDecal, outsidePrediction: true), typeof(PlacementSystem))
            .BindBefore(ContentKeyFunctions.EditorFlipObject, new PointerInputCmdHandler(HandleFlipTile, outsidePrediction: true), typeof(ConstructionSystem))
            .Register<MapEditorState>();

        // These open the separate spawn windows on the normal screen, which takes them back when it loads.
        _input.SetInputCommand(ContentKeyFunctions.OpenEntitySpawnWindow, InputCmdHandler.FromDelegate(_ => Screen.ShowList(Screen.Entities)));
        _input.SetInputCommand(ContentKeyFunctions.OpenTileSpawnWindow, InputCmdHandler.FromDelegate(_ => Screen.ShowList(Screen.Tiles)));
        _input.SetInputCommand(ContentKeyFunctions.OpenDecalSpawnWindow, InputCmdHandler.FromDelegate(_ => Screen.ShowList(Screen.Decals)));

        _escapeCommand = _input.GetInputCommand(ContentKeyFunctions.EscapeContext);
        _input.SetInputCommand(ContentKeyFunctions.EscapeContext, InputCmdHandler.FromDelegate(HandleEscape));

        _overlay = new MapEditorOverlay(this);
        _overlays.AddOverlay(_overlay);

        _prototypeManager.PrototypesReloaded += OnPrototypesReloaded;
        _player.LocalPlayerAttached += OnPlayerChanged;
        _player.LocalPlayerDetached += OnPlayerChanged;
        _input.OnKeyBindingAdded += OnKeyBindingChanged;
        _input.OnKeyBindingRemoved += OnKeyBindingChanged;

        _selection.OnMapperDetach += StopSelecting;
        StartHotkeys();
        StartTools();
        StartChecklist();
        ReloadPrototypes();
        UpdateTooltips();
    }

    protected override void Shutdown()
    {
        CommandBinds.Unregister<MapEditorState>();
        _input.SetInputCommand(ContentKeyFunctions.OpenEntitySpawnWindow, null);
        _input.SetInputCommand(ContentKeyFunctions.OpenTileSpawnWindow, null);
        _input.SetInputCommand(ContentKeyFunctions.OpenDecalSpawnWindow, null);

        // Resetting the input context throws if the player's entity was just deleted.
        if (_player.LocalEntity == null || _entityManager.EntityExists(_player.LocalEntity))
        {
            Deselect();
            _placement.Clear();
        }

        foreach (var list in Lists)
        {
            list.GetPrototypeData -= OnGetData;
            list.SelectionChanged -= OnSelected;
            list.FavoritesChanged -= SaveFavorites;
        }

        _input.SetInputCommand(ContentKeyFunctions.EscapeContext, _escapeCommand);
        _selection.OnMapperDetach -= StopSelecting;
        StopHotkeys();
        StopTools();
        StopChecklist();
        Screen.Pick.OnPressed -= OnPickPressed;
        Screen.Exit.OnPressed -= OnExitPressed;
        Screen.EntityReplaceButton.OnToggled -= OnEntityReplacePressed;
        Screen.EntityPlacementMode.OnItemSelected -= OnEntityPlacementSelected;
        Screen.EraseEntityButton.OnToggled -= OnEraseEntityPressed;
        Screen.EraseTileButton.OnToggled -= OnEraseTilePressed;
        Screen.EraseDecalButton.OnToggled -= OnEraseDecalPressed;
        _placement.PlacementChanged -= OnPlacementChanged;
        _prototypeManager.PrototypesReloaded -= OnPrototypesReloaded;
        _player.LocalPlayerAttached -= OnPlayerChanged;
        _player.LocalPlayerDetached -= OnPlayerChanged;
        _input.OnKeyBindingAdded -= OnKeyBindingChanged;
        _input.OnKeyBindingRemoved -= OnKeyBindingChanged;

        Screen.ClosePalette();
        UserInterfaceManager.ClearWindows();
        _loadController.UnloadScreen();
        UserInterfaceManager.UnloadScreen();

        var context = _input.Contexts.GetContext("common");
        context.RemoveFunction(ContentKeyFunctions.MappingUnselect);
        context.RemoveFunction(ContentKeyFunctions.SaveMap);
        context.RemoveFunction(ContentKeyFunctions.MappingEnablePick);
        context.RemoveFunction(ContentKeyFunctions.MappingEnableDelete);
        context.RemoveFunction(ContentKeyFunctions.MappingSelect);
        context.RemoveFunction(ContentKeyFunctions.MappingPlaceSelection);
        context.RemoveFunction(ContentKeyFunctions.MappingShowRooms);
        context.RemoveFunction(ContentKeyFunctions.MappingPick);
        context.RemoveFunction(ContentKeyFunctions.MappingRemoveDecal);
        context.RemoveFunction(ContentKeyFunctions.MappingOpenContextMenu);

        _overlay.RestoreColors();
        _overlays.RemoveOverlay(_overlay);

        base.Shutdown();
        _eye.MainViewport = UserInterfaceManager.MainViewport;
    }

    private void OnKeyBindingChanged(IKeyBinding binding)
    {
        UpdateTooltips();
    }

    private void UpdateTooltips()
    {
        UpdateHotkeyNames();
        Screen.Pick.ToolTip = Loc.GetString("map-editor-pick-tooltip",
            ("key", _input.GetKeyFunctionButtonString(ContentKeyFunctions.MappingEnablePick)));
        Screen.EraseEntityButton.ToolTip = Loc.GetString("map-editor-erase-entity-tooltip",
            ("key", _input.GetKeyFunctionButtonString(ContentKeyFunctions.MappingEnableDelete)));
    }

    private void SaveFavorites()
    {
        var lines = Lists
            .SelectMany(list => list.FavoritesPrototype.Children ?? new List<MapEditorPrototype>())
            .Select(favorite => favorite.Prototype)
            .OfType<IPrototype>()
            .Select(GetFavoriteKey)
            .Concat(_unknownFavorites);

        _resources.UserData.WriteAllText(FavoritesPath, string.Join('\n', lines));
    }

    /// Entities, tiles and decals can share an ID, so the kind is saved as well.
    private string GetFavoriteKey(IPrototype prototype)
    {
        return _prototypeManager.TryGetKindFrom(prototype, out var kind) ? $"{kind} {prototype.ID}" : prototype.ID;
    }

    private void LoadFavorites()
    {
        var saved = new HashSet<string>();
        if (_resources.UserData.TryReadAllText(FavoritesPath, out var text))
            saved.UnionWith(text.Split('\n', StringSplitOptions.RemoveEmptyEntries));

        LoadFavorites(Screen.Entities, typeof(EntityPrototype), saved);
        LoadFavorites(Screen.Tiles, typeof(ContentTileDefinition), saved);
        LoadFavorites(Screen.Decals, typeof(DecalPrototype), saved);
        _unknownFavorites = saved;
    }

    private void LoadFavorites(MapEditorPrototypeList list, Type type, HashSet<string> saved)
    {
        var favorites = new List<MapEditorPrototype>();
        foreach (var prototype in _idDict.GetOrNew(type).Values)
        {
            if (prototype.Prototype == null || !saved.Remove(GetFavoriteKey(prototype.Prototype)))
                continue;

            prototype.Favorite = true;
            favorites.Add(prototype);
        }

        list.FavoritesPrototype.Children = favorites;
    }

    private void ReloadPrototypes()
    {
        _allPrototypes.Clear();
        _allPrototypesDict.Clear();
        _idDict.Clear();

        var entities = new MapEditorPrototype(null, Loc.GetString("mapping-entities")) { Children = new List<MapEditorPrototype>() };
        foreach (var entity in _prototypeManager.EnumeratePrototypes<EntityPrototype>())
        {
            if (!entity.HideSpawnMenu)
                Register(entity, entity.ID, entities);
        }

        var tiles = new MapEditorPrototype(null, Loc.GetString("mapping-tiles")) { Children = new List<MapEditorPrototype>() };
        foreach (var tile in _prototypeManager.EnumeratePrototypes<ContentTileDefinition>())
        {
            Register(tile, tile.ID, tiles);
        }

        var decals = new MapEditorPrototype(null, Loc.GetString("mapping-decals")) { Children = new List<MapEditorPrototype>() };
        foreach (var decal in _prototypeManager.EnumeratePrototypes<DecalPrototype>())
        {
            if (decal.ShowMenu)
                Register(decal, decal.ID, decals);
        }

        foreach (var prototype in _allPrototypes.Values.SelectMany(prototypes => prototypes).Append(entities).Append(tiles).Append(decals))
        {
            prototype.Children?.Sort(static (a, b) => string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase));
        }

        LoadFavorites();

        Screen.Entities.UpdateVisible(
            new List<MapEditorPrototype> { entities },
            _allPrototypes.GetOrNew(typeof(EntityPrototype)));

        Screen.Tiles.UpdateVisible(
            new List<MapEditorPrototype> { tiles },
            _allPrototypes.GetOrNew(typeof(ContentTileDefinition)));

        Screen.Decals.UpdateVisible(
            new List<MapEditorPrototype> { decals },
            _allPrototypes.GetOrNew(typeof(DecalPrototype)));
    }

    private MapEditorPrototype? Register<T>(T? prototype, string id, MapEditorPrototype topLevel) where T : class, IPrototype, IInheritingPrototype
    {
        var ids = _idDict.GetOrNew(typeof(T));
        if (ids.TryGetValue(id, out var mapping))
            return mapping;

        if (prototype == null &&
            _prototypeManager.TryIndex(id, out prototype) &&
            prototype is EntityPrototype { HideSpawnMenu: true } or EntityPrototype { Abstract: true })
        {
            prototype = null;
        }

        string name;
        string[]? parents;
        if (prototype != null)
        {
            var entity = prototype as EntityPrototype;
            name = prototype is ContentTileDefinition tile
                ? Loc.GetString(tile.Name)
                : entity?.Name ?? prototype.ID;

            if (!string.IsNullOrWhiteSpace(entity?.EditorSuffix))
                name = $"{name} [{entity.EditorSuffix}]";

            parents = prototype.Parents;
            _allPrototypesDict.Add(prototype, mapping = new MapEditorPrototype(prototype, name));
        }
        else
        {
            if (!_prototypeManager.TryGetMapping(typeof(T), id, out var node))
            {
                _sawmill.Error($"No {typeof(T)} found with id {id}");
                return null;
            }

            name = node.TryGet("name", out ValueDataNode? nameNode) ? nameNode.Value : id;
            if (node.TryGet("suffix", out ValueDataNode? suffix))
                name = $"{name} [{suffix.Value}]";

            parents = null;
            if (node.TryGet("parent", out ValueDataNode? parentValue))
                parents = [parentValue.Value];
            else if (node.TryGet("parent", out SequenceDataNode? parentSequence))
                parents = parentSequence.Cast<ValueDataNode>().Select(parentNode => parentNode.Value).ToArray();

            mapping = new MapEditorPrototype(null, name);
        }

        ids.Add(id, mapping);
        _allPrototypes.GetOrNew(typeof(T)).Add(mapping);

        if (parents == null)
        {
            Link(topLevel, mapping);
            return mapping;
        }

        foreach (var parentId in parents)
        {
            if (Register<T>(null, parentId, topLevel) is { } parent)
                Link(parent, mapping);
        }

        return mapping;
    }

    private static void Link(MapEditorPrototype parent, MapEditorPrototype child)
    {
        parent.Children ??= new List<MapEditorPrototype>();
        parent.Children.Add(child);
        child.Parents ??= new List<MapEditorPrototype>();
        child.Parents.Add(parent);
    }

    private void Deselect()
    {
        StopSelecting();

        foreach (var list in Lists)
        {
            if (list.Selected is not { } selected)
                continue;

            selected.Button.Pressed = false;
            list.Selected = null;

            if (selected.Prototype?.Prototype is not (null or DecalPrototype))
                _placement.Clear();
        }

        if (_decal.GetActiveDecal().Decal != null)
            _decal.SetActive(false);
    }

    /// Stops whatever tool or placement is in use. Returns false if there was nothing to stop.
    private bool CancelTool()
    {
        if (_placement.PlacementType != PlacementSystem.PlacementTypes.None)
        {
            _placement.PlacementType = PlacementSystem.PlacementTypes.None;
            return true;
        }

        if (Meta.State == CursorState.None && !_placement.IsActive && _decal.GetActiveDecal().Decal == null)
            return false;

        Deselect();
        _placement.Clear();
        Screen.UnPressActionsExcept(null);
        Meta.State = CursorState.None;
        return true;
    }

    private void EnableEntityEraser()
    {
        if (_placement.Eraser)
            return;

        Deselect();
        _placement.Clear();
        _placement.ToggleEraser();

        Screen.UnPressActionsExcept(Screen.EraseEntityButton);
        Screen.EntityPlacementMode.Disabled = true;

        Meta.State = CursorState.Entity;
        Meta.Color = DeleteColor;
    }

    private void DisableEntityEraser()
    {
        if (!_placement.Eraser)
            return;

        _placement.ToggleEraser();
        Meta.State = CursorState.None;
        Screen.EntityPlacementMode.Disabled = false;
    }

    private void ToggleEntityEraser()
    {
        if (_placement.Eraser)
            DisableEntityEraser();
        else
            EnableEntityEraser();
    }

    #region On Event
    private void OnPrototypesReloaded(PrototypesReloadedEventArgs obj)
    {
        if (!obj.WasModified<EntityPrototype>() &&
            !obj.WasModified<ContentTileDefinition>() &&
            !obj.WasModified<DecalPrototype>())
        {
            return;
        }

        CancelTool();
        ReloadPrototypes();
    }

    private void OnPlayerChanged(EntityUid uid)
    {
        // The new body has its own input context, which would leave a chosen decal shown but not placeable.
        CancelTool();
    }

    private void OnPlacementChanged(object? sender, EventArgs e)
    {
        // The event is raised before the placement itself changes.
        _updatePlacement = true;
    }

    protected override void OnKeyBindStateChanged(ViewportBoundKeyEventArgs args)
    {
        if (args.Viewport == null)
            base.OnKeyBindStateChanged(new ViewportBoundKeyEventArgs(args.KeyEventArgs, Viewport.Viewport));
        else
            base.OnKeyBindStateChanged(args);
    }

    private void OnGetData(IPrototype prototype, List<Texture> textures)
    {
        switch (prototype)
        {
            case EntityPrototype entity:
                textures.AddRange(_sprite.GetPrototypeTextures(entity).Select(t => t.Default));
                break;
            case DecalPrototype decal:
                textures.Add(_sprite.Frame0(decal.Sprite));
                break;
            case ContentTileDefinition tile:
                if (tile.Sprite?.ToString() is { } sprite)
                    textures.Add(_resources.GetResource<TextureResource>(sprite).Texture);
                break;
        }
    }

    private void OnSelected(MapEditorPrototypeList list, MapEditorPrototype mapping)
    {
        if (mapping.Prototype == null)
            return;

        var chain = new Stack<MapEditorPrototype>();
        chain.Push(mapping);

        var parent = mapping.Parents?.FirstOrDefault();
        while (parent != null)
        {
            chain.Push(parent);
            parent = parent.Parents?.FirstOrDefault();
        }

        _lastClicked = null;
        Screen.ShowList(list);

        Control? last = null;
        var children = list.PrototypeList.Children.ToList();
        foreach (var prototype in chain)
        {
            foreach (var child in children)
            {
                if (child is MapEditorSpawnButton button &&
                    button.Prototype == prototype)
                {
                    button.CollapseButton.Pressed = true;
                    list.ToggleCollapse(button);
                    if (prototype == mapping)
                        OnSelected(list, button, prototype.Prototype);

                    children = button.ChildrenPrototypes.Children.ToList();
                    children.AddRange(button.ChildrenPrototypesGallery.Children);
                    last = child;
                    break;
                }
            }
        }

        if (last != null && list.PrototypeList.Visible)
            _scrollTo = (last, list);
    }

    private void OnSelected(MapEditorPrototypeList list, MapEditorSpawnButton button, IPrototype? prototype)
    {
        var time = _timing.RealTime;

        // Double-click functionality if it's collapsible.
        if (_lastClicked is { } lastClicked &&
            lastClicked.Button == button &&
            lastClicked.At > time - DoubleClickTime)
        {
            if (button.CollapseButton.Visible && string.IsNullOrEmpty(list.SearchBar.Text))
            {
                button.CollapseButton.Pressed = !button.CollapseButton.Pressed;
                list.ToggleCollapse(button);
                button.Button.Pressed = true;
                list.Selected = button;
                _lastClicked = null;
                return;
            }

            if (button.Parent == list.SearchList && button.Prototype != null)
            {
                list.SearchBar.SetText(string.Empty, true);
                OnSelected(list, button.Prototype);
                _lastClicked = null;
                return;
            }
        }

        // Toggle if it's the same button (at least if we just unclicked it).
        if (!button.Button.Pressed && button.Prototype?.Prototype != null && _lastClicked?.Button == button)
        {
            _lastClicked = null;
            Deselect();
            return;
        }

        _lastClicked = (time, button);

        if (button.Prototype == null)
            return;

        if (Lists.Any(other => other.Selected != null && other.Selected != button))
            Deselect();

        StopSelecting();
        Meta.State = CursorState.None;
        Screen.UnPressActionsExcept(null);

        switch (prototype)
        {
            case EntityPrototype entity:
                _decal.SetActive(false);
                _placement.BeginPlacing(GetEntityPlacement(entity));
                break;
            case DecalPrototype decal:
                _placement.Clear();

                _decal.SetActive(true);
                Screen.SelectDecal(decal.ID);
                break;
            case ContentTileDefinition tile:
            {
                var placement = new PlacementInformation
                {
                    PlacementOption = nameof(AlignTileAny),
                    TileType = tile.TileId,
                    IsTile = true
                };

                _decal.SetActive(false);
                _placement.BeginPlacing(placement);
                break;
            }
            default:
                _placement.Clear();
                break;
        }

        list.Selected = button;

        button.Button.Pressed = true;
    }

    private void OnEntityReplacePressed(ButtonToggledEventArgs args)
    {
        _placement.Replacement = args.Pressed;
    }

    private void OnEntityPlacementSelected(ItemSelectedEventArgs args)
    {
        Screen.EntityPlacementMode.SelectId(args.Id);

        if (_placement.CurrentPermission is not { IsTile: false, EntityType: { } id } ||
            !_prototypeManager.Resolve(new EntProtoId(id), out var prototype))
        {
            return;
        }

        _placement.BeginPlacing(GetEntityPlacement(prototype));
    }

    private PlacementInformation GetEntityPlacement(EntityPrototype prototype)
    {
        // The first option leaves the mode up to the entity.
        var mode = Screen.EntityPlacementMode.SelectedId;
        return new PlacementInformation
        {
            PlacementOption = mode > 0 ? _placement.AllModeNames[mode] : prototype.PlacementMode,
            EntityType = prototype.ID,
            IsTile = false,
        };
    }

    private void OnEraseEntityPressed(ButtonEventArgs args)
    {
        if (args.Button.Pressed == _placement.Eraser)
            return;

        if (args.Button.Pressed)
            EnableEntityEraser();
        else
            DisableEntityEraser();
    }

    private void OnEraseTilePressed(ButtonEventArgs args)
    {
        Deselect();
        Meta.State = CursorState.None;
        _placement.Clear();

        if (!args.Button.Pressed)
        {
            Screen.EntityPlacementMode.Disabled = false;
            return;
        }

        _placement.BeginPlacing(new PlacementInformation
        {
            PlacementOption = nameof(AlignTileAny),
            TileType = 0,
            Range = 400,
            IsTile = true,
        });

        Screen.UnPressActionsExcept(Screen.EraseTileButton);
        Screen.EntityPlacementMode.Disabled = true;
    }

    private void OnEraseDecalPressed(ButtonToggledEventArgs args)
    {
        if (args.Button.Pressed)
        {
            Deselect();
            _placement.Clear();
            Screen.UnPressActionsExcept(Screen.EraseDecalButton);

            Meta.State = CursorState.Tile;
            Meta.Color = EraseDecalColor;
        }
        else
        {
            Meta.State = CursorState.None;
        }
    }
    #endregion

    #region Mapping Actions
    private void OnPickPressed(ButtonEventArgs args)
    {
        if (args.Button.Pressed)
            EnablePick();
        else
            DisablePick();
    }

    private void OnExitPressed(ButtonEventArgs args)
    {
        _stateManager.RequestStateChange<GameplayState>();
    }

    private void EnablePick()
    {
        Deselect();
        _placement.Clear();
        Screen.UnPressActionsExcept(Screen.Pick);
        Meta.State = CursorState.EntityOrTile;
        Meta.Color = PickColor;
        Meta.SecondColor = PickColor.WithAlpha(0.2f);
    }

    private void DisablePick()
    {
        Screen.Pick.Pressed = false;
        Meta.State = CursorState.None;
    }
    #endregion

    #region Handle Bindings
    private bool HandleOpenContextMenu(in PointerInputCmdArgs args)
    {
        if (CancelSelectionOrTool())
            return true;

        var coords = _transform.ToMapCoordinates(args.Coordinates);
        if (_verbs.TryGetEntityMenuEntities(coords, out var entities))
            _entityMenuController.OpenRootMenu(entities);

        return true;
    }

    private bool HandleMappingUnselect(in PointerInputCmdArgs args)
    {
        return CancelSelectionOrTool();
    }

    private bool HandleSaveMap(in PointerInputCmdArgs args)
    {
        if (!_admin.HasFlag(AdminFlags.Mapping))
            return false;

        OpenSaveWindow();
        return true;
    }

    private bool HandleEnablePick(ICommonSession? session, EntityCoordinates coords, EntityUid uid)
    {
        EnablePick();
        return true;
    }

    private bool HandleDisablePick(ICommonSession? session, EntityCoordinates coords, EntityUid uid)
    {
        if (Screen.Pick.Pressed)
            DisablePick();

        return true;
    }

    private bool HandleToggleDelete(ICommonSession? session, EntityCoordinates coords, EntityUid uid)
    {
        ToggleEntityEraser();
        return true;
    }

    private bool HandlePick(ICommonSession? session, EntityCoordinates coords, EntityUid uid)
    {
        if (TryPickForTool(uid))
            return true;

        if (!Screen.Pick.Pressed)
            return false;

        // Always block other input handlers in pick mode, so a missed click doesn't place something.
        PickAt(coords, uid);
        return true;
    }

    private bool HandleCopy(ICommonSession? session, EntityCoordinates coords, EntityUid uid)
    {
        PickAt(coords, uid);
        return true;
    }

    private bool HandleFlipTile(ICommonSession? session, EntityCoordinates coords, EntityUid uid)
    {
        if (!CanFlip())
            return false;

        _placement.Mirrored = !_placement.Mirrored;
        return true;
    }

    /// Only some tiles can be mirrored, and entities never can.
    private bool CanFlip()
    {
        return _placement.CurrentPermission is { IsTile: true } placing && _tiles[placing.TileType].AllowRotationMirror;
    }

    /// Chooses whatever is at a position, facing the same way.
    private void PickAt(EntityCoordinates coords, EntityUid uid)
    {
        if (_entityManager.GetComponentOrNull<MetaDataComponent>(uid)?.EntityPrototype is { } prototype)
        {
            if (!_allPrototypesDict.TryGetValue(prototype, out var entity))
                return;

            OnSelected(Screen.Entities, entity);
            _placement.Direction = _entityManager.GetComponent<TransformComponent>(uid).LocalRotation.GetCardinalDir();
            return;
        }

        if (_map.TryFindGridAt(_transform.ToMapCoordinates(coords), out var gridUid, out var grid) &&
            _map.TryGetTileRef(gridUid, grid, coords, out var tileRef) &&
            _allPrototypesDict.TryGetValue(_turf.GetContentTileDefinition(tileRef), out var tile))
        {
            OnSelected(Screen.Tiles, tile);

            // Tiles store four rotations, followed by the same four mirrored.
            _placement.Direction = (Direction) (tileRef.Tile.RotationMirroring % 4 * 2);
            _placement.Mirrored = tileRef.Tile.RotationMirroring >= 4;
        }
    }

    private bool HandleEraseDecal(ICommonSession? session, EntityCoordinates coords, EntityUid uid)
    {
        if (!Screen.EraseDecalButton.Pressed)
            return false;

        _entityManager.RaisePredictiveEvent(new RequestDecalRemovalEvent(_entityManager.GetNetCoordinates(coords)));
        return true;
    }

    private bool HandleRotateDecal(in PointerInputCmdArgs args)
    {
        if (_decal.GetActiveDecal() is { Decal: not null })
        {
            Screen.ChangeDecalRotation(DecalRotation);
            return true;
        }

        return false;
    }
    #endregion

#if !FULL_RELEASE
    private async void SaveMap()
    {
        await _mapping.SaveMap();
    }
#endif

    public EntityUid? GetHoveredEntity()
    {
        if (UserInterfaceManager.CurrentlyHovered is not IViewportControl viewport ||
            _input.MouseScreenPosition is not { IsValid: true } position)
        {
            return null;
        }

        var mapPos = viewport.PixelToMap(position.Position);
        return GetClickedEntity(mapPos);
    }

    private Entity<MapGridComponent>? GetHoveredGrid()
    {
        if (UserInterfaceManager.CurrentlyHovered is not IViewportControl viewport ||
            _input.MouseScreenPosition is not { IsValid: true } position)
        {
            return null;
        }

        var mapPos = viewport.PixelToMap(position.Position);
        if (_map.TryFindGridAt(mapPos, out var gridUid, out var grid))
        {
            return new Entity<MapGridComponent>(gridUid, grid);
        }

        return null;
    }

    public Box2Rotated? GetHoveredTileBox2()
    {
        if (UserInterfaceManager.CurrentlyHovered is not IViewportControl viewport ||
            _input.MouseScreenPosition is not { IsValid: true } coords)
        {
            return null;
        }

        if (GetHoveredGrid() is not { } grid)
            return null;

        if (!_entityManager.TryGetComponent<TransformComponent>(grid, out var xform))
            return null;

        var mapCoords = viewport.PixelToMap(coords.Position);
        var tileSize = grid.Comp.TileSize;
        var tileDimensions = new Vector2(tileSize, tileSize);
        var tileRef = _map.GetTileRef(grid, mapCoords);
        var worldCoord = _map.LocalToWorld(grid.Owner, grid.Comp, tileRef.GridIndices);
        var box = Box2.FromDimensions(worldCoord, tileDimensions);

        return new Box2Rotated(box, xform.LocalRotation, box.BottomLeft);
    }

    public override void FrameUpdate(FrameEventArgs e)
    {
        UpdateHotkeys();
        UpdateChecklist();

        if (_updatePlacement)
        {
            _updatePlacement = false;

            if (!_placement.IsActive)
            {
                Screen.EraseTileButton.Pressed = false;
                if (_decal.GetActiveDecal().Decal == null && Meta.State != CursorState.Select)
                    Deselect();
            }

            if (!_placement.Eraser && Meta.State == CursorState.Entity)
                Meta.State = CursorState.None;

            Screen.EraseEntityButton.Pressed = _placement.Eraser;
            Screen.EntityPlacementMode.Disabled = _placement.Eraser || Screen.EraseTileButton.Pressed;
        }

        if (_scrollTo is not { } scrollTo)
            return;

        var (control, list) = scrollTo;

        // this is not ideal but we wait until the control's height is computed to use
        // its position to scroll to
        if (control.Height > 0 && list.PrototypeList.Visible)
        {
            var y = control.GlobalPosition.Y - list.ScrollContainer.Height / 2 + control.Height - list.GlobalPosition.Y;
            var scroll = list.ScrollContainer;
            scroll.SetScrollValue(scroll.GetScrollValue() + new Vector2(0, y));
            _scrollTo = null;
        }
    }

    public enum CursorState
    {
        None,
        Tile,
        Entity,
        EntityOrTile,

        /// An entity to use with something in the Tools tab.
        EntityForTool,

        /// Drawn by the selection's own overlays.
        Select,
    }

    public sealed class CursorMeta
    {
        /// Defines how the overlay will be rendered
        public CursorState State = CursorState.None;

        /// Color with which the mapping overlay will be drawn
        public Color Color = Color.White;

        public Color? SecondColor;
    }
}
