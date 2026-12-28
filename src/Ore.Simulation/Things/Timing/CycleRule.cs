// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Things.Timing;

internal sealed class CycleRule(TellOperation<CycleCame> come, TurnCycleOperation turn, Func<WorldView, EntityId, bool> isOfLevel)
    : Rule<Cycle, CycleState>, IReactTo<Attached>, IReactTo<TurnCycle>, IReactTo<Awoke>, IReactToTimer<CycleRule.Clock>
{
    // In which the things of a new world are made.
    private const long FirstStep = 1;

    private readonly TellOperation<CycleCame> _come = come;
    private readonly TurnCycleOperation _turn = turn;
    private readonly Func<WorldView, EntityId, bool> _isOfLevel = isOfLevel;

    internal enum Clock
    {
        Turn,
    }

    protected internal override Lifetime? GetLifetime(Cycle parameters) => Lifetime.UntilRemoved;

    protected internal override StackId? GetStack(Cycle parameters) => new("things:cycle");

    protected internal override StackAnswer Meet(PresentRule present, in ArrivingRule<Cycle> arriving) =>
        StackAnswer.KeepPresent(Refusal.Mistake("it has a cycle already"));

    public void React(RuleContext rule, in Attached happened)
    {
        // The regions make a row of spikes over several steps and again later, and they keep their wave. What has passed until now comes as one turn.
        if (_turn.Runs(rule.World, rule.Owner))
        {
            Start(rule, _isOfLevel(rule.World, rule.Owner) ? FirstStep : rule.World.Tick);
        }
    }

    public void React(RuleContext rule, in TurnCycle happened)
    {
        if (happened.IsOn == State(rule).IsRunning)
        {
            return;
        }
        if (happened.IsOn)
        {
            Start(rule, rule.World.Tick);
            rule.Request(_come, new CycleCame(rule.Owner, Turns: 0));
        }
        else
        {
            SetState(rule, default);
            rule.StopTimer(Clock.Turn);
        }
    }

    public void React(RuleContext rule, in Awoke happened) => _turn.DoWhatIsDue(rule);

    public void ReactToTimer(RuleContext rule, Clock timer, int times)
    {
        CycleState state = State(rule);
        // With the spread, a turn can come before its time.
        int turns = Math.Max(state.Turns + 1, Parameters(rule).CountTurns(SecondsSince(rule, state)));
        rule.Request(_come, new CycleCame(rule.Owner, turns - state.Turns));
        Wait(rule, state with { Turns = turns });
    }

    private static void Start(RuleContext rule, long at) => Wait(rule, new(IsRunning: true, at, 0));

    // Each from the start, so that neither rounding nor the spread adds up.
    private static void Wait(RuleContext rule, in CycleState state)
    {
        Cycle cycle = Parameters(rule);
        SetState(rule, state);
        double at = cycle.TimeOf(state.Turns + 1) + (cycle.Spread * ((2 * rule.Random.NextDouble()) - 1));
        rule.StartTimer(Clock.Turn, (float)Math.Max(0, at - SecondsSince(rule, state)), countsWhileAsleep: true);
    }

    private static double SecondsSince(RuleContext rule, in CycleState state) =>
        (rule.World.Tick - state.BeganAt) / (double)rule.World.TicksPerSecond;
}
