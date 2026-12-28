// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Simulation.Combat;
using Ore.Simulation.State;

namespace Ore.AI.Threats;

/// <summary>Asks how much of a threat somebody becomes to an observer by something that they did. Rules of both contribute to it through
/// <see cref="Simulation.Rules.IContribute{TQuestion}"/>: the observer is the target of the question.</summary>
/// <param name="Observer">Who feels it.</param>
/// <param name="Source">Who did it.</param>
/// <param name="Kind">What they did, such as <see cref="NoticedBy.Harm"/>, or <see cref="NoticedBy.Friend"/> for a share of the harm to somebody else.</param>
/// <param name="Amount">How much of it, such as the life that was lost. It is above 0.</param>
public readonly record struct ThreatMade(EntityId Observer, EntityId Source, DefinitionId Kind, double Amount)
{
    /// <summary>The harm that it comes from, such as for its ability, or null for anything else. A group with <see cref="SharedAwareness"/> tells of the harm to several at once, and
    /// then it is that to the first of them.</summary>
    public HarmContext? Harm { get; init; }

    /// <inheritdoc cref="Provocation.Healed"/>
    public EntityId Healed { get; init; }

    /// <summary><inheritdoc cref="Provocation.IsOnlooker" path="/summary/node()"/> Then rules change a threat, but make none out of nothing.</summary>
    public bool IsOnlooker { get; init; }
}
