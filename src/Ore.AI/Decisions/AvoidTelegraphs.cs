// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text.Json.Serialization;

namespace Ore.AI.Decisions;

/// <summary>Walks out of the signs of what enemies are going to do, such as a red circle under a meteor, by the shortest way that is free. Whoever cannot get out in time goes on to
/// the next choice, such as to raise a shield. Content calls it <c>ai:avoid-telegraphs</c>.</summary>
public sealed record AvoidTelegraphs : ChoiceSettings
{
    /// <summary>In metres per second, or null for the speed with which they walk to use an ability.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public float? Speed { get; init; }

    /// <summary>How far from a sign the edge of their body is in the end, in metres.</summary>
    public float Margin { get; init; } = 0.3f;

    /// <summary>Whether they stand still while an order of a later choice would have them in a sign as it ends. What they can do from where they are goes on.</summary>
    public bool Waits { get; init; } = true;

    /// <inheritdoc/>
    protected internal override string? FindFault() =>
        Speed is { } speed && !(speed > 0 && float.IsFinite(speed)) ? "'speed' is above 0, and finite"
        : !(Margin >= 0 && float.IsFinite(Margin)) ? "'margin' is 0 or more, and finite"
        : null;
}
