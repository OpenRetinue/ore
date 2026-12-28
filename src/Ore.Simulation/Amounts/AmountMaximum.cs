// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;


using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Amounts;

/// <summary>Asks for the maximum of an amount from the content. Rules contribute to it through <see cref="IContribute{TQuestion}"/>.</summary>
/// <param name="Of">Who has it.</param>
/// <param name="Name">The id of the amount.</param>
public readonly record struct AmountMaximum(EntityId Of, DefinitionId Name);
