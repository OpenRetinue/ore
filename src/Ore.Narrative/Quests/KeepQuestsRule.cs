// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation;
using Ore.Simulation.Facts;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Narrative.Quests;

[NoAllocation]
internal sealed class KeepQuestsRule(QuestLog log)
    : Rule<KeepQuests>, IReactTo<Attached>, IReactTo<FactChanged>, IReactTo<QuestChanged>, IReactTo<RewardsDue>, IReactTo<QuestActs>, IReactTo<QuestsDue>,
        IReactToTimer<KeepQuestsTimer>
{
    private static readonly Refusal HasQuests = new("the world has its quests already") { Kind = new("ore:same-as-present") };

    public const string Name = "narrative:quests";

    private const float SecondsBetweenLooks = 0.5f;

    private readonly QuestLog _log = log;
    private readonly ReportingGiver _giver = new(Report);

    protected override Lifetime? GetLifetime(KeepQuests parameters) => Lifetime.UntilRemoved;

    protected override StackId? GetStack(KeepQuests parameters) => new(Name);

    protected override Refusal? Check(KeepQuests parameters, EntityId owner, WorldView world) =>
        owner == world.Entity ? null : NotTheWorld();

    // Made when the rule is put on something that is not the world.
    [IgnoreAllocation]
    private static Refusal NotTheWorld() => new("only the world has quests") { IsMistake = true };

    protected override StackAnswer Meet(PresentRule present, in ArrivingRule<KeepQuests> arriving) =>
        StackAnswer.KeepPresent(HasQuests);

    public void React(RuleContext rule, in Attached happened)
    {
        rule.StartTimer(KeepQuestsTimer.Look, SecondsBetweenLooks, repeat: true);
        Looking.Of(rule.World).All = true;
        _log.LookAtThoseDue(rule);
    }

    public void React(RuleContext rule, in FactChanged happened)
    {
        Looking looking = Looking.Of(rule.World);
        if (!looking.Facts.Contains(happened.Fact.Id.Value))
        {
            looking.Facts.Add(happened.Fact.Id.Value);
        }
        _log.LookAtThoseDue(rule);
    }

    public void React(RuleContext rule, in QuestChanged happened)
    {
        Looking.Of(rule.World).ForQuests = true;
        _log.LookAtThoseDue(rule);
    }

    public void React(RuleContext rule, in QuestsDue happened)
    {
        Looking looking = Looking.Of(rule.World);
        looking.FollowedIn = -1;
        looking.All |= happened.All;
        _log.LookAtThoseDue(rule);
    }

    public void React(RuleContext rule, in RewardsDue happened) => _log.Do(rule, happened.Quest, happened.Outcome);

    public void React(RuleContext rule, in QuestActs happened) => _log.Do(rule, happened, _giver);

    // Made when something that a quest does at its end is refused.
    [IgnoreAllocation]
    private static void Report(RuleContext rule, Refusal why) => rule.Warn($"Something that the end of a quest does was refused: {why.Reason}.");

    public void ReactToTimer(RuleContext rule, KeepQuestsTimer timer, int times)
    {
        Looking.Of(rule.World).ForWhatIsNotTold = true;
        _log.LookAtThoseDue(rule);
    }
}
