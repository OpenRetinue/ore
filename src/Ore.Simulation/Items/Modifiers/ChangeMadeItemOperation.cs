// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.Definitions;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Items.Modifiers;

internal sealed class ChangeMadeItemOperation(ItemModifiers modifiers, Func<EntityDefinitions?> getDefinitions) : Operation<ChangeMadeItem, MadeItemChanged>
{
    private static readonly Refusal HasChanged = new("the item has changed meanwhile") { Kind = ItemRefusals.Changed };

    private static readonly Refusal IsSo = new("it is made like that already") { Kind = new("ore:same-as-present") };

    private readonly ItemModifiers _modifiers = modifiers;
    private readonly Func<EntityDefinitions?> _getDefinitions = getDefinitions;

    protected internal override bool IsOftenRefused => true;

    protected internal override void Describe(in ChangeMadeItem request, OperationScope scope)
    {
        scope.AddTarget(request.Item);
        scope.AddHolders(request.Item);
        scope.SetSource(request.By);
    }

    protected internal override Refusal? Check(in ChangeMadeItem request, WorldView world)
    {
        if (!world.IsItem(request.Item))
        {
            return Refusal.Mistake("it is not an item");
        }
        if (request.Why is { } why)
        {
            return why;
        }
        ItemModifiers.TryGetMade(world, request.Item, out MadeItem? now);
        return request.FollowsBefore && !Equals(now, request.Before) ? HasChanged
            : FindMistake(request, now, world) is { } mistake ? Refusal.Mistake(mistake)
            : Equals(now, request.Made) ? IsSo
            : world.CheckRemade(request.Item, request.Made, cells: null);
    }

    // One that the content has no more may stay, since it does nothing.
    [IgnoreAllocation]
    private string? FindMistake(in ChangeMadeItem request, MadeItem? now, WorldView world)
    {
        MadeItem made = request.Made;
        return _getDefinitions() is not { } definitions || !definitions.TryGet(world, request.Item, out EntityDefinition? what) ? "no definition says what it is"
            : what.Stack > 1 ? "what stacks is made with nothing"
            : made.Level < 0 ? "a level is 0 or more"
            : made.Rarity != default && _modifiers.FindRarity(made.Rarity) is null ? $"there is no rarity '{made.Rarity}'"
            : made.Modifiers.FirstOrDefault(picked => !_modifiers.Catalog.TryGet(picked.Modifier, out _) && now?.Modifiers.Any(picked.IsAlike) != true) is { } missing ? $"there is no modifier '{missing.Modifier}'"
            : made.Modifiers.DistinctBy(static picked => picked.Modifier).Count() < made.Modifiers.Count ? "a modifier is on an item only once"
            : null;
    }

    // Seldom, since somebody has to work on the item for it.
    [IgnoreAllocation]
    protected internal override MadeItemChanged Resolve(in ChangeMadeItem request, OperationRolls rolls)
    {
        WorldView world = rolls.World;
        ItemModifiers.TryGetMade(world, request.Item, out MadeItem? before);
        List<(EntityId, EntityId, GridCell?)> cells = [];
        world.CheckRemade(request.Item, request.Made, cells);
        return new(request.Item, world.TryGetHolder(request.Item, out EntityId holder) ? holder : default, before, request.Made, request.By, request.Cause) { Cells = cells };
    }

    protected internal override bool CanBeReplaced(in MadeItemChanged outcome) => false;

    [IgnoreAllocation]
    protected internal override void Apply(in ChangeMadeItem request, in MadeItemChanged outcome, OperationChanges changes)
    {
        MadeItem? before = outcome.Before;
        PickedModifier[] kept = [.. outcome.After.Modifiers.Where(picked => before?.Modifiers.Any(picked.IsAlike) == true)];
        MadeItem added = outcome.After with { Modifiers = [.. outcome.After.Modifiers.Except(kept)] };
        changes.Remake(request.Item, outcome.After, [.. kept.Select(static picked => picked.Modifier)], [.. _modifiers.GiftsOf(added)], outcome.Cells, outcome.NewRules);
    }

    protected internal override void Tell(in ChangeMadeItem request, in MadeItemChanged outcome, OperationEvents events)
    {
        for (int index = 0; index < outcome.NewRules.Count; index++)
        {
            events.TellAttached(outcome.NewRules[index]);
        }
        events.Tell(outcome);
        using RentedList<EntityId> told = new();
        if (outcome.Holder != default)
        {
            events.TellItemsChanged(outcome.Holder, request.By, request.Cause, told.List);
        }
        for (int index = 0; index < outcome.Cells.Count; index++)
        {
            events.TellItemsChanged(outcome.Cells[index].Holder, request.By, request.Cause, told.List);
        }
    }
}
