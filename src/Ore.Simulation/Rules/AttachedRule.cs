// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.Simulation.Rules;

/// <summary>Which rule an entity is a use of, and its parameters.</summary>
internal readonly record struct AttachedRule(RuleDeclaration Declaration, RuleParameters Parameters);
