// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Content.Formulas;
using Ore.Simulation.Commands;
using Ore.Simulation.Facts;
using Ore.Simulation.Regions;
using Ore.Simulation.Rules;
using Ore.Simulation.Setup;

namespace Ore.Simulation.Exploration;

/// <summary>What <c>explored(name)</c> asks about.</summary>
internal sealed record PlaceToExplore(DefinitionId Id) : IDefinition;

/// <summary>The setup call for explored ground.</summary>
public static class ExplorationRules
{
    /// <summary>Lets a game remember which ground was seen, and adds the command <c>uncover {region} {floor}</c>. With <see cref="ExplorationOptions.Places"/>
    /// it also adds the function <c>explored(name)</c>, which gives the degree at a thing of a level or an arrival.</summary>
    /// <param name="setup">The game.</param>
    /// <param name="map">Its pieces, from <see cref="RegionRules.AddPieces"/>.</param>
    /// <param name="options">Who explores, and how far.</param>
    /// <exception cref="ArgumentException">It is added already, or an option has no meaning.</exception>
    public static ExploredRegions AddExploration(this GameSetup setup, RegionMap map, ExplorationOptions options)
    {
        ArgumentNullException.ThrowIfNull(setup);
        ArgumentNullException.ThrowIfNull(map);
        ArgumentNullException.ThrowIfNull(options);
        options.ThrowIfInvalid();
        RuleSchemaBuilder rules = setup.Rules;
        ExploredRegions exploration = new(map, options, rules.States.AddList("exploration:squares", 1, ExplorationForms.Default.ExploredBlock, isLasting: true));
        rules.AddOperation("exploration:uncover", exploration.Uncover);
        rules.AddOperation("exploration:explore", exploration.Explore);
        rules.AddRule(KeepExploringRule.Name, 1, new KeepExploringRule(exploration));
        rules.AddRule(ExploresRule.Name, 1, new ExploresRule(exploration), ExplorationForms.Default.Look);
        setup.Commands.Add(
            "uncover",
            [
                CommandParameter.Known("region", "a region", region => map.FindRegion(region) >= 0),
                CommandParameter.Known("floor", "a floor of a piece", floor => Enumerable.Range(0, map.Pieces.Count).Any(piece => map.GetPiece(piece).Floor == floor)).AsOptional(),
            ],
            exploration.Uncover,
            static call => new Uncover(call.World.Entity, call.GetText("region")) { Floor = call.Has("floor") ? call.GetText("floor") : null });
        if (options.Places is { } places)
        {
            setup.Content.AddFreeNames(static id => new PlaceToExplore(id));
            setup.Facts.AddFunction(GameFunction.Of<PlaceToExplore>(
                "explored",
                FormulaType.Number,
                (scope, name) => places.TryFind(scope.World, name.Id, out NamedPlace place) ? exploration.GetDegree(scope.World, place.At) : 0,
                name => places.FindFault(name.Id)));
        }
        return exploration;
    }
}
