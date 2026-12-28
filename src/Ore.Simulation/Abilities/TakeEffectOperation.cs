// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.Combat;
using Ore.Simulation.Items;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Abilities;

/// <summary>An ability is paid for, has its effect, or both at once. A rule of the target can refuse it, such as for somebody whom no spell
/// reaches.</summary>
/// <param name="User">Who uses it.</param>
/// <param name="Ability">The ability.</param>
/// <param name="Target">What it is aimed at.</param>
/// <param name="Pays">Whether it is paid for now.</param>
/// <param name="HasEffect">Whether it has its effect now.</param>
/// <param name="IsReaction">Whether an event has started it, and not an order.</param>
public readonly record struct TakeEffect(
    EntityId User, AbilityDefinition Ability, AbilityTarget Target, bool Pays, bool HasEffect, bool IsReaction)
{
    /// <summary>Whether it only ends what an earlier use has left behind, which costs nothing.</summary>
    public bool TurnsOff { get; init; }

    /// <summary>The group that pays what the ability takes from a group, or the default.</summary>
    internal EntityId Group { get; init; }

    /// <summary>The item that it is used with, which loses a use when it is paid for, or the default.</summary>
    internal EntityId Item { get; init; }

    /// <summary>The harm that a reaction answers, for the needs that read it, or null.</summary>
    internal AnsweredHarm? Harm { get; init; }

    /// <summary>Whether a shot carries it, so that it does not matter what has become of the user.</summary>
    internal bool IsCarried { get; init; }

    /// <summary>Where the one was whom a reaction answers, if they are dead or gone and it is done all the same, or null.</summary>
    internal WhereStruck? Struck { get; init; }

    /// <summary>The rule that asks for it, or the default. What others do as an ability begins can end or stop that one first.</summary>
    internal EntityId Rule { get; init; }
}

/// <summary>What was paid, and what the request said of the target, of paying and of turning off, for whoever goes on from it.</summary>
internal readonly record struct EffectTaken(
    IReadOnlyList<(string Name, double Cost, AbilityHolder Of)> Costs, IReadOnlyList<ItemTaken> Taken, AbilityTarget Target, bool Pays, bool TurnsOff)
{
    /// <summary>As in <see cref="TakeEffect.Struck"/>.</summary>
    public WhereStruck? Struck { get; init; }

    /// <summary>The item that pays, as it was before, or null.</summary>
    public ItemInUse? Item { get; init; }

    /// <summary>The item that it is used with, also if that is not what pays now, or the default.</summary>
    public EntityId UsedWith { get; init; }

    /// <summary>Who has stepped in for the target, and so is <see cref="Target"/>, or null for nobody.</summary>
    public Intercepted? Intercepted { get; init; }
}

// Checks and pays in one go, so that nothing can come in between.
internal sealed class TakeEffectOperation(Abilities abilities) : Operation<TakeEffect, EffectTaken>
{
    private readonly Abilities _abilities = abilities;

    protected internal override bool IsOftenRefused => true;

    protected internal override void Describe(in TakeEffect request, OperationScope scope)
    {
        scope.SetSource(request.User);
        // An event needs somebody to whom it happens, also if the ability is for a point.
        scope.AddTarget(request.Target.Who != default ? request.Target.Who : request.User);
        if (request.Pays)
        {
            for (int index = 0; index < request.Ability.Spends.Count; index++)
            {
                string name = request.Ability.Spends[index];
                scope.AllowChange(request.User, _abilities.Amounts[name]);
            }
            foreach ((string name, AbilityCost cost) in request.Ability.Costs)
            {
                if (HolderOf(request, cost.Of) is var holder && holder != default)
                {
                    scope.AllowChange(holder, _abilities.Amounts[name]);
                }
            }
        }
    }

    protected internal override Refusal? Check(in TakeEffect request, WorldView world) =>
        request.IsCarried ? (request.Struck is null ? _abilities.Reactions.CheckCarried(world, request.User, request.Ability, request.Target.Who) : null) : CheckRule(request, world)
            ?? CheckGroup(request, world)
            ?? _abilities.CheckInOrder(
                new(world, request.User, request.Ability, request.Target) { Item = request.Item, Harm = request.Harm, HasSpareRange = true }, LeftOutOf(request));

