// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Simulation.Items.Modifiers;
using Ore.Simulation.Loot;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Definitions;

/// <summary>Items that can be found only once in a game have been found.</summary>
internal readonly record struct ItemsFound(EntityId World, IReadOnlyList<DefinitionId> Items);

internal sealed class NoteFoundOperation(ListKind<DefinitionId> found) : Operation<ItemsFound, ItemsFound>
{
    private readonly ListKind<DefinitionId> _found = found;

    protected internal override void Describe(in ItemsFound request, OperationScope scope)
    {
        scope.AddTarget(request.World);
        scope.AllowChange(request.World, _found);
    }

    protected internal override ItemsFound Resolve(in ItemsFound request, OperationRolls rolls) => request;

    protected internal override bool CanBeReplaced(in ItemsFound outcome) => false;

    protected internal override void Apply(in ItemsFound request, in ItemsFound outcome, OperationChanges changes)
    {
        List<DefinitionId> all = [];
        changes.World.GetList(request.World, _found, all);
        changes.SetList(request.World, _found, [.. all.Union(request.Items).OrderBy(static id => id.Value, StringComparer.Ordinal)]);
    }

    protected internal override void Tell(in ItemsFound request, in ItemsFound outcome, OperationEvents events) => events.Tell(outcome);
}

/// <summary>Which items of <see cref="ItemRarity.FoundOnce"/> and <see cref="ItemLoot.FoundOnce"/> a world has found.</summary>
internal sealed class FoundOnce(ListKind<DefinitionId> found, NoteFoundOperation note, Func<DefinitionId, DefinitionId> getCurrentId)
{
    private readonly ListKind<DefinitionId> _found = found;
    private readonly NoteFoundOperation _note = note;
    private readonly Func<DefinitionId, DefinitionId> _getCurrentId = getCurrentId;

    /// <summary>What a draw may not give again. Give it to <see cref="Keep"/> once all is drawn.</summary>
    public Limit Begin(WorldView world) => new(this, world);

    /// <summary>Asks the world to remember what was drawn.</summary>
    public void Keep(RuleContext rule, Limit limit)
    {
        if (limit.Drawn.Count > 0)
        {
            rule.Request(_note, new ItemsFound(rule.World.Entity, limit.Drawn));
        }
    }

    // What was drawn in this step is not in the state yet, and another rule may draw before it is.
    private sealed class JustDrawn : HashSet<DefinitionId>;

    internal sealed class Limit : LootLimit<EntityDefinition>
    {
        private readonly WorldView _world;
        private readonly HashSet<DefinitionId> _gone;

        public Limit(FoundOnce items, WorldView world)
        {
            _world = world;
            List<DefinitionId> found = [];
            world.GetList(world.Entity, items._found, found);
            _gone = [.. found.Select(items._getCurrentId), .. world.PerWorld<JustDrawn>()];
        }

        public List<DefinitionId> Drawn { get; } = [];

        public override bool IsOnce(EntityDefinition item, ItemRarity? rarity) => item.Loot?.FoundOnce ?? rarity?.FoundOnce ?? false;

        public override bool IsGone(EntityDefinition item, ItemRarity? rarity) => IsOnce(item, rarity) && _gone.Contains(item.Id);

        public override void Note(EntityDefinition item, ItemRarity? rarity)
        {
            if (IsOnce(item, rarity) && _gone.Add(item.Id))
            {
                _world.PerWorld<JustDrawn>().Add(item.Id);
                Drawn.Add(item.Id);
            }
        }
    }
}
