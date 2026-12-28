// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;

namespace Ore.Simulation.Rules;

/// <summary>A rule whose contributions depend on nothing but what <see cref="KeptValues"/> follows or is told of.</summary>
internal interface ISteadyContributor
{
    /// <summary>The only kept value that a use contributes to.</summary>
    DefinitionId GetValueOf(RuleParameters parameters);
}
