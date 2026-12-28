// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.


using Ore.Simulation.State;

namespace Ore.Simulation.Rules;

/// <summary>Asks how much of an amount somebody gets back per second, for <see cref="RuleSchemaBuilder.AddRegaining(Amount, Value{Regain}, float, float)"/>. Below 0 it is taken. Rules
/// contribute to it through <see cref="IContribute{TQuestion}"/>.</summary>
/// <param name="Of">Who has it.</param>
/// <param name="Amount">The amount.</param>
public readonly record struct Regain(EntityId Of, Amount Amount);
