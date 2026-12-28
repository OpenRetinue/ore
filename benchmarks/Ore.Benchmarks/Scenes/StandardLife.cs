// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation;
using Ore.Simulation.Actors;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Benchmarks.Scenes;

internal sealed class StandardLife : Value<FullLife>
{
    protected override void Describe(in FullLife question, QuestionScope scope) => scope.AddTarget(question.Of);

    protected override double GetBase(in FullLife question, WorldView world) => 100;
}
