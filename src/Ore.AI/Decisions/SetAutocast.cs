// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Simulation;
using Ore.Simulation.Abilities;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.AI.Decisions;

/// <summary>Asks for somebody to use an ability by themselves from now on, or no more.</summary>
/// <param name="Who">Who it is.</param>
/// <param name="Ability">One that they know, with <see cref="AbilityAi.Autocast"/>. One that they do not know now can only be switched off.</param>
/// <param name="IsOn">Whether they use it by themselves.</param>
public readonly record struct SetAutocast(EntityId Who, DefinitionId Ability, bool IsOn);

/// <summary>Somebody uses an ability by themselves from now on, or no more. It is told to them.</summary>
/// <param name="Who">Who it is.</param>
/// <param name="Ability">The ability.</param>
/// <param name="IsOn">Whether they use it by themselves.</param>
public readonly record struct AutocastChanged(EntityId Who, DefinitionId Ability, bool IsOn);

internal sealed class SetAutocastOperation(Abilities? abilities, ListKind<AutocastSwitch> switches) : Operation<SetAutocast, AutocastChanged>
{
    private static readonly Refusal CannotBeSwitched = new("it is not used by itself") { Kind = new("ai:no-autocast") };
    private static readonly Refusal NotKnown = new("they do not have it at the moment") { Kind = new("abilities:not_known") };
    private static readonly Refusal IsSoAlready = new("it is switched like that already") { Kind = new("ore:same-as-present") };

    private readonly Abilities? _abilities = abilities;
    private readonly ListKind<AutocastSwitch> _switches = switches;

    protected override void Describe(in SetAutocast request, OperationScope scope)
    {
        scope.AddTarget(request.Who);
        scope.AllowChange(request.Who, _switches);
    }

    protected override Refusal? Check(in SetAutocast request, WorldView world)
    {
        if (_abilities?.Find(request.Ability) is not { Ai.Autocast: true } ability)
        {
            return CannotBeSwitched;
        }
        return Find(world, request.Who).Contains(new(request.Ability, request.IsOn)) ? IsSoAlready
            : request.IsOn && !Knows(world, request.Who, ability) ? NotKnown
            : null;
    }

    protected override AutocastChanged Resolve(in SetAutocast request, OperationRolls rolls) => new(request.Who, request.Ability, request.IsOn);

    protected override bool CanBeReplaced(in AutocastChanged outcome) => false;

    protected override void Apply(in SetAutocast request, in AutocastChanged outcome, OperationChanges changes)
    {
        List<AutocastSwitch> all = Find(changes.World, request.Who);
        for (int index = all.Count - 1; index >= 0; index--)
        {
            if (all[index].Ability == request.Ability)
            {
                all.RemoveAt(index);
            }
        }
        all.Add(new(request.Ability, request.IsOn));
        changes.SetList(request.Who, _switches, [.. all]);
    }

    protected override void Tell(in SetAutocast request, in AutocastChanged outcome, OperationEvents events) => events.Tell(outcome);

    private List<AutocastSwitch> Find(WorldView world, EntityId who)
    {
        List<AutocastSwitch> all = [];
        world.GetList(who, _switches, all);
        return all;
    }

    private static bool Knows(WorldView world, EntityId who, AbilityDefinition ability)
    {
        using RentedList<AbilityDefinition> known = new();
        Abilities.FindKnown(world, who, known.List);
        foreach (AbilityDefinition one in known.List)
        {
            if (one.Id == ability.Id)
            {
                return true;
            }
        }
        return false;
    }
}
