// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text.Json.Serialization;
using Ore.Content;
using Ore.Content.Formulas;
using Ore.Simulation.Actors;
using Ore.Simulation.Facts;
using Ore.Simulation.Groups;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Stances;

/// <param name="Fallen">How many members have died and were not revived, also those whose bodies are gone.</param>
/// <param name="Drawn">The stance that was drawn, or null if none was or somebody has joined, left, died or been revived since.</param>
internal readonly record struct ChoosesStanceState(int Fallen, DefinitionId? Drawn);

[JsonSerializable(typeof(ChoosesStanceState))]
internal sealed partial class StanceForms : JsonSerializerContext;

internal enum StanceTimer
{
    Look,
    Again,

    /// <summary>Runs since the last one died, so that the time goes through a save. That it is due means nothing.</summary>
    Fell,
}

internal sealed class ChoosesStanceRule(GroupStances stances, FactNames names)
    : Rule<ChoosesStance, ChoosesStanceState>, IReactTo<Attached>, IReactTo<Awoke>, IReactTo<MemberJoined>, IReactTo<MemberLeft>, IReactInRole<Died, AsMember>,
        IReactInRole<Revived, AsMember>, IReactInRole<WentDown, AsMember>, IReactInRole<Woke, AsMember>, IReactTo<FactChanged>, IReactToTimer<StanceTimer>
{
    private const float PeriodSeconds = 1;
    private const float FellPeriodSeconds = 3600;

    private readonly GroupStances _stances = stances;
    private readonly FactNames _names = names;

    protected internal override Lifetime? GetLifetime(ChoosesStance parameters) => Lifetime.UntilRemoved;

    // For the count of the fallen.
    protected internal override bool IsLasting(ChoosesStance parameters) => true;

    protected internal override StackId? GetStack(ChoosesStance parameters) => new("stances:chosen");

    protected internal override StackAnswer Meet(PresentRule present, in ArrivingRule<ChoosesStance> arriving) => StackAnswer.Replace;

    protected internal override string? FindFault(ChoosesStance parameters)
    {
        if (parameters.From is not [.., { When: null, Members.Count: 0 }])
        {
            return "the last stance has neither 'when' nor 'members', so that one always fits";
        }
        for (int index = 0; index < parameters.From.Count; index++)
        {
            if (FindFault(parameters.From[index]) is { } fault)
            {
                return fault;
            }
        }
        return null;
    }

    private string? FindFault(StanceChoice choice)
    {
        if (choice.Weight is { } weight && !(weight > 0 && double.IsFinite(weight)))
        {
            return "a 'weight' is above 0";
        }
        if (choice.When is { } when && _names.RolesIn(when).Any(static role => role is not (FactNames.Owner or GroupNumbers.Role)))
        {
            return "'when' reads only the group";
        }
        for (int index = 0; index < choice.Members.Count; index++)
        {
            MemberCount count = choice.Members[index];
            if (_names.RolesIn(count.If).Any(static role => role != FactNames.Owner))
            {
                return "'if' reads only the member, without a role";
            }
            if (count.Least < 0 || count.Most < 0 || count.Most < count.Least)
            {
                return "'least' and 'most' are 0 or more, and 'most' is not below 'least'";
            }
        }
        return null;
    }

    protected internal override Refusal? Check(ChoosesStance parameters, EntityId owner, WorldView world) =>
        world.IsGroup(owner) ? null : Refusal.Mistake("only a group has stances");

    // The stances that it offers may come after this rule.
    public void React(RuleContext rule, in Attached happened)
    {
        rule.StartTimer(StanceTimer.Look, 0);
        rule.StartTimer(StanceTimer.Again, PeriodSeconds, repeat: true);
    }

    public void React(RuleContext rule, in Awoke happened) => Look(rule);

    // Once for all who join in this step.
    public void React(RuleContext rule, in MemberJoined happened)
    {
        SetState(rule, State(rule) with { Drawn = null });
        rule.StartTimer(StanceTimer.Look, 0);
    }

    // The body of somebody who fell before may be taken away later, which changes nothing.
    public void React(RuleContext rule, in MemberLeft happened) =>
        LookAnew(rule, State(rule), keepsDrawn: happened.Reason == EndReason.OwnerRemoved);

    public void ReactInRole(RuleContext rule, in Died happened, AsMember role)
    {
        ChoosesStanceState state = State(rule);
        rule.StartTimer(StanceTimer.Fell, FellPeriodSeconds, repeat: true, countsWhileAsleep: true);
        LookAnew(rule, state with { Fallen = state.Fallen + 1 });
    }

    public void ReactInRole(RuleContext rule, in Revived happened, AsMember role)
    {
        ChoosesStanceState state = State(rule);
        LookAnew(rule, state with { Fallen = Math.Max(0, state.Fallen - 1) });
    }

    public void ReactInRole(RuleContext rule, in WentDown happened, AsMember role) => Look(rule);

    public void ReactInRole(RuleContext rule, in Woke happened, AsMember role) => Look(rule);

    public void React(RuleContext rule, in FactChanged happened) => Look(rule);

    public void ReactToTimer(RuleContext rule, StanceTimer timer, int times) => Look(rule);

    private void LookAnew(RuleContext rule, ChoosesStanceState state, bool keepsDrawn = false)
    {
        SetState(rule, keepsDrawn ? state : state with { Drawn = null });
        Look(rule);
    }

    private void Look(RuleContext rule)
    {
        WorldView world = rule.World;
        EntityId group = rule.Owner;
        if (_stances.Find(world, group) is not { } present)
        {
            return;
        }
        ChoosesStanceState state = State(rule);
        using RentedList<EntityId> members = new();
        world.FindMembers(group, members.List);
        int up = 0, alive = 0;
        foreach (EntityId member in members.List)
        {
            up += world.IsUp(member) ? 1 : 0;
            alive += world.IsDead(member) ? 0 : 1;
        }
        double share = state.Fallen > 0 ? (double)state.Fallen / (state.Fallen + alive) : 0;
        double seconds = world.GetSecondsOfTimer(rule.Id, StanceTimer.Fell) ?? double.PositiveInfinity;
        DefinitionId chosen;
        bool isDrawn;
        using (FactScope scope = FactScope.Rent(_names, world, FactNames.Owner, group))
        {
            scope.About = GroupNumbers.Of(up, share, seconds);
            chosen = Choose(rule, scope, members.List, state.Drawn, out isDrawn);
        }
        DefinitionId? drawn = isDrawn ? chosen : null;
        if (drawn != state.Drawn)
        {
            SetState(rule, state with { Drawn = drawn });
        }
        if (chosen != present.Id)
        {
            rule.Request(_stances.Set, new SetStance(group, chosen)).MayBeRefused();
        }
    }

    private DefinitionId Choose(RuleContext rule, FactScope scope, List<EntityId> members, DefinitionId? before, out bool isDrawn)
    {
        IReadOnlyList<StanceChoice> from = Parameters(rule).From;
        int first = 0;
        while (!Fits(rule.World, scope, members, from[first]))
        {
            first++;
        }
        isDrawn = from[first].Weight is not null;
        if (!isDrawn)
        {
            return from[first].Stance.Id;
        }
        double all = 0;
        DefinitionId drawn = default;
        for (int index = first; index < from.Count; index++)
        {
            if (from[index].Weight is not { } weight || !Fits(rule.World, scope, members, from[index]))
            {
                continue;
            }
            if (from[index].Stance.Id == before)
            {
                return from[index].Stance.Id;
            }
            all += weight;
            // Each takes the place of those before it with the chance that keeps all shares right.
            if (rule.Random.NextDouble() * all < weight)
            {
                drawn = from[index].Stance.Id;
            }
        }
        return drawn;
    }

    private bool Fits(WorldView world, FactScope scope, List<EntityId> members, StanceChoice choice)
    {
        if (choice.When is { } when && !when.Holds(scope))
        {
            return false;
        }
        for (int index = 0; index < choice.Members.Count; index++)
        {
            MemberCount wanted = choice.Members[index];
            int count = CountMembers(world, members, wanted.If);
            if (count < (wanted.Least ?? (wanted.Most is null ? 1 : 0)) || count > wanted.Most)
            {
                return false;
            }
        }
        return true;
    }

    private int CountMembers(WorldView world, List<EntityId> members, Condition condition)
    {
        int count = 0;
        foreach (EntityId member in members)
        {
            if (!world.IsUp(member))
            {
                continue;
            }
            FactScope scope = FactScope.Rent(_names, world, FactNames.Owner, member);
            count += condition.Holds(scope) ? 1 : 0;
            scope.Return();
        }
        return count;
    }
}
