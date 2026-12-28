// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.State;

namespace Ore.Simulation.Rules;

/// <summary>Asks for an amount of somebody to rise or fall, such as 10 fury for a blow. It stays between 0 and its maximum.
/// <see cref="AmountChanged"/> tells of it, <see cref="AmountFilled"/> when it is full, and <see cref="AmountEmptied"/> when nothing is left. Rules contribute to the number through
/// <see cref="IContribute{TQuestion}"/>. Life is healed and harmed instead.</summary>
/// <param name="Who">Who has it.</param>
/// <param name="Amount">The amount.</param>
/// <param name="By">How much, below 0 to take, before anything is contributed.</param>
public readonly record struct ChangeAmount(EntityId Who, Amount Amount, double By)
{
    /// <summary>Who does it, if anyone.</summary>
    public EntityId Source { get; init; }

    /// <summary>What it is done with, such as a potion.</summary>
    public EntityId Means { get; init; }
}
