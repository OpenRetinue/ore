// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Simulation.Definitions;
using Ore.Simulation.Rules;

namespace Ore.Simulation.Items.Modifiers;

/// <summary>Rolls what an item is made with that no table has drawn, by <see cref="EntityDefinition.Made"/>, and ends. So it is rolled with the random numbers of the world, however
/// the item is created.</summary>
internal sealed record MakeItem(DefinitionId Of) : RuleParameters;

internal sealed class MakeItemRule(ItemModifiers modifiers, Func<EntityDefinitions?> getDefinitions) : Rule<MakeItem>, IReactTo<Attached>
{
    private readonly ItemModifiers _modifiers = modifiers;
    private readonly Func<EntityDefinitions?> _getDefinitions = getDefinitions;

    protected internal override SleepReasons GetStaysAwakeWhile(MakeItem parameters) => SleepReasons.NotInUse | SleepReasons.NeedFails | SleepReasons.OwnerDead;

    // Once, when the item is made.
    [IgnoreAllocation]
    public void React(RuleContext rule, in Attached happened)
    {
        if (_getDefinitions() is { } definitions && definitions.Find(Parameters(rule).Of) is { } what && _modifiers.Roll(new(what, 1), rule.Random) is { } made)
        {
            FoundOnce.Limit limit = definitions.Found.Begin(rule.World);
            limit.Note(what, _modifiers.FindRarity(made.Rarity));
            definitions.Found.Keep(rule, limit);
            rule.Attach(rule.Owner, made, Lasts.ByItself);
            foreach ((DefinitionId giver, RuleParameters gift) in _modifiers.GiftsOf(made))
            {
                rule.Attach(new Attach(rule.Owner, gift) { GivenBy = giver }, out _);
            }
        }
        rule.End();
    }
}
