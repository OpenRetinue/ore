// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.AI.Decisions;

/// <summary>Of what the brains of a game are warned, so that they decide after their reaction time and not only at their next period. A brain decides for a warning only if something in it answers that, see
/// <see cref="ChoiceEvents"/>. Without a warning a brain still sees the same at its next period.</summary>
[Flags]
public enum BrainWarnings
{
    /// <summary>Of nothing.</summary>
    None = 0,

    /// <summary>A shot of an enemy is aimed at them, or at somebody of their group or whom they guard.</summary>
    Shots = 1,

    /// <summary>A sign of what an enemy is going to do has appeared near them.</summary>
    Telegraphs = 2,

    /// <summary>They have come into such a sign that stood already.</summary>
    EnteredTelegraphs = 4,

    /// <summary>An enemy winds up for a blow at them. It is told for each blow, and off unless a game asks for it.</summary>
    Blows = 8,
}
