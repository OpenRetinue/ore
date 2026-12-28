// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.Simulation.Rules;

/// <summary>Reacts to something that happened.</summary>
public interface IReactTo<TEvent>
    where TEvent : struct
{
    /// <summary>Does what the rule does about it, after it happened to the owner.</summary>
    /// <param name="rule">The use that reacts.</param>
    /// <param name="happened">What happened.</param>
    void React(RuleContext rule, in TEvent happened);
}
