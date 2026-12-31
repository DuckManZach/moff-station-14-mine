using Content.Shared.Mind.Components;

namespace Content.Shared._DV.Mind;

/// Raised on a body when its mind state is refreshed, whether or not the state changed.
[ByRefEvent]
public readonly record struct MindStateUpdatedEvent(MindState State);
