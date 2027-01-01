// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.Rules;

namespace Ore.Simulation.Things.Moving;

// Its clocks go on while it is away. What fell due then, and where it was sent, happens once when it comes back.
internal sealed class MechanismRule(Mechanisms mechanisms, ArriveOperation arrive)
    : Rule<Mechanism>, IReactTo<MechanismMoved>, IReactTo<MechanismSent>, IReactTo<CycleCame>, IReactTo<Attached>, IReactTo<Awoke>, IReactToTimer<MechanismRule.Clock>
{
    private readonly Mechanisms _mechanisms = mechanisms;
    private readonly ArriveOperation _arrive = arrive;

    internal enum Clock
    {
        Arrives,
        Returns,
        Waits,
    }

    protected internal override Lifetime? GetLifetime(Mechanism parameters) => Lifetime.UntilRemoved;

    protected internal override StackId? GetStack(Mechanism parameters) => new("things:mechanism");

    protected internal override StackAnswer Meet(PresentRule present, in ArrivingRule<Mechanism> arriving) =>
        StackAnswer.KeepPresent(Refusal.Mistake("it is a mechanism already"));

    public void React(RuleContext rule, in MechanismMoved happened)
    {
        Mechanism mechanism = Parameters(rule);
        if (!happened.HasArrived)
        {
            rule.StopTimer(Clock.Returns);
            rule.StartTimer(Clock.Arrives, mechanism.SecondsOf(happened.From, happened.To), countsWhileAsleep: true);
            return;
        }
        _mechanisms.TryGet(rule.World, rule.Owner, out MechanismStatus status);
        if (Mechanisms.IsHeldOpen(rule.World, rule.Owner, status.From, status.To)
            && Mechanisms.IsHeldOpen(rule.World, rule.Owner, status.From, status.Wanted))
        {
            rule.Request(_mechanisms.Move, new(rule.Owner, status.From));
        }
        else if (status.Wanted != status.To)
        {
            GoOn(rule, status);
        }
        else
        {
            WaitToReturn(rule, Math.Max(0, status.Seconds - mechanism.SecondsOf(status.From, status.To)));
        }
    }

    public void React(RuleContext rule, in MechanismSent happened)
    {
        _mechanisms.TryGet(rule.World, rule.Owner, out _, out MechanismState state);
        if (happened.LeavesNow || state.IsOnTheWay)
        {
            return;
        }
        if (state.Wanted != state.To)
        {
            _mechanisms.TryGet(rule.World, rule.Owner, out MechanismStatus status);
            GoOn(rule, status);
        }
        else
        {
            // It was to leave, could not, and is to stay after all.
            WaitToReturn(rule, since: 0);
        }
    }

    private void WaitToReturn(RuleContext rule, float since)
    {
        _mechanisms.TryGet(rule.World, rule.Owner, out Mechanism? mechanism, out MechanismState state);
        if (mechanism!.ReturnsAfter is { } seconds && state.To != mechanism.Start)
        {
            rule.StartTimer(Clock.Returns, Math.Max(0, seconds - since), countsWhileAsleep: true);
        }
    }

    public void React(RuleContext rule, in CycleCame happened)
    {
        _mechanisms.TryGet(rule.World, rule.Owner, out Mechanism? mechanism, out MechanismState state);
        int next = happened.Turns == 0 ? mechanism!.Start : (state.Wanted + happened.Turns) % mechanism!.Positions.Count;
        rule.Request(_mechanisms.Move, new(rule.Owner, mechanism.Positions[next]));
    }

    // Another mechanism that the thing had before may have been on the way.
    public void React(RuleContext rule, in Attached happened) => GoOnAfterAPause(rule);

    public void React(RuleContext rule, in Awoke happened) => GoOnAfterAPause(rule);

    private void GoOnAfterAPause(RuleContext rule)
    {
        Mechanism mechanism = Parameters(rule);
        _mechanisms.TryGet(rule.World, rule.Owner, out MechanismStatus status);
        if (IsOnTheWay(rule))
        {
            rule.StopTimer(Clock.Returns);
            // It may have left while this rule slept, and then no timer runs.
            if (status.IsMoving)
            {
                rule.StartTimer(Clock.Arrives, mechanism.SecondsOf(status.From, status.To) - status.Seconds, countsWhileAsleep: true);
            }
            else
            {
                rule.StopTimer(Clock.Arrives);
                Arrive(rule, status);
            }
        }
        else if (status.Wanted != status.To)
        {
            GoOn(rule, status);
        }
    }

    // It looks again in each step for as long as somebody stands in the way.
    private void GoOn(RuleContext rule, in MechanismStatus status)
    {
        rule.StopTimer(Clock.Returns);
        if (_mechanisms.HasToWait(rule.World, rule.Owner, status.To, status.Wanted))
        {
            rule.StartTimer(Clock.Waits, 0, countsWhileAsleep: true);
        }
        else
        {
            rule.Request(_mechanisms.Move, new(rule.Owner, status.Wanted));
        }
    }

    public void ReactToTimer(RuleContext rule, Clock timer, int times)
    {
        Mechanism mechanism = Parameters(rule);
        _mechanisms.TryGet(rule.World, rule.Owner, out MechanismStatus status);
        if (timer == Clock.Arrives)
        {
            Arrive(rule, status);
        }
        else if (timer == Clock.Returns)
        {
            rule.Request(_mechanisms.Move, new(rule.Owner, mechanism.Positions[mechanism.Start]));
        }
        else if (status.Wanted != status.To && !IsOnTheWay(rule))
        {
            GoOn(rule, status);
        }
    }

    private void Arrive(RuleContext rule, in MechanismStatus status) =>
        rule.Request(_arrive, new MechanismMoved(rule.Owner, status.From, status.To, HasArrived: true));

    private bool IsOnTheWay(RuleContext rule) => _mechanisms.TryGet(rule.World, rule.Owner, out _, out MechanismState state) && state.IsOnTheWay;
}
