// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Content.Formulas;
using Ore.Simulation.Definitions;
using Ore.Simulation.Facts;
using Ore.Simulation.Setup;

namespace Ore.Simulation.Items;

/// <summary>Adds the hands of a game.</summary>
public static class HandRules
{
    /// <summary>Adds the file of content with the <see cref="HandSettings"/>. Formulas can ask for a stance with <c>has_stance(dual)</c>, also of a
    /// role, as in <c>target.has_stance(dual)</c>.</summary>
    /// <param name="setup">The game.</param>
    /// <param name="entities">The definitions, whose marks give the grips of items.</param>
    /// <param name="path">The file.</param>
    public static Hands AddHands(this GameSetup setup, EntityDefinitions entities, string path = "items/hands.json")
    {
        ArgumentNullException.ThrowIfNull(setup);
        ArgumentNullException.ThrowIfNull(entities);
        ContentRecord<HandSettings> record = setup.Content.AddRecord<HandSettings>(path);
        setup.AddLastStep(() => record.Value.FindFaults().Select(fault => new ContentProblem
        {
            Path = record.Path,
            Code = ContentErrors.Invalid,
            Message = fault.Fault,
            JsonPath = fault.Member,
        }));
        Hands hands = new(record, entities);
        setup.Hands = hands;
        setup.Rules.IsInHand = hands.IsInHand;
        setup.Content.AddNamesOf(
            record, static settings => settings.Stances.Select(static stance => stance.Stance).Append(settings.Fallback), static id => new Stance(id), static id => $"There is no stance '{id}'.");
        setup.Facts.AddFunction(ActorFunction.Of<Stance>("has_stance", FormulaType.Flag, (world, who, stance) => hands.GetStance(world, who) == stance.Id ? 1 : 0));
        return hands;
    }
}
