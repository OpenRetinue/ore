// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text.Json.Serialization;
using Ore.Content;
using Ore.Simulation.Commands;

namespace Ore.Narrative.Scenes;

/// <summary>Whose hand stays on what, see <see cref="SceneStep.ReachFor"/>. It counts for whoever the scene holds at the moment.</summary>
public sealed record StepReach : IStepAim
{
    /// <summary>Who reaches: one role that the scene holds, or several.</summary>
    [JsonConverter(typeof(OneOrMoreJsonConverter<string>))]
    public required IReadOnlyList<string> Who { get; init; }

    /// <summary>With which hand. Without it that is the right one, and without <see cref="At"/> too it is both.</summary>
    public ReachHand? Hand { get; init; }

    /// <summary>To whom or what, written as <see cref="StepGaze.At"/>. The hand goes along with what moves. Without it the hand lets go.</summary>
    [JsonConverter(typeof(NameOrPointJsonConverter))]
    public string? At { get; init; }

    /// <summary>How many metres the palm stays away from it.</summary>
    public float Distance { get; init; }

    /// <summary>Whether the palm turns to it. Otherwise the hand is bent as in the clip.</summary>
    public bool TurnsPalm { get; init; }

    /// <summary>For how long, or null until the next reach of the same hand.</summary>
    public float? Seconds { get; init; }

    internal bool Uses(ReachHand hand) => (Hand ?? (At is null ? ReachHand.Both : ReachHand.Right)) is var own && (own == ReachHand.Both || own == hand);
}

/// <summary>The hands of a <see cref="StepReach"/>.</summary>
public enum ReachHand
{
    /// <summary>The right one.</summary>
    Right,

    /// <summary>The left one.</summary>
    Left,

    /// <summary>Both, to the same place.</summary>
    Both,
}
