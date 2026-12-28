// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.Simulation.Rules;

/// <summary>Reacts to the rule's own timers, which <typeparamref name="TTimer"/> lists. Those due on the same tick come
/// in the order of their values. A save has the names, so renaming one needs a new version of the rule.</summary>
public interface IReactToTimer<TTimer>
    where TTimer : struct, Enum
{
    /// <param name="rule">The use of the rule.</param>
    /// <param name="timer">The timer that is due.</param>
    /// <param name="times">How often it was due since the last call. This is 1, unless it counted on while its rule was
    /// away.</param>
    void ReactToTimer(RuleContext rule, TTimer timer, int times);
}
