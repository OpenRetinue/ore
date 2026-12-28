// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Simulation.Loot;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Definitions;

/// <summary>Draws from a table, lays the items around its owner, and ends.</summary>
/// <param name="Table">The table.</param>
/// <param name="For">Who it is for, or the default for nobody.</param>
internal sealed record DropLoot(DefinitionId Table, WeakId For) : RuleParameters;

internal sealed class DropLootRule(DrawnItems drawn, TellLootOperation tell, Func<DefinitionId, LootTable<EntityDefinition>?> find) : Rule<DropLoot>, IReactTo<Attached>
{
    private static readonly Refusal Away = new("it is away") { Kind = new("ore:away") };

    private readonly DrawnItems _drawn = drawn;
    private readonly TellLootOperation _tell = tell;
    private readonly Func<DefinitionId, LootTable<EntityDefinition>?> _find = find;

    protected internal override Lifetime? GetLifetime(DropLoot parameters) => Lifetime.UntilRemoved;

    protected internal override SleepReasons GetStaysAwakeWhile(DropLoot parameters) => SleepReasons.OwnerDead;

    protected internal override Refusal? Check(DropLoot parameters, EntityId owner, WorldView world) =>
        world.IsAway(owner) ? Away
        : DrawnItems.CanLieAt(world, owner) ? null
        : Refusal.With("{About} is nowhere, so nothing can be created there", kind: new("ore:nowhere"), about: owner);

    // Once, when loot is to fall.
    [IgnoreAllocation]
    public void React(RuleContext rule, in Attached happened)
    {
        (DefinitionId table, WeakId wanted) = Parameters(rule);
        EntityId by = rule.World.TryResolve(wanted, out EntityId who) ? who : default;
        List<DrawnItem> items = [];
        _drawn.Draw(
            _find(table) ?? throw new InvalidOperationException($"There is no loot table '{table}'."), _drawn.ScopeOf(rule.World, rule.Owner, by), rule, items);
        _drawn.Lay(rule, items, by, _tell);
        rule.End();
    }
}
