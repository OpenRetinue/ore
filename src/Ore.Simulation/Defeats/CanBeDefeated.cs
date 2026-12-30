// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content.Formulas;
using Ore.Simulation.Actors;
using Ore.Simulation.Facts;
using Ore.Simulation.Groups;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Defeats;

/// <summary>Lets a group be defeated when none of its members can go on, and come back as the game says, see <see cref="DefeatStage"/>. Content calls it
/// <c>groups:defeat</c>.</summary>
public sealed record CanBeDefeated : RuleParameters
{
    /// <summary>How long somebody still has to get up, in seconds.</summary>
    public float Seconds { get; init; }

    /// <summary>Whether a fall goes on though somebody gets up. The game can still end it.</summary>
    public bool IsFinal { get; init; }

    /// <summary>Which members keep the group going, asked of the member without a role, or null for all. The others do not, but while one of them is up and somebody who counts is
    /// only down, nothing is lost yet.</summary>
    public Condition? Counts { get; init; }
}

internal enum DefeatTimer
{
    Over,
    Look,
}

internal sealed class CanBeDefeatedRule(GroupDefeats defeats, Life life, FactNames names, TellOperation<ReturnsFromDefeat> tellReturn, TellOperation<MembersGetUp> getUp)
    : Rule<CanBeDefeated>, IReactTo<Attached>, IReactTo<MemberJoined>, IReactTo<MemberLeft>, IReactInRole<WentDown, AsMember>, IReactInRole<Woke, AsMember>,
        IReactInRole<Died, AsMember>, IReactInRole<Revived, AsMember>, IReactTo<DefeatChanged>, IReactTo<MembersGetUp>, IReactTo<Awoke>, IReactToTimer<DefeatTimer>
{
    private static readonly StackId Stack = new("groups:defeat");

    private readonly GroupDefeats _defeats = defeats;
    private readonly Life _life = life;
    private readonly FactNames _names = names;
    private readonly TellOperation<ReturnsFromDefeat> _tellReturn = tellReturn;
    private readonly TellOperation<MembersGetUp> _getUp = getUp;

    public static bool IsOn(WorldView world, EntityId group)
    {
        if (!world.Exists(group))
        {
            return false;
        }
        using RentedList<EntityId> uses = new();
        world.FindStack(group, Stack, uses.List);
        return uses.List.Count > 0;
    }

    protected internal override Lifetime? GetLifetime(CanBeDefeated parameters) => Lifetime.UntilRemoved;

    // For the time that is left of a fall.
    protected internal override bool IsLasting(CanBeDefeated parameters) => true;

    protected internal override StackId? GetStack(CanBeDefeated parameters) => Stack;

    protected internal override StackAnswer Meet(PresentRule present, in ArrivingRule<CanBeDefeated> arriving) => StackAnswer.Replace;

    protected internal override string? FindFault(CanBeDefeated parameters) =>
        !(parameters.Seconds >= 0 && float.IsFinite(parameters.Seconds)) ? "'seconds' is not below 0"
            : parameters.Counts is { } counts && _names.RolesIn(counts).Any(static role => role != FactNames.Owner) ? "'counts' reads only the member, without a role"
            : null;

    protected internal override Refusal? Check(CanBeDefeated parameters, EntityId owner, WorldView world) =>
        world.IsGroup(owner) ? null : Refusal.Mistake("only a group is defeated");

    public void React(RuleContext rule, in Attached happened)
    {
        // The time of a fall went with the rule that this one replaces.
        if (_defeats.GetStage(rule.World, rule.Owner) == DefeatStage.Falling)
        {
            rule.StartTimer(DefeatTimer.Over, Parameters(rule).Seconds, countsWhileAsleep: true);
        }
        Look(rule);
    }

    public void React(RuleContext rule, in Awoke happened) => Look(rule);

    // Whoever comes first of a party may be down while the next one is up, so it looks once all who come in this step are there.
    public void React(RuleContext rule, in MemberJoined happened) => rule.StartTimer(DefeatTimer.Look, 0);

    public void React(RuleContext rule, in MemberLeft happened) => Look(rule);

    public void ReactInRole(RuleContext rule, in WentDown happened, AsMember role) => Look(rule);

    public void ReactInRole(RuleContext rule, in Woke happened, AsMember role) => Look(rule);

    public void ReactInRole(RuleContext rule, in Died happened, AsMember role) => Look(rule);

    public void ReactInRole(RuleContext rule, in Revived happened, AsMember role) => Look(rule);

    public void React(RuleContext rule, in DefeatChanged happened)
    {
        rule.StopTimer(DefeatTimer.Over);
        switch (happened.Now)
        {
            case DefeatStage.Falling:
                rule.StartTimer(DefeatTimer.Over, Parameters(rule).Seconds, countsWhileAsleep: true);
                break;
            case DefeatStage.Standing:
                Look(rule);
                break;
            case DefeatStage.Returning:
                TellMembers(rule, happened.Life);
                break;
        }
    }

    public void ReactToTimer(RuleContext rule, DefeatTimer timer, int times)
    {
        if (timer == DefeatTimer.Over)
        {
            Ask(rule, DefeatStage.Defeated);
        }
        else
        {
            Look(rule);
        }
    }

    public void React(RuleContext rule, in MembersGetUp happened)
    {
        using RentedList<EntityId> members = new();
        rule.World.FindMembers(rule.Owner, members.List);
        foreach (EntityId member in members.List)
        {
            if (!rule.World.Has(member, _life))
            {
                continue;
            }
            double life = happened.Life * rule.World.GetMaximum(member, _life);
            switch (_life.GetCondition(rule.World, member))
            {
                case LifeCondition.Dead:
                    rule.Request(_life.Revive, new Revive(member, life)).MayBeRefused();
                    break;
                case LifeCondition.Down:
                    rule.Request(_life.SetLife, new SetLife(member, life) { GetsUp = true }).MayBeRefused();
                    break;
            }
        }
    }

    private void TellMembers(RuleContext rule, double? life)
    {
        using RentedList<EntityId> members = new();
        rule.World.FindMembers(rule.Owner, members.List);
        foreach (EntityId member in members.List)
        {
            rule.Request(_tellReturn, new ReturnsFromDefeat(member, rule.Owner)).MayBeRefused();
        }
        if (life is { } share)
        {
            rule.Request(_getUp, new MembersGetUp(rule.Owner, share));
        }
    }

    private void Look(RuleContext rule)
    {
        DefeatStage stage = _defeats.GetStage(rule.World, rule.Owner);
        if (stage == DefeatStage.Standing && IsBeaten(rule))
        {
            Ask(rule, DefeatStage.Falling);
        }
        else if (stage == DefeatStage.Falling && !Parameters(rule).IsFinal && !IsBeaten(rule))
        {
            Ask(rule, DefeatStage.Standing);
        }
    }

    // Two who fall in one step ask for the same.
    private void Ask(RuleContext rule, DefeatStage to) => rule.Request(_defeats.Change, new ChangeDefeat(rule.Owner, to)).MayBeRefused();

    // Whoever is away can go on once they are back, so only their life counts.
    private bool IsBeaten(RuleContext rule)
    {
        using RentedList<EntityId> members = new();
        rule.World.FindMembers(rule.Owner, members.List);
        bool doesOneCount = false;
        bool isAnotherUp = false;
        bool canOneWake = false;
        foreach (EntityId member in members.List)
        {
            if (!rule.World.Has(member, _life))
            {
                continue;
            }
            LifeCondition condition = _life.GetCondition(rule.World, member);
            if (DoesCount(rule, member))
            {
                doesOneCount = true;
                if (condition == LifeCondition.Up)
                {
                    return false;
                }
                canOneWake |= condition == LifeCondition.Down;
            }
            else
            {
                isAnotherUp |= condition == LifeCondition.Up;
            }
        }
        return doesOneCount && !(isAnotherUp && canOneWake);
    }

    private bool DoesCount(RuleContext rule, EntityId member)
    {
        if (Parameters(rule).Counts is not { } counts)
        {
            return true;
        }
        FactScope scope = FactScope.Rent(_names, rule.World, FactNames.Owner, member);
        bool holds = counts.Holds(scope);
        scope.Return();
        return holds;
    }
}
