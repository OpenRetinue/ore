// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Navigation;
using Ore.Simulation.State;

namespace Ore.AI;

/// <summary>What an actor knows about somebody else now.</summary>
/// <param name="Memory">The use that keeps everything that the actor knows.</param>
/// <param name="Other">Who it is, who may be gone, or the default if it is only known where somebody is.</param>
/// <param name="How">How they were noticed last.</param>
/// <param name="Place">Where they were last seen or said to be.</param>
/// <param name="IsSeen">Whether they were in sight at the last look.</param>
/// <param name="IsNear">Whether they were within <see cref="Sight.Near"/> at the last look.</param>
/// <param name="Threat">How much of a threat they are now.</param>
/// <param name="SecondsSinceThreat">The seconds since that last rose, or infinity if it never did.</param>
public readonly record struct KnownOther(
    EntityId Memory, EntityId Other, DefinitionId How, NavigationPlace Place, bool IsSeen, bool IsNear, double Threat, double SecondsSinceThreat);
