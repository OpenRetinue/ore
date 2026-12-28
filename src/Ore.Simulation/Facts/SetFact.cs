// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.State;

namespace Ore.Simulation.Facts;

/// <summary>Asks for another value of a fact.</summary>
/// <param name="Fact">The fact.</param>
/// <param name="Value">The value, as <see cref="FactDefinition"/> says.</param>
/// <param name="Of">Who has it. For a fact of the world it can be left out.</param>
/// <param name="Source">Who does it, if anyone.</param>
public readonly record struct SetFact(FactDefinition Fact, float Value, EntityId Of = default, EntityId Source = default)
{
    /// <summary>Whether the value is added to what the fact has when this lands. Only a number can be added to.</summary>
    public bool Adds { get; init; }

    /// <summary>Whether a fact that only rises may fall, such as for a quest that starts anew.</summary>
    public bool MayFall { get; init; }

    /// <summary>The value that the fact has after this, for an operation that sets facts along with its own state through
    /// <see cref="Rules.OperationChanges.SetFact"/>.</summary>
    /// <param name="before">The value before.</param>
    /// <returns>The value before if the new one does not fit the fact.</returns>
    public float GetAfter(float before)
    {
        float asked = GetAsked(before);
        return !Fact.Fits(asked) ? before : Fact.OnlyRises && !MayFall ? MathF.Max(before, asked) : asked;
    }

    internal float GetAsked(float before) => Adds ? before + Value : Value;
}
