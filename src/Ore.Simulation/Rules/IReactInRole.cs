// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.Simulation.Rules;

/// <summary>Reacts to something that the owner had another part in than to have it happen to it.</summary>
public interface IReactInRole<TEvent, TRole>
    where TEvent : struct
    where TRole : struct, IRole
{
    /// <summary>Does what the rule does about it.</summary>
    /// <param name="rule">The use that reacts.</param>
    /// <param name="happened">What happened.</param>
    /// <param name="role">What part the owner had in it.</param>
    void ReactInRole(RuleContext rule, in TEvent happened, TRole role);
}
