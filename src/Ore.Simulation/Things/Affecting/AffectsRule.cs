// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.Abilities;
using Ore.Simulation.Commands;
using Ore.Simulation.Rules;
using Ore.Simulation.State;
using Ore.Simulation.Volumes;

namespace Ore.Simulation.Things.Affecting;

internal sealed class AffectsRule(Mechanisms mechanisms, AffectsPlans plans, EffectTurnOperation waitForTurn)
    : Rule<Affects, AffectsState>, IReactTo<Attached>, IReactTo<Awoke>, IReactTo<EnteredVolume>, IReactTo<CycleCame>, IReactToTimer<AffectsRule.Clock>
{
    private readonly Mechanisms _mechanisms = mechanisms;
    private readonly AffectsPlans _plans = plans;
    private readonly EffectTurnOperation _waitForTurn = waitForTurn;

    internal enum Clock
    {
        Turn,
    }

    protected internal override Lifetime? GetLifetime(Affects parameters) => Lifetime.UntilRemoved;

    protected internal override string? FindFault(Affects parameters) => _plans.FindFault(parameters);

    protected internal override Refusal? Check(Affects parameters, EntityId owner, WorldView world) =>
        !world.IsVolume(owner) ? Refusal.Mistake("only a volume does something to those inside") : null;

    public void React(RuleContext rule, in Attached happened)
    {
        SetState(rule, new(rule.Tick, IsWaiting: false));
        WaitIfSomebodyIsInside(rule);
    }

    public void React(RuleContext rule, in Awoke happened) => WaitIfSomebodyIsInside(rule);

    public void React(RuleContext rule, in EnteredVolume happened)
    {
        if (happened.Volume == rule.Owner)
        {
            Wait(rule);
        }
    }

    [NoAllocation]
    public void React(RuleContext rule, in CycleCame happened)
    {
        if (Parameters(rule).Every is null)
        {
            using RentedList<EntityId> inside = new();
            rule.World.FindInside(rule.Owner, inside.List);
            Act(rule, inside.List);
        }
    }

    [NoAllocation]
    public void ReactToTimer(RuleContext rule, Clock timer, int times)
    {
        SetState(rule, State(rule) with { IsWaiting = false });
        using RentedList<EntityId> inside = new();
        rule.World.FindInside(rule.Owner, inside.List);
        if (inside.List.Count > 0)
        {
            Wait(rule);
            Act(rule, inside.List);
        }
    }

    [NoAllocation]
    private static void WaitIfSomebodyIsInside(RuleContext rule)
    {
        using RentedList<EntityId> inside = new();
        rule.World.FindInside(rule.Owner, inside.List);
        if (inside.List.Count > 0)
        {
            Wait(rule);
        }
    }

    // Each turn has a tick of its own that follows from the beginning alone, so that nothing adds up.
    [NoAllocation]
    private static void Wait(RuleContext rule)
    {
        AffectsState state = State(rule);
        if (state.IsWaiting || Parameters(rule).Every is not { } every)
        {
            return;
        }
        double ticks = (double)every * rule.World.TicksPerSecond;
        long since = rule.Tick - state.BeganAt;
        long turn = Math.Max(1, (long)((since + 0.5) / ticks));
        while ((long)Math.Round(turn * ticks) <= since)
        {
            turn++;
        }
        SetState(rule, state with { IsWaiting = true });
        rule.StartTimer(Clock.Turn, (float)(((long)Math.Round(turn * ticks) - since) / (double)rule.World.TicksPerSecond));
    }

    [NoAllocation]
    private void Act(RuleContext rule, List<EntityId> inside)
    {
        WorldView world = rule.World;
        Affects affects = Parameters(rule);
        if (inside.Count == 0 || (affects.In is { } acting && !_mechanisms.IsIn(world, rule.Owner, acting)))
        {
            return;
        }
        AffectsPlan plan = _plans.Of(affects);
        EntityId maker = Abilities.AbilityOrigins.FindMaker(world, rule.Owner);
        maker = maker == default ? rule.Source : maker;
        maker = world.Exists(maker) ? maker : default;
        // All are asked before anything is done, since a rule cannot read what it has asked to change.
        int reached = 0;
        for (int index = 0; index < inside.Count; index++)
        {
            if (Reaches(rule, affects, maker, inside[index]))
            {
                inside[reached++] = inside[index];
            }
        }
        for (int index = 0; index < reached; index++)
        {
            for (int action = 0; action < plan.Actions.Count; action++)
            {
                if (plan.WaitsForItsTurn[action])
                {
                    StartInTurn(rule, affects, action, maker, inside[index]);
                }
                else
                {
                    StartNow(rule, plan.Actions[action], maker, inside[index]);
                }
            }
        }
    }

    [NoAllocation]
    private bool Reaches(RuleContext rule, Affects affects, EntityId maker, EntityId who)
    {
        try
        {
            return _plans.Reaches(rule.World, affects, maker, who);
        }
        catch (Exception error)
        {
            rule.ReportFailure("Whether a volume counts somebody inside", who, error);
            return false;
        }
    }

    [NoAllocation]
    private void StartNow(RuleContext rule, PlannedAction action, EntityId maker, EntityId who)
    {
        try
        {
            _plans.Start(rule, action, rule.Owner, maker, who);
        }
        catch (Exception error)
        {
            rule.ReportFailure("What a volume does", who, error);
        }
    }

    [IgnoreAllocation]
    private void StartInTurn(RuleContext rule, Affects affects, int action, EntityId maker, EntityId who) =>
        rule.Request(_waitForTurn, new EffectTurn(rule.World.Entity)).Then(
            (Plans: _plans, Affects: affects, Action: action, Volume: rule.Owner, Maker: maker, Who: who),
            static (rule, _, turn) =>
            {
                WorldView world = rule.World;
                if (world.Exists(turn.Volume) && world.Exists(turn.Who))
                {
                    turn.Plans.Start(rule, turn.Plans.Of(turn.Affects).Actions[turn.Action], turn.Volume, world.Exists(turn.Maker) ? turn.Maker : default, turn.Who);
                }
            });
}
