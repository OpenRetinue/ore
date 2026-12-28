// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.Actors;
using Ore.Simulation.Rules;

namespace Ore.Simulation.Definitions;

/// <summary>Removes its owner after a while, for <see cref="Ragdolls.DeathBodyKind.Remove"/>. The engine attaches it to somebody who dies, and it ends when
/// they come back to life. Content calls it <c>ore:vanishing</c>.</summary>
/// <param name="Seconds">How long the body still lies there.</param>
/// <param name="Spread">How many seconds earlier or later it goes at most.</param>
internal sealed record Vanishing(float Seconds, float Spread = 0) : RuleParameters;

[NoAllocation]
internal sealed class VanishingRule : Rule<Vanishing>, IReactTo<Attached>, IReactTo<Revived>, IReactToTimer<VanishingRule.Clock>
{
    internal const string Name = "ore:vanishing";

    private static readonly StackId Stack = new(Name);

    internal enum Clock
    {
        Over,
    }

    protected internal override bool IsLasting(Vanishing parameters) => true;

    protected internal override Lifetime? GetLifetime(Vanishing parameters) => Lifetime.UntilRemoved;

    protected internal override SleepReasons GetStaysAwakeWhile(Vanishing parameters) => SleepReasons.OwnerDead | SleepReasons.OwnerAway;

    protected internal override StackId? GetStack(Vanishing parameters) => Stack;

    public void React(RuleContext rule, in Attached happened)
    {
        (float seconds, float spread) = Parameters(rule);
        rule.StartTimer(Clock.Over, spread > 0 ? seconds + (float)(spread * ((2 * rule.Random.NextDouble()) - 1)) : seconds, countsWhileAsleep: true);
    }

    public void React(RuleContext rule, in Revived happened) => rule.End();

    public void ReactToTimer(RuleContext rule, Clock timer, int times) => rule.Remove(rule.Owner);
}
