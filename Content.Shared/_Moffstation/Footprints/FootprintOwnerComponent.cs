using Robust.Shared.GameStates;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.Shared._Moffstation.Footprints;

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState, Access(typeof(FootprintSystem))]
public sealed partial class FootprintOwnerComponent : Component
{
    /// How many footprints the feet leave after stepping in a puddle.
    [DataField]
    public int MaxFootprints = 14;

    /// How many drag marks a lying body leaves after being dragged through a puddle.
    [DataField]
    public int MaxBodyprints = 6;

    /// Spawned on a tile to hold its prints.
    [DataField]
    public EntProtoId<FootprintComponent> FootprintPrototype = "Footprint";

    /// Sprite state of a footprint, in the footprint entity's RSI.
    [DataField]
    public string FootState = "foot";

    /// Sprite states a dragged body picks from at random.
    [DataField]
    public List<string> DragStates = new()
    {
        "dragging-1",
        "dragging-2",
        "dragging-3",
        "dragging-4",
        "dragging-5",
    };

    [DataField, AutoNetworkedField]
    public Color PrintColor = Color.White;

    [DataField, AutoNetworkedField]
    public int PrintsLeft;

    /// PrintsLeft when the last puddle was stepped in; prints fade from there.
    [DataField, AutoNetworkedField]
    public int PrintsFromPuddle;

    /// Grid position of the last print or puddle step; the next print is measured from here.
    [DataField, AutoNetworkedField]
    public EntityCoordinates? LastPrintPosition;

    [DataField]
    public float FootstepDistance = 0.5f;

    [DataField]
    public float DragDistance = 1f;

    [DataField]
    public float AlternateStepOffset = 0.0625f;
}
