// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Things;

/// <summary>Asks how long a <see cref="Cooldown"/> lasts when it begins, such as for haste. Rules contribute to it through
/// <see cref="IContribute{TQuestion}"/>. With 0 or less there is none.</summary>
/// <param name="Of">Who or what has to wait.</param>
/// <param name="What">What it is for.</param>
/// <param name="Base">The seconds without any contribution.</param>
public readonly record struct CooldownSeconds(EntityId Of, DefinitionId What, float Base);

internal sealed class CooldownSecondsValue : Value<CooldownSeconds>
{
    protected internal override void Describe(in CooldownSeconds question, QuestionScope scope) => scope.AddTarget(question.Of);

    protected internal override double GetBase(in CooldownSeconds question, WorldView world) => question.Base;
}
