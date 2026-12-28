// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text.Json.Serialization;
using Ore.AI.Decisions;
using Ore.Simulation;
using Ore.Simulation.Actors;
using Ore.Simulation.Combat;
using Ore.Simulation.Orders;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.AI.Tests.Decisions;

public sealed partial class BrainTests
{
    private sealed record Fight(EntityId Target) : RuleParameters;

    private sealed record Dance : RuleParameters;

    private sealed record DanceWhenAlone(float Distance) : ChoiceSettings;

    private enum FightTimer
    {
        Strike,
    }

    [JsonSerializable(typeof(bool))]
    private sealed partial class FightForms : JsonSerializerContext;

    // Walks to the target and strikes it twice a second.
    private sealed class FightRule(BrainTests test)
        : Rule<Fight, bool>, IReactTo<Attached>, IReactTo<ReachChanged>, IReactTo<StartedRuleEnded>, IReactToTimer<FightTimer>
    {
        private readonly BrainTests _test = test;

        protected override Refusal? Check(Fight parameters, EntityId owner, WorldView world) =>
            _test._refused.Contains(parameters.Target) ? new Refusal("not with them") : null;

        protected override Lifetime? GetLifetime(Fight parameters) => Lifetime.UntilDown;

        protected override StackId? GetStack(Fight parameters) => Line;

        public void React(RuleContext rule, in Attached happened)
        {
            if (!_test._standsStill)
            {
                rule.Attach(rule.Owner, new Approach(Parameters(rule).Target, 1.5f, 4), Lasts.WhileAwake);
            }
            rule.StartTimer(FightTimer.Strike, 0.5f, repeat: true);
        }

        public void React(RuleContext rule, in ReachChanged happened) => SetState(rule, happened.IsInReach);

        public void React(RuleContext rule, in StartedRuleEnded happened) => rule.Fail(happened.Why ?? new Refusal("over"));

        public void ReactToTimer(RuleContext rule, FightTimer timer, int times)
        {
            if (State(rule))
            {
                rule.Request(_test._life.Harm, new Harm(Parameters(rule).Target, 1) { Source = rule.Owner }).MayBeRefused();
            }
        }
    }

    private sealed class DanceRule(BrainTests test) : Rule<Dance>, IReactTo<Attached>
    {
        private readonly BrainTests _test = test;

        protected override StackId? GetStack(Dance parameters) => Line;

        public void React(RuleContext rule, in Attached happened)
        {
            _test._dances++;
            if (_test._failsToDance)
            {
                rule.Fail(new Refusal("no music"));
            }
        }
    }

    private sealed class DanceWhenAloneChoice : Choice<DanceWhenAlone>
    {
        protected override Chosen Choose(in DecisionContext context, DanceWhenAlone settings)
        {
            List<EntityId> near = [];
            context.World.FindNear(context.World.GetPlace(context.Actor).Position, settings.Distance, near);
            return near.Count > 1 ? DecisionContext.No("somebody is there") : DecisionContext.Order(new Dance());
        }
    }

    private sealed record StrikeWeakest(double BelowShare = 1) : AgainstEnemies
    {
        protected override string? FindFault() => base.FindFault() ?? (BelowShare is > 0 and <= 1 ? null : "'belowShare' is above 0 and at most 1");
    }

    private sealed class StrikeWeakestChoice(Life life) : ChoiceAgainstEnemies<StrikeWeakest>
    {
        protected override double? GetScore(in DecisionContext context, StrikeWeakest settings, EntityId enemy, double threat) =>
            1 - (context.World.Get(enemy, life) / 100);

        protected override RuleParameters? MakeOrder(in DecisionContext context, StrikeWeakest settings, EntityId enemy) =>
            context.World.Get(enemy, life) > settings.BelowShare * 100 ? null
            : context.Present is Fight fight && fight.Target == enemy ? fight
            : new Fight(enemy);
    }

    private sealed record CountAsks : ChoiceSettings;

    private sealed class CountAsksChoice(BrainTests test) : Choice<CountAsks>
    {
        public override ChoiceEvents WakesOn => test._wakesOnLeader ? ChoiceEvents.LeaderChanged : ChoiceEvents.None;

        protected override Chosen Choose(in DecisionContext context, CountAsks settings)
        {
            test._asks++;
            test._askTicks.Add((context.Actor, context.World.Tick));
            return DecisionContext.No("nothing to do");
        }
    }

    private sealed class Full : Value<FullLife>
    {
        protected override void Describe(in FullLife question, QuestionScope scope) => scope.AddTarget(question.Of);

        protected override double GetBase(in FullLife question, WorldView world) => 100;
    }
}
