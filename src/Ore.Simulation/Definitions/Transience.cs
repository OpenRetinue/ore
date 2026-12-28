// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.


using Ore.Simulation.Abilities;
using Ore.Simulation.Rules;
using Ore.Simulation.Setup;
using Ore.Simulation.State;

namespace Ore.Simulation.Definitions;

/// <summary>The setup call for what is there for the moment only, and who is so.</summary>
public static class Transience
{
    /// <summary>Adds the rule <see cref="Transient"/>, which content calls <c>entities:transient</c>, unless it is there already, such as from the scenes.</summary>
    public static void AddTransient(this GameSetup setup)
    {
        ArgumentNullException.ThrowIfNull(setup);
        if (!setup.Rules.HasRule(TransientRule.Name))
        {
            setup.Rules.AddRule(TransientRule.Name, 1, new TransientRule());
        }
    }

    /// <summary>Whether somebody or something is there for the moment only, as <see cref="Transient"/> says.</summary>
    [NoAllocation]
    public static bool IsTransient(this WorldView world, EntityId who)
    {
        ArgumentNullException.ThrowIfNull(world);
        return world.Exists(who) && world.FindParameters<Transient>(who) is not null;
    }

    /// <summary>Finds all that some who are there for the moment only have made with abilities or laid down and that is still there, with their shots in flight. Of what they
    /// hold it finds what somebody else could take. It looks through every rule in the world, so it is not for each step.</summary>
    /// <param name="world">The world.</param>
    /// <param name="whose">Who they are. They may be gone.</param>
    /// <param name="found">Gets it in place of what it has, each once.</param>
    public static void FindAllOf(WorldView world, IReadOnlyCollection<WeakId> whose, List<EntityId> found)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(whose);
        ArgumentNullException.ThrowIfNull(found);
        List<EntityId> rules = [];
        world.FindRules<RuleParameters>(rules);
        found.Clear();
        foreach (EntityId rule in rules)
        {
            EntityId owner = world.GetOwner(rule);
            WeakId of = world.GetParameters(rule) switch
            {
                Transient passing => passing.Of,
                AbilityShot or IContinuesUse when Abilities.Abilities.TryGetOrigin(world, owner, out AbilityOrigin origin) => GetWhose(world, origin.User),
                _ => default,
            };
            if (of != default && whose.Contains(of) && !whose.Contains(new WeakId(owner)) && !found.Contains(owner))
            {
                found.Add(owner);
            }
        }
    }

    // What belongs to something of somebody belongs to them.
    internal static WeakId GetWhose(WorldView world, EntityId who) =>
        world.Exists(who) && world.FindParameters<Transient>(who) is { Of: var of } && of != default ? of : new WeakId(who);

    /// <summary>What somebody makes, which is there for the moment only if they are.</summary>
    internal static NewEntity Pass(WorldView world, EntityId maker, NewEntity made) =>
        world.IsTransient(maker) ? made with { Rules = [.. made.Rules, new Transient { Of = GetWhose(world, maker) }] } : made;
}
