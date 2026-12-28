// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Things;

/// <summary>Begins and asks for a <see cref="Cooldown"/>, such as of an ability or an item.</summary>
public static class Cooldowns
{
    /// <summary>How long a cooldown lasts, such as for a text about an ability.</summary>
    public static Value<CooldownSeconds> Seconds { get; } = new CooldownSecondsValue();

    /// <summary>Begins a cooldown. One that is there already goes on if it ends later.</summary>
    /// <param name="rule">The rule that begins it, such as that of a spell when it takes effect.</param>
    /// <param name="owner">Who or what has to wait.</param>
    /// <param name="what">What it is for.</param>
    /// <param name="seconds">How long, before <see cref="Seconds"/> is asked.</param>
    public static void Begin(RuleContext rule, EntityId owner, DefinitionId what, float seconds)
    {
        float lasts = (float)rule.World.Get(Seconds, new CooldownSeconds(owner, what, seconds));
        if (lasts > 0)
        {
            rule.Attach(owner, new Cooldown(what, lasts), Lasts.ByItself);
        }
    }

    /// <summary>Ends cooldowns, such as when somebody reaches a level.</summary>
    /// <param name="rule">The rule that ends them.</param>
    /// <param name="owner">Who or what has to wait.</param>
    /// <param name="what">What they are for, such as an ability or the name that several share, or null for all.</param>
    [NoAllocation]
    public static void End(RuleContext rule, EntityId owner, DefinitionId? what = null)
    {
        using RentedList<EntityId> rules = new();
        rule.World.FindRules(owner, rules.List);
        foreach (EntityId one in rules.List)
        {
            if (rule.World.GetParameters(one) is Cooldown cooldown && (what is null || cooldown.What == what))
            {
                rule.End(one);
            }
        }
    }

    /// <summary>Why somebody has to wait, with the kind <c>things:cooldown</c>, or null if they do not.</summary>
    public static Refusal? Check(WorldView world, EntityId owner, DefinitionId what) =>
        TryGet(world, owner, what, out CooldownLeft left) ? new Refusal("it is ready in {Number:0.#} s") { Kind = new("things:cooldown"), Number = left.Seconds } : null;

    /// <summary>How long somebody still has to wait, if they do.</summary>
    public static bool TryGet(WorldView world, EntityId owner, DefinitionId what, out CooldownLeft left)
    {
        ArgumentNullException.ThrowIfNull(world);
        using RentedList<EntityId> rules = new();
        world.FindRules(owner, rules.List);
        foreach (EntityId rule in rules.List)
        {
            // One that ran out while its owner was away is there until the owner is back.
            if (world.GetParameters(rule) is Cooldown cooldown && cooldown.What == what && world.GetTimeLeft(rule) is > 0 and var seconds)
            {
                left = new(seconds, cooldown.Seconds);
                return true;
            }
        }
        left = default;
        return false;
    }
}
