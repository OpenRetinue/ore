// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.State;

namespace Ore.Simulation.Rules;

/// <summary>Something that was told in a world, as <see cref="WorldEvents"/> passes it on.</summary>
/// <param name="Tick">When it was told.</param>
/// <param name="Target">Whom it happened to. For what is told to one rule, the owner of that rule.</param>
/// <param name="Rule">The rule that it was told to alone, such as the one that ended, or the default.</param>
/// <param name="Event">What happened.</param>
public readonly record struct WorldEvent<TEvent>(long Tick, EntityId Target, EntityId Rule, TEvent Event)
    where TEvent : struct;