    // What began it has asked for the rest, and what has changed since then does not take the effect away.
    private AbilityChecks LeftOutOf(in TakeEffect request) =>
        AbilityChecks.Ordered | AbilityChecks.Holds | AbilityChecks.Least | AbilityChecks.Weight | AbilityChecks.Room
            | (request.Pays ? AbilityChecks.None : AbilityChecks.Item | AbilityChecks.Price | AbilityChecks.Missing)
            | (request.TurnsOff ? AbilityChecks.Needs | AbilityChecks.Price : AbilityChecks.None)
            | (request.HasEffect && _abilities.GetSettlesAt(request.Ability) >= 1 ? AbilityChecks.None : AbilityChecks.Reach)
            // It is done where the target was, who is dead or gone.
            | (request.Struck is null ? AbilityChecks.None : AbilityChecks.Target);

    protected internal override EffectTaken Resolve(in TakeEffect request, OperationRolls rolls)
    {
        Intercepted? stepsIn = AskWhoStepsIn(request, rolls);
        return new(
            request.Pays ? _abilities.Prices.FindCosts(rolls.World, request.User, request.Ability) : [],
            request.Pays ? _abilities.Prices.FindTaken(rolls.World, request.User, request.Ability) : [],
            stepsIn is { } by ? new AbilityTarget(by.Guard) : request.Target, request.Pays, request.TurnsOff)
        {
            Struck = request.Struck,
            Item = request.Pays ? _abilities.FindItemInUse(rolls.World, request.Item) : null,
            UsedWith = request.Item,
            Intercepted = stepsIn,
        };
    }

    // What a shot carries is for whoever the shot has struck, for whom somebody could step in before that.
    private Intercepted? AskWhoStepsIn(in TakeEffect request, OperationRolls rolls) =>
        request is { HasEffect: true, TurnsOff: false, IsCarried: false } && request.Target.Who is var target && target != default && target != request.User
            && _abilities.PlanOf(request.Ability).StrikesTarget && rolls.World.TryGetAim(target, out TargetShape shape)
                ? rolls.AskToIntercept(new ArrivingAttack(target, request.User, request.Ability.Id, default, shape.Middle))
                : null;

    protected internal override bool CanBeReplaced(in EffectTaken outcome) => false;

    protected internal override void Apply(in TakeEffect request, in EffectTaken outcome, OperationChanges changes)
    {
        foreach ((string name, double cost, AbilityHolder of) in outcome.Costs)
        {
            changes.Change(HolderOf(request, of), _abilities.Amounts[name], -cost);
        }
        changes.Take(outcome.Taken);
        if (outcome.Item is { } used)
        {
            // Of one by amount something may go back, so it is there until the effects have landed.
            changes.TakeFromItem(used.Item, used.Offered, removesWhenEmpty: !used.IsByAmount && !_abilities.StaysWhenEmpty(changes.World, used.Item));
        }
    }

    private static EntityId HolderOf(in TakeEffect request, AbilityHolder of) => of == AbilityHolder.Group ? request.Group : request.User;

    private static readonly Refusal Ended = new("something has ended it") { Kind = AbilityReasons.Interrupted };
    private static readonly Refusal GroupChanged = new("they have just changed their group") { Kind = AbilityReasons.GroupChanged };

    private static Refusal? CheckRule(in TakeEffect request, WorldView world) =>
        request.Rule == default || (world.Exists(request.Rule) && world.IsAwake(request.Rule)) ? null
            : Ended;

    private Refusal? CheckGroup(in TakeEffect request, WorldView world) =>
        request.Pays && _abilities.PlanOf(request.Ability).PaysFromGroup
            && request.Group != Abilities.GroupOf(world, request.User)
                ? GroupChanged
                : null;

    protected internal override void Tell(in TakeEffect request, in EffectTaken outcome, OperationEvents events)
    {
        events.TellTaken(outcome.Taken, request.User, request.Ability.Id, outcome.Item?.Holder ?? default);
        if (request.Pays)
        {
            events.Tell(new AbilityPaid(request.User, request.Ability.Id) { Item = request.Item });
        }
        if (request.HasEffect)
        {
            events.Tell(new AbilityUsed(request.User, request.Ability.Id, request.Target, request.IsReaction, request.TurnsOff));
        }
        if (outcome.Intercepted is { } told)
        {
            events.TellIntercepted(told);
        }
    }
}
