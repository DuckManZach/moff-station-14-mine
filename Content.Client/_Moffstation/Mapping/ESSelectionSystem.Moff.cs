using System.Numerics;
using Content.Client._Moffstation.Mapping;
using Content.Shared._ES.Mapping;
using JetBrains.Annotations;
using Robust.Shared.Map.Components;
using Robust.Shared.Network;

// ReSharper disable once CheckNamespace
namespace Content.Client._ES.Mapping;

public sealed partial class ESSelectionSystem
{
    [Dependency] private IClientNetManager _clientNet = default!;

    private MapEditorMovePreviewOverlay _movePreviewOverlay = default!;

    [SubscribeLocalEvent]
    private void OnMapperStartup(Entity<ESMapperComponent> ent, ref ComponentStartup args)
    {
        if (ent.Owner == _player.LocalEntity)
            AddOverlays();
    }

    [SubscribeLocalEvent]
    private void OnMapperShutdown(Entity<ESMapperComponent> ent, ref ComponentShutdown args)
    {
        if (ent.Owner != _player.LocalEntity)
            return;

        RemoveOverlays();
        if (args.LifeStage < EntityLifeStage.Terminating)
            OnMapperDetach?.Invoke();
    }

    /// Turns selecting on or off. Turning it off also drops the selection.
    [PublicAPI]
    public void SetSelecting(bool enabled)
    {
        if (_clientNet.IsConnected)
            RaiseNetworkEvent(new MapEditorSelectEvent(enabled));
    }

    /// Drops the box or the move preview if there is one, or else the selection.
    [PublicAPI]
    public bool CancelSelection()
    {
        if (_player.LocalEntity is not { } player || !_mapper.TryComp(player, out var mapper))
            return false;

        if (mapper.SelectionState is ESSelectionState.Selecting or ESSelectionState.Moving or ESSelectionState.Placing)
        {
            RaisePredictiveEvent(new ESMappingEnableSelectionMessage());
            return true;
        }

        if (mapper.ActiveEntitySelection == null && mapper.ActiveGridSelection == null)
            return false;

        // An empty box selects nothing.
        RaisePredictiveEvent(new ESMappingStartSelectionMessage(GetNetCoordinates(Transform(player).Coordinates), Angle.Zero));
        RaisePredictiveEvent(new ESMappingStopSelectionMessage());
        return true;
    }

    /// Drops the move preview, but keeps the selection.
    [PublicAPI]
    public bool CancelMove()
    {
        if (!_mapper.TryComp(_player.LocalEntity, out var mapper) ||
            mapper.SelectionState is not (ESSelectionState.Moving or ESSelectionState.Placing))
        {
            return false;
        }

        RaisePredictiveEvent(new ESMappingEnableSelectionMessage());
        return true;
    }

    [PublicAPI]
    public bool CanPlaceSelection()
    {
        return _mapper.TryComp(_player.LocalEntity, out var mapper) && GetMoveDelta(mapper) != Vector2.Zero;
    }

    /// Moves the selection to where its preview is.
    [PublicAPI]
    public bool PlaceSelection()
    {
        if (!CanPlaceSelection())
            return false;

        RaisePredictiveEvent(new MapEditorPlaceSelectionMessage());
        return true;
    }

    // Tiles and anchored entities are only moved by the server.
    protected override void RefreshMoved(Entity<MapGridComponent> grid, IEnumerable<EntityUid> moved, Vector2i offset)
    {
    }
}
