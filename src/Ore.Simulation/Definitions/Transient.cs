// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.


using Ore.Simulation.Items;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Definitions;

/// <summary>Its owner is there for the moment only, such as an actor of a scene: no waypoint save and no region keeps them, nobody gets experience for them, and they
/// drop nothing. The same is so of what they make with abilities, of what they hold, and of what they lay down, until somebody else takes it. Content calls it
/// <c>entities:transient</c>, and <see cref="Transience.AddTransient"/> adds it.</summary>
public sealed record Transient : RuleParameters
{
    /// <summary>Whose it is, for what somebody passing has made or held, or the default for whoever is so by themselves.</summary>
    public WeakId Of { get; init; }
}

internal sealed class TransientRule : Rule<Transient>, IReactTo<Attached>, IReactTo<ItemsChanged>, IReactTo<ItemMoved>, IReactInRole<ItemMoved, AsSource>
{
    public const string Name = "entities:transient";

    private static readonly StackId Stack = new(Name);
    private static readonly Refusal IsAlready = new("it is there for the moment only already") { Kind = new("ore:same-as-present") };

    protected internal override Lifetime? GetLifetime(Transient parameters) => Lifetime.UntilRemoved;

    protected internal override SleepReasons GetStaysAwakeWhile(Transient parameters) =>
        SleepReasons.OwnerDead | SleepReasons.OwnerAway | SleepReasons.NotInUse | SleepReasons.NeedFails;

    protected internal override StackId? GetStack(Transient parameters) => Stack;

    protected internal override StackAnswer Meet(PresentRule present, in ArrivingRule<Transient> arriving) => StackAnswer.KeepPresent(IsAlready);

    public void React(RuleContext rule, in Attached happened) => PassToHeld(rule);

    public void React(RuleContext rule, in ItemsChanged happened) => PassToHeld(rule);

    // Somebody who stays has it now.
    public void React(RuleContext rule, in ItemMoved happened)
    {
        if (happened.Item == rule.Owner && happened.To != default && !rule.World.IsTransient(happened.To))
        {
            rule.End();
        }
    }

    // A part of a pile is a new item.
    public void ReactInRole(RuleContext rule, in ItemMoved happened, AsSource role)
    {
        if (happened.From == rule.Owner && happened.To == default && happened.Became != happened.Item && rule.Exists(happened.Became))
        {
            Pass(rule, happened.Became);
        }
    }

    private static void PassToHeld(RuleContext rule)
    {
        using RentedList<EntityId> held = new();
        rule.World.FindHeld(rule.Owner, held.List);
        foreach (EntityId item in held.List)
        {
            if (!rule.World.IsTransient(item))
            {
                Pass(rule, item);
            }
        }
    }

    // Once for each thing.
    [IgnoreAllocation]
    private static void Pass(RuleContext rule, EntityId thing) =>
        rule.Attach(new Attach(thing, new Transient { Of = Transience.GetWhose(rule.World, rule.Owner) }), out _).MayBeRefused();
}
