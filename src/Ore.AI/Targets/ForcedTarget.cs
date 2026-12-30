// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.AI.Decisions;
using Ore.AI.Moods;
using Ore.Simulation.Actors;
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
    : Rule<ForcedTarget>, IReactTo<Attached>, IReactTo<Awoke>, IReactTo<Renewed>, IReactTo<Forgotten>, IReactToWatched<Died>, IReactToWatched<Removed>
{
    private readonly Brains _brains = brains;

    public void React(RuleContext rule, in Attached happened) => Begin(rule, isAskedByMood: GameMoods.HasGiven(rule.World, rule.Owner, rule.World.GetAttachedBy(rule.Id)));

    public void React(RuleContext rule, in Awoke happened) => Begin(rule, isAskedByMood: false);

    // Another may have given it anew.
    public void React(RuleContext rule, in Renewed happened) => Begin(rule, isAskedByMood: GameMoods.IsGiving(rule.World, rule.Owner));

    // For a brain with a delay of news a mood asks for the decision by itself, since it knows whether news has raised it.
    private void Begin(RuleContext rule, bool isAskedByMood)
    {
        if (rule.Source == default || rule.Source == rule.Owner || rule.World.IsDead(rule.Source))
        {
            rule.End();
            return;
        }
        rule.WatchSource();
        if (!(isAskedByMood && Brains.HasNewsDelay(rule.World, rule.Owner)))
        {
            rule.Request(_brains.Rethink, new Rethink(rule.Owner)).MayBeRefused();
        }
    }

    public void React(RuleContext rule, in Forgotten happened) => EndIfFrom(rule, happened.Other);

    // The owner need not know them, and then forgets nobody.
    public void ReactToWatched(RuleContext rule, EntityId watched, in Died happened) => EndIfFrom(rule, watched);

    public void ReactToWatched(RuleContext rule, EntityId watched, in Removed happened) => EndIfFrom(rule, watched);

    private static void EndIfFrom(RuleContext rule, EntityId who)
    {
        if (who == rule.Source)
        {
            rule.End();
        }
    }
}
