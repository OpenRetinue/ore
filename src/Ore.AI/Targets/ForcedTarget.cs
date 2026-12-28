// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.AI.Decisions;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.AI.Targets;

/// <summary>Its owner attacks nobody but whoever gave them this, whatever <see cref="AgainstEnemies.Only"/> says, as after a taunt. Of several the last one counts. It ends when
/// the giver is dead, gone or forgotten. A status gives it for a while. Content calls it <c>ai:forced-target</c>.</summary>
public sealed record ForcedTarget : RuleParameters
{
    /// <summary>Whether it counts only while the owner sees the giver.</summary>
    public bool NeedsSight { get; init; }

    /// <summary>Whether the owner breaks off an ability to go for the giver, if they can. Otherwise they finish it first.</summary>
    public bool InterruptsAbility { get; init; }
}

internal sealed class ForcedTargetRule(Brains brains)
    : Rule<ForcedTarget>, IReactTo<Attached>, IReactTo<Awoke>, IReactTo<Renewed>, IReactTo<Forgotten>, IReactToWatched<Removed>
{
    private readonly Brains _brains = brains;

    public void React(RuleContext rule, in Attached happened) => Begin(rule);

    public void React(RuleContext rule, in Awoke happened) => Begin(rule);

    // Another may have given it anew.
    public void React(RuleContext rule, in Renewed happened) => Begin(rule);

    private void Begin(RuleContext rule)
    {
        if (rule.Source == default || rule.Source == rule.Owner)
        {
            rule.End();
            return;
        }
        rule.WatchSource();
        rule.Request(_brains.Rethink, new Rethink(rule.Owner, rule.Source)).MayBeRefused();
    }

    public void React(RuleContext rule, in Forgotten happened) => EndIfFrom(rule, happened.Other);

    public void ReactToWatched(RuleContext rule, EntityId watched, in Removed happened) => EndIfFrom(rule, watched);

    private static void EndIfFrom(RuleContext rule, EntityId who)
    {
        if (who == rule.Source)
        {
            rule.End();
        }
    }
}
