// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Combat;

/// <summary>How likely somebody resists a <see cref="Hold"/>, from 0 to 1, drawn when it begins. The base is 0.</summary>
/// <param name="Target">Who would be held.</param>
/// <param name="Source">Who holds them, if anybody.</param>
/// <param name="Condition">The condition.</param>
public readonly record struct HoldResistance(EntityId Target, EntityId Source, string Condition) : INamesParticipants
{
    void INamesParticipants.Describe(QuestionScope scope) => Describe(scope);

    internal void Describe(QuestionScope scope)
    {
        scope.AddTarget(Target);
        if (Source != default)
        {
            scope.SetSource(Source);
        }
    }
}
