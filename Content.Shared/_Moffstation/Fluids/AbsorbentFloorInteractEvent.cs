using Robust.Shared.Map;

namespace Content.Shared._Moffstation.Fluids;

/// Raised on an absorbent used on a floor tile that has no puddle, so other systems can clean what's there.
[ByRefEvent]
public record struct AbsorbentFloorInteractEvent(EntityUid User, EntityCoordinates ClickLocation, bool Handled = false);
