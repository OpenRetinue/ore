// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.Dialogue;

/// <summary>How a written talk behaves.</summary>
public sealed record ConversationSettings
{
    /// <summary>Whether the world should stand still. The game sees to that, with <see cref="Simulation.World.StepPaused"/>.</summary>
    public bool StopsWorld { get; init; }

    /// <summary>Whether an attack on somebody in the talk, or on a member of the speaker's group, ends it.</summary>
    public bool EndsWhenAttacked { get; init; } = true;

    /// <summary>Whether the speaker and the listener turn to each other first, such as not for somebody who sits.</summary>
    public bool Turns { get; init; } = true;

    /// <summary>Whether the party of the speaker comes along when the speaker walks up, and the talk begins when all are there.</summary>
    public bool GathersParty { get; init; }

    /// <summary>After how many seconds a line goes on by itself, or null if somebody has to say so.</summary>
    public float? SecondsPerLine { get; init; }
}
