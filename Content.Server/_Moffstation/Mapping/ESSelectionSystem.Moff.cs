using System.Linq;
using Content.Server.Administration;
using Content.Server.Administration.Managers;
using Content.Server.Atmos.Components;
using Content.Server.Atmos.EntitySystems;
using Content.Server.NodeContainer.EntitySystems;
using Content.Server.Power.EntitySystems;
using Content.Shared._ES.Mapping;
using Content.Shared.Administration;
using Content.Shared.NodeContainer;
using Robust.Shared.Map.Components;
using Robust.Shared.Player;

// ReSharper disable once CheckNamespace
namespace Content.Server._ES.Mapping;

public sealed partial class ESSelectionSystem
{
    [Dependency] private IAdminManager _admin = default!;
    [Dependency] private AirtightSystem _airtight = default!;
    [Dependency] private ExtensionCableSystem _extensionCable = default!;
    [Dependency] private NodeGroupSystem _nodeGroup = default!;

    [Dependency] private EntityQuery<AirtightComponent> _airtightQuery;
    [Dependency] private EntityQuery<NodeContainerComponent> _nodeQuery;

    public override void Initialize()
    {
        base.Initialize();

        _admin.OnPermsChanged += OnPermsChanged;
    }

    public override void Shutdown()
    {
        base.Shutdown();

        _admin.OnPermsChanged -= OnPermsChanged;
    }

    [SubscribeNetworkEvent]
    private void OnSelect(MapEditorSelectEvent args, EntitySessionEventArgs session)
    {
        if (session.SenderSession.AttachedEntity is not { } player)
            return;

        if (!args.Enabled || !_admin.HasAdminFlag(session.SenderSession, AdminFlags.Mapping))
        {
            RemComp<ESMapperComponent>(player);
            return;
        }

        var mapper = EnsureComp<ESMapperComponent>(player);
        mapper.SelectionState = new ESSelectionState.Idle();
        Dirty(player, mapper);
    }

    [SubscribeLocalEvent]
    private void OnPlayerDetached(Entity<ESMapperComponent> ent, ref PlayerDetachedEvent args)
    {
        RemCompDeferred(ent, ent.Comp);
    }

    private void OnPermsChanged(AdminPermsChangedEventArgs args)
    {
        if (args.Player.AttachedEntity is { } player && !_admin.HasAdminFlag(args.Player, AdminFlags.Mapping))
            RemComp<ESMapperComponent>(player);
    }

    protected override void RefreshMoved(Entity<MapGridComponent> grid, IEnumerable<EntityUid> moved, Vector2i offset)
    {
        var anchored = moved.Where(uid => !TerminatingOrDeleted(uid) && Transform(uid).Anchored).ToList();
        foreach (var uid in anchored)
        {
            if (_nodeQuery.TryComp(uid, out var nodes))
            {
                foreach (var node in nodes.Nodes.Values)
                {
                    _nodeGroup.QueueReflood(node);
                }
            }

            if (!_airtightQuery.TryComp(uid, out var airtight))
                continue;

            var tile = airtight.LastPosition.Tile;
            _airtight.InvalidatePosition(grid.AsNullable(), tile - offset);
            _airtight.InvalidatePosition(grid.AsNullable(), tile);
            var ev = new AirtightChanged(uid, airtight, false, airtight.LastPosition);
            RaiseLocalEvent(uid, ref ev, true);
        }

        _extensionCable.Reconnect(anchored);
    }
}
