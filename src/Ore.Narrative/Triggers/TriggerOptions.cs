// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation;
using Ore.Simulation.State;
using Ore.Simulation.Things;
using Ore.Simulation.TimeOfDay;

namespace Ore.Narrative.Triggers;

/// <summary>What the triggers of a game need.</summary>
public sealed record TriggerOptions
{
    /// <summary>The folder of the triggers.</summary>
    public string Folder { get; init; } = "triggers";

    /// <summary>The things that triggers name.</summary>
    public required Levels Levels { get; init; }

    /// <summary>The clock whose hours a <see cref="TriggerCause.Hour"/> means, or null for a game without one.</summary>
    public WorldClock? Clock { get; init; }

    /// <summary>Those for whom <see cref="TriggerCause.Who"/> can say that a volume is, such as <c>party</c>, and who is one of them.</summary>
    public IReadOnlyDictionary<string, Func<WorldView, EntityId, bool>> Kinds { get; init; } = new Dictionary<string, Func<WorldView, EntityId, bool>>();
}
