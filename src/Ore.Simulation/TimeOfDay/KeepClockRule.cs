// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.TimeOfDay;

/// <summary>The one rule of the world that waits for the next thing that is due.</summary>
internal sealed record KeepClock : RuleParameters;

internal enum ClockTimer
{
    Due,
}

[NoAllocation]
internal sealed class KeepClockRule(WorldClock clock)
    : Rule<KeepClock>, IReactTo<Attached>, IReactTo<ClockChanged>, IReactTo<DueStruck>, IReactToTimer<ClockTimer>
{
    public const string Name = "clock:world";

    // The seconds of a timer are a float, which counts longer waits only roughly. Such a wait is taken in several.
    private const long LongestWait = 1 << 20;

    private static readonly Refusal HasClock = new("the world has its clock already") { Kind = new("ore:same-as-present") };
    private static readonly Refusal NotTheWorld = new("only the world has a clock") { IsMistake = true };

    private readonly WorldClock _clock = clock;

    protected internal override Lifetime? GetLifetime(KeepClock parameters) => Lifetime.UntilRemoved;

    protected internal override StackId? GetStack(KeepClock parameters) => new(Name);

    protected internal override Refusal? Check(KeepClock parameters, EntityId owner, WorldView world) => owner == world.Entity ? null : NotTheWorld;

    protected internal override StackAnswer Meet(PresentRule present, in ArrivingRule<KeepClock> arriving) => StackAnswer.KeepPresent(HasClock);

    public void React(RuleContext rule, in Attached happened) => WaitForNext(rule);

    public void React(RuleContext rule, in ClockChanged happened) => WaitForNext(rule);

    public void React(RuleContext rule, in DueStruck happened) => WaitForNext(rule);

    public void ReactToTimer(RuleContext rule, ClockTimer timer, int times)
    {
        // First, since a step with too many requests drops the one that would wait for the next.
        WaitForNext(rule);
        rule.Request(_clock.Strike, new StrikeDue(rule.World.Entity));
    }

    private void WaitForNext(RuleContext rule)
    {
        ClockState state = _clock.StateOf(rule.World);
        ClockFace face = _clock.FaceOf(rule.World);
        long now = state.At(rule.World.Tick);
        bool isLate = face.FindNextMoment(state.Struck) <= now;
        if (!isLate && !state.Runs)
        {
            rule.StopTimer(ClockTimer.Due);
            return;
        }
        long wait = isLate ? 1 : Math.Min(LongestWait, face.FindNextMoment(now) - now);
        rule.StartTimer(ClockTimer.Due, (float)(wait / (double)rule.World.TicksPerSecond));
    }
}
