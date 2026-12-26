// ReSharper disable once CheckNamespace
namespace Content.Shared.SubFloor;

public abstract partial class SharedSubFloorHideSystem
{
    /// Anchored entities can be moved without being unanchored first, such as by the map editor.
    [SubscribeLocalEvent]
    private void OnMove(Entity<SubFloorHideComponent> ent, ref MoveEvent args)
    {
        if (args.Component.Anchored && !args.OnlyRotation)
            UpdateFloorCover(ent, ent.Comp, args.Component);
    }
}
