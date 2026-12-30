// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;

namespace Ore.Simulation.Rules;

/// <summary>Which rule an entity is a use of, and its parameters.</summary>
internal readonly record struct AttachedRule(RuleDeclaration Declaration, RuleParameters Parameters)
{
    /// <summary>The attributes that it has named, or null if the rule names none and is asked about all.</summary>
    public DefinitionId[]? Attributes { get; init; }
}
