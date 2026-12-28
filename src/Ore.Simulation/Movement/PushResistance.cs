// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Movement;

/// <summary>How likely somebody resists a <see cref="Push"/>, from 0 to 1, drawn when it begins. The base is 0.</summary>
/// <param name="Target">Who would be pushed.</param>
/// <param name="Source">Who pushes them, if anybody.</param>
/// <param name="Kind">The <see cref="Push.Kind"/>, or empty.</param>
public readonly record struct PushResistance(EntityId Target, EntityId Source, string Kind) : INamesParticipants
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

internal sealed class PushResistanceValue : Value<PushResistance>
{
    protected internal override void Describe(in PushResistance question, QuestionScope scope) => question.Describe(scope);

    protected internal override double GetBase(in PushResistance question, WorldView world) => 0;
}
