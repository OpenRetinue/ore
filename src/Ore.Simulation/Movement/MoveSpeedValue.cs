// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.Rules;

namespace Ore.Simulation.Movement;

internal sealed class MoveSpeedValue : Value<MoveSpeed>
{
    protected internal override void Describe(in MoveSpeed question, QuestionScope scope) => scope.AddTarget(question.Of);

    protected internal override double GetBase(in MoveSpeed question, WorldView world) => question.Base;
}
