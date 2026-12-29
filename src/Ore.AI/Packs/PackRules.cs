// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation;
using Ore.Simulation.Definitions;
using Ore.Simulation.Formations;
using Ore.Simulation.Rules;
using Ore.Simulation.Setup;
using Ore.Simulation.State;

namespace Ore.AI.Packs;

/// <summary>Adds to a game what a pack does by itself.</summary>
public static class PackRules
{
    /// <summary>Adds the rule <see cref="FindsPack"/>, by which those who are alone form packs. It comes after the groups.</summary>
    /// <param name="setup">The game.</param>
    /// <param name="entities">What the groups are made from.</param>
    /// <param name="isHostile">Whether the first would fight the second, as in <see cref="Decisions.BrainOptions.IsHostile"/>.</param>
    /// <exception cref="InvalidOperationException">Groups are not declared yet.</exception>
    public static void AddFindingPacks(this GameSetup setup, EntityDefinitions entities, Func<WorldView, EntityId, EntityId, bool> isHostile)
    {
        ArgumentNullException.ThrowIfNull(setup);
        ArgumentNullException.ThrowIfNull(entities);
        ArgumentNullException.ThrowIfNull(isHostile);
        if (!setup.Rules.HasGroups)
        {
            throw new InvalidOperationException("Packs are declared after groups.");
        }
        setup.Rules.AddRule("ai:finds-pack", 1, new FindsPackRule(entities, isHostile, setup.Facts, setup.Rules.AddTurns("ai:waits-to-find-pack")));
        setup.AddLastStep(() => setup.Content.FindAll<FindsPack>().Where(static one => !one.Value.What.Definition.IsGroup)
            .Select(static one => one.Problem($"'{one.Value.What.Id}' is no group, so it is no pack.", ".what")));
    }

    /// <summary>Adds the rule <see cref="FacesEnemy"/>, by which the formation of a group faces the enemy.</summary>
    /// <param name="setup">The game.</param>
    /// <param name="awareness">What <see cref="AwarenessRules.AddAwareness"/> has given.</param>
    /// <param name="face">What <see cref="RuleSchemaBuilder.AddFormations"/> has given.</param>
    /// <param name="isHostile">Whether the first would fight the second, as in <see cref="Decisions.BrainOptions.IsHostile"/>.</param>
    public static void AddFacingEnemies(
        this GameSetup setup, Awareness awareness, Operation<FaceFormation, FormationFaced> face, Func<WorldView, EntityId, EntityId, bool> isHostile)
    {
        ArgumentNullException.ThrowIfNull(setup);
        ArgumentNullException.ThrowIfNull(awareness);
        ArgumentNullException.ThrowIfNull(face);
        ArgumentNullException.ThrowIfNull(isHostile);
        setup.Rules.AddRule("ai:faces-enemy", 1, new FacesEnemyRule(awareness, face, isHostile), AwarenessForms.Default.WeakId);
    }
}
