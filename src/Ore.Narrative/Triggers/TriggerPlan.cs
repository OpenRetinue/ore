// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.


using Ore.Content;
using Ore.Simulation.Commands;
using Ore.Simulation.Facts;
using Ore.Simulation.Things;
using Ore.Simulation.Triggers;

namespace Ore.Narrative.Triggers;

/// <summary>A trigger with whatever follows from its definition.</summary>
internal sealed class TriggerPlan : ConditionReads
{
    /// <param name="trigger">The trigger.</param>
    /// <param name="place">Its place among all, in the order of their ids.</param>
    /// <param name="names">The names that content uses.</param>
    /// <param name="commands">The commands of the game.</param>
    /// <param name="levels">The things that it can name.</param>
    public TriggerPlan(TriggerDefinition trigger, int place, FactNames names, GameCommands commands, Levels levels)
        : base([trigger.When], [], trigger.Sets, names)
    {
        (Trigger, Place) = (trigger, place);
        Settings = new TriggerSettings
        {
            Conditions = Math.Max(1, trigger.On.Count),
            MostTimes = trigger.Times,
            HasCooldown = trigger.Delay is not null || trigger.Cooldown is not null,
            RepeatsWhileHolding = trigger.Repeats,
        };
        Actions = new(trigger, [.. trigger.Do.Select(action => new PlannedAction(action, names, commands, levels))], names);
        Things = trigger.On.SelectMany(static cause => cause.Things).Where(thing => levels.Find(thing) is not null).Distinct().ToArray();
        FindsInside = [.. trigger.On.Select(static cause => cause.FoundInside).OfType<DefinitionReference<PlacedThing>>().DistinctBy(static volume => volume.Id)];
        WhenRoles = trigger.When is { } when ? [.. names.RolesIn(when).Distinct()] : [];
        On = string.Join(';', trigger.On.Select(cause => cause.Text));
        When = trigger.When?.ToString() ?? "";
    }

    public TriggerDefinition Trigger { get; }

    public int Place { get; }

    /// <summary>The things that it waits for, without triggers.</summary>
    public IReadOnlyList<DefinitionId> Things { get; }

    /// <summary>Whether it matters who is inside, which can change while they stay there, such as when they join the party, or while they are away.</summary>
    public bool AsksWhoIsInside => Trigger.On.Any(static cause => cause.Inside is not null || cause.Empty is not null);

    /// <summary>The volumes of which it looks who is inside already when it begins or is turned on.</summary>
    public DefinitionReference<PlacedThing>[] FindsInside { get; }

    public TriggerSettings Settings { get; }

    public TriggerActions Actions { get; }

    /// <summary>The roles that its condition reads, without which it cannot hold.</summary>
    public string[] WhenRoles { get; }

    /// <summary>What it remembers when it is new.</summary>
    public TriggerState Fresh => new() { IsOff = Trigger.StartsOff };

    public string On { get; }

    public string When { get; }

    /// <summary>Whether a trigger has waited for the same before a load.</summary>
    public bool Fits(in TriggerMemory memory) => memory.On == On && memory.When == When;
}
