// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text.Json.Serialization;
using Ore.Content;
using Ore.Simulation;
using Ore.Simulation.Abilities;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.AI.Decisions;

/// <summary>Which abilities somebody uses by themselves since a player has switched them on. Only those with <see cref="AbilityAi.Autocast"/> can be switched. A switch lasts, also while
/// its ability is not known, such as while the item that gives it is put away.</summary>
public sealed class Autocast
{
    private readonly ListKind<AutocastSwitch> _switches;

    internal Autocast(Abilities? abilities, ListKind<AutocastSwitch> switches)
    {
        _switches = switches;
        Set = new SetAutocastOperation(abilities, switches);
    }

    /// <summary>Switches an ability of somebody on or off.</summary>
    public Operation<SetAutocast, AutocastChanged> Set { get; }

    /// <summary>Whether an ability is on for somebody, such as for a mark on its button. One that nobody has switched counts as the first choice says that asks for the switches in the
    /// brain that decides now, and as off without one.</summary>
    public bool IsOn(WorldView world, EntityId who, AbilityDefinition ability)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(ability);
        return ability.Ai.Autocast && (Find(world, who, ability.Id) ?? FindDefault(world, who) == AutocastDefault.On);
    }

    /// <summary>Whether a choice may use an ability, by its marks and the switches.</summary>
    internal bool Counts(WorldView world, EntityId who, AbilityDefinition ability, UseAbilities choice) =>
        choice.HasMarksOf(ability)
            && (choice.Autocast is null || (ability.Ai.Autocast ? Find(world, who, ability.Id) : null) is not { } isOn ? choice.Autocast is not AutocastDefault.Off : isOn);

    /// <summary>Whether a choice may use any ability at all.</summary>
    internal bool HasAny(WorldView world, EntityId who, AutocastDefault? untouched) =>
        untouched is not AutocastDefault.Off || world.TryFindInList(who, _switches, true, static (in AutocastSwitch one, in bool isOn) => one.IsOn == isOn, out _);

    private bool? Find(WorldView world, EntityId who, DefinitionId ability) =>
        world.TryFindInList(who, _switches, ability, static (in AutocastSwitch one, in DefinitionId wanted) => one.Ability == wanted, out AutocastSwitch found) ? found.IsOn : null;

    private static AutocastDefault? FindDefault(WorldView world, EntityId who)
    {
        if (!Brains.TryFind(world, who, out _, out Brain? brain, out _))
        {
            return null;
        }
        for (int index = 0; index < brain.Choices.Count; index++)
        {
            if (brain.Choices[index] is UseAbilities { Autocast: { } untouched })
            {
                return untouched;
            }
        }
        return null;
    }
}

internal readonly record struct AutocastSwitch(DefinitionId Ability, bool IsOn);

[JsonSerializable(typeof(AutocastSwitch))]
internal sealed partial class AutocastForms : JsonSerializerContext;
