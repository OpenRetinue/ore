// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Simulation.Combat;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Actors;

/// <summary>Asks for healing of an actor that is not dead, through <see cref="Life.Heal"/>. Rules contribute to the amount
/// through <see cref="IContribute{TQuestion}"/>.</summary>
/// <param name="Target">Who is healed.</param>
/// <param name="Amount">How much, before anything is contributed.</param>
public readonly record struct Heal(EntityId Target, double Amount)
{
    /// <summary>Who does it, if anyone.</summary>
    public EntityId Source { get; init; }

    /// <summary>What it is done with, such as a potion.</summary>
    public EntityId Means { get; init; }

    /// <inheritdoc cref="Strike.Ability"/>
    public DefinitionId Ability { get; init; }
}
