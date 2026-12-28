// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Characters.Equipment;
using Ore.Content;
using Ore.Content.Formulas;
using Ore.Navigation;
using Ore.Physics.Shapes;
using Ore.Simulation.Facts;
using Ore.Simulation.Items;
using Ore.Simulation.Items.Modifiers;
using Ore.Simulation.Loot;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Definitions;

/// <summary>Gives its owner what the definition says, and ends. So loot is drawn with the random numbers of the world, however the owner is
/// created. What has no room falls to the ground beside them.</summary>
internal sealed record HoldAtStart(DefinitionId Of) : RuleParameters;

internal sealed class HoldAtStartRule(EntityDefinitions definitions, DrawnItems drawn) : Rule<HoldAtStart>, IReactTo<Attached>
{
    private readonly EntityDefinitions _definitions = definitions;
    private readonly DrawnItems _drawn = drawn;

    // A bag is filled although nobody wears it, and the dead have what they had when they are made again.
    protected internal override SleepReasons GetStaysAwakeWhile(HoldAtStart parameters) => SleepReasons.NotInUse | SleepReasons.NeedFails | SleepReasons.OwnerDead;

    // Once, when an entity with things to hold is made.
    [IgnoreAllocation]
    public void React(RuleContext rule, in Attached happened)
    {
        List<DrawnItem> items = [];
        EntityDefinition? definition = _definitions.Find(Parameters(rule).Of);
        IReadOnlyList<SlotSet> slotsOfHolds = definition is null ? [] : _definitions.GetSlotsOfHolds(definition);
        for (int index = 0; index < slotsOfHolds.Count; index++)
        {
            HeldAtStart held = definition!.Holds[index];
            if (held.Item is { } item)
            {
                DrawnItems.Add(items, item.Definition, held.Amount, slotsOfHolds[index]);
                continue;
            }
            _drawn.Draw(held.Table!.Definition, _definitions.GetLootScope(rule.World, rule.Owner), rule, items);
        }
        for (int index = 0; index < items.Count; index++)
        {
            NewEntity item = Transience.Pass(rule.World, rule.Owner, _drawn.Make(items[index].What, items[index].Made));
            rule.Create(item with { Item = new NewItem(rule.Owner, items[index].Slots) { Count = items[index].Amount, KeepsRest = true } }, Lasts.ByItself, out _)
                .IfRefused((Item: item, Drawn: items[index], Index: index), static (rule, _, refused) => LayBeside(rule, refused.Item, refused.Drawn, refused.Index));
        }
        rule.End();
    }

    // Text only for the error that it reports.
    [IgnoreAllocation]
    private static string Lost(DefinitionId of, DefinitionId what) => $"'{of}' has no room for '{what}' and stands nowhere, so it is lost.";

    private static void LayBeside(RuleContext rule, NewEntity item, in DrawnItem drawn, int index)
    {
        if (LootScatter.TryFindBeside(rule.World, rule.Owner, index, out NavigationPlace place))
        {
            rule.Create(item with { Item = new NewItem(place) { Count = drawn.Amount } }, Lasts.ByItself);
        }
        else
        {
            rule.ReportError(Lost(Parameters(rule).Of, drawn.What.Id));
        }
    }
}
