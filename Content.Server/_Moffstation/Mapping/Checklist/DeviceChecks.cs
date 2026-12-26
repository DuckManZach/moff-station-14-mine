using System.Linq;
using Content.Server.Atmos.Monitor.Components;
using Content.Server.DeviceLinking.Components;
using Content.Server.Power.Components;
using Content.Server.Power.Nodes;
using Content.Server.SurveillanceCamera;
using Content.Shared.Conveyor;
using Content.Shared.DeviceConfigurator.Components;
using Content.Shared.DeviceLinking.Components;
using Content.Shared.DeviceNetwork;
using Content.Shared.DeviceNetwork.Components;
using Content.Shared.Doors.Components;
using Content.Shared.NodeContainer;
using Content.Shared.SurveillanceCamera.Components;
using Robust.Shared.Prototypes;

namespace Content.Server._Moffstation.Mapping.Checklist;

/// Finds APCs, substations and SMESes that are missing a cable.
public sealed partial class PowerCableCheck : MappingCheck
{
    [Dependency] private EntityQuery<NodeContainerComponent> _nodeQuery;
    [Dependency] private EntityQuery<PowerMonitoringDeviceComponent> _deviceQuery;
    [Dependency] private EntityQuery<PowerNetworkBatteryComponent> _batteryQuery;

    public override IEnumerable<MappingProblem> Run(MappingCheckContext context)
    {
        foreach (var uid in context.Entities)
        {
            // Only things that pass power on need a cable on both ends. Tesla coils are stored without one.
            if (!_batteryQuery.HasComp(uid) ||
                !_deviceQuery.TryComp(uid, out var device) ||
                string.IsNullOrEmpty(device.SourceNode) ||
                string.IsNullOrEmpty(device.LoadNode) ||
                !_nodeQuery.TryComp(uid, out var nodes))
            {
                continue;
            }

            foreach (var node in nodes.Nodes.Values)
            {
                if (IsConnected(node))
                    continue;

                var text = Loc.GetString("map-editor-check-cable", ("device", GetName(uid)), ("cable", node.NodeGroupID.ToString()));
                yield return Report(uid) with { Text = text };
            }
        }
    }

    private static bool IsConnected(Node node)
    {
        return node switch
        {
            // A SMES gets its power through a terminal next to it, which needs a cable of its own.
            CableTerminalPortNode => node.ReachableNodes.Any(terminal => terminal.ReachableNodes.OfType<CableNode>().Any()),
            CableDeviceNode { Enabled: true } => node.ReachableNodes.Count > 0,
            _ => true,
        };
    }
}

/// Finds machines that no LV cable reaches.
public sealed partial class PowerReceiverCheck : MappingCheck
{
    [Dependency] private EntityQuery<ApcPowerReceiverComponent> _powerQuery;
    [Dependency] private EntityQuery<ExtensionCableReceiverComponent> _receiverQuery;

    public override IEnumerable<MappingProblem> Run(MappingCheckContext context)
    {
        foreach (var uid in context.Entities)
        {
            if (_powerQuery.TryComp(uid, out var power) &&
                power is { NeedsPower: true, PowerDisabled: false } &&
                _receiverQuery.TryComp(uid, out var receiver) &&
                receiver is { Connectable: true, Provider: null })
            {
                yield return Report(uid);
            }
        }
    }
}

/// Finds buttons that do nothing, and conveyors and blast doors that nothing controls.
public sealed partial class DeviceLinkCheck : MappingCheck
{
    [Dependency] private EntityQuery<AutoLinkReceiverComponent> _autoReceiverQuery;
    [Dependency] private EntityQuery<AutoLinkTransmitterComponent> _autoTransmitterQuery;
    [Dependency] private EntityQuery<ConveyorComponent> _conveyorQuery;
    [Dependency] private EntityQuery<DeviceLinkSinkComponent> _sinkQuery;
    [Dependency] private EntityQuery<DeviceLinkSourceComponent> _sourceQuery;
    [Dependency] private EntityQuery<DoorComponent> _doorQuery;
    [Dependency] private EntityQuery<FirelockComponent> _firelockQuery;
    [Dependency] private EntityQuery<SignalSwitchComponent> _switchQuery;
    [Dependency] private EntityQuery<TwoWayLeverComponent> _leverQuery;

    public override IEnumerable<MappingProblem> Run(MappingCheckContext context)
    {
        foreach (var uid in context.Entities)
        {
            // These are only linked once the map is initialized.
            if (_autoReceiverQuery.HasComp(uid) || _autoTransmitterQuery.HasComp(uid))
                continue;

            var isSwitch = _switchQuery.HasComp(uid) || _leverQuery.HasComp(uid);
            var isControlled = _conveyorQuery.HasComp(uid) ||
                               _doorQuery.TryComp(uid, out var door) && !door.ClickOpen && !_firelockQuery.HasComp(uid);

            if (isSwitch && _sourceQuery.TryComp(uid, out var source) && source.LinkedPorts.Count == 0 ||
                isControlled && _sinkQuery.TryComp(uid, out var sink) && sink.LinkedSources.Count == 0)
            {
                yield return Report(uid);
            }
        }
    }
}

/// Finds air and fire alarms that aren't connected to anything.
public sealed partial class AlarmCheck : MappingCheck
{
    [Dependency] private EntityQuery<AirAlarmComponent> _airAlarmQuery;
    [Dependency] private EntityQuery<DeviceListComponent> _listQuery;
    [Dependency] private EntityQuery<FireAlarmComponent> _fireAlarmQuery;

    public override IEnumerable<MappingProblem> Run(MappingCheckContext context)
    {
        foreach (var uid in context.Entities)
        {
            if ((_airAlarmQuery.HasComp(uid) || _fireAlarmQuery.HasComp(uid)) &&
                _listQuery.TryComp(uid, out var list) &&
                list.Devices.Count == 0)
            {
                yield return Report(uid);
            }
        }
    }
}

/// Finds cameras that can't be watched, because their network has no router.
public sealed partial class CameraCheck : MappingCheck
{
    [Dependency] private IPrototypeManager _prototype = default!;

    [Dependency] private EntityQuery<DeviceNetworkComponent> _networkQuery;
    [Dependency] private EntityQuery<SurveillanceCameraComponent> _cameraQuery;
    [Dependency] private EntityQuery<SurveillanceCameraRouterComponent> _routerQuery;

    public override IEnumerable<MappingProblem> Run(MappingCheckContext context)
    {
        var routed = new HashSet<ProtoId<DeviceFrequencyPrototype>>();
        foreach (var uid in context.Entities)
        {
            if (_routerQuery.TryComp(uid, out var router) && router.SubnetFrequencyId is { } frequency)
                routed.Add(frequency);
        }

        foreach (var uid in context.Entities)
        {
            if (!_cameraQuery.HasComp(uid) || !_networkQuery.TryComp(uid, out var network))
                continue;

            if (network.ReceiveFrequencyId is not { } frequency)
                yield return Report(uid) with { Text = Loc.GetString("map-editor-check-camera-no-network") };
            else if (!routed.Contains(frequency))
                yield return Report(uid) with { Text = Loc.GetString("map-editor-check-camera-no-router", ("network", GetName(frequency))) };
        }
    }

    private string GetName(ProtoId<DeviceFrequencyPrototype> frequency)
    {
        return _prototype.Resolve(frequency, out var proto) && proto.Name is { } name ? Loc.GetString(name) : frequency.Id;
    }
}
