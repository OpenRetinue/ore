// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.AI.Decisions;
using Ore.Content;
using Ore.Simulation.Combat;
using Ore.Simulation.Setup;
using Ore.Simulation.Statuses;

namespace Ore.AI.Moods;

/// <summary>The setup call for moods.</summary>
public static class MoodRules
{
    /// <summary>Adds moods from the content, the rule <c>ai:mood</c> that lets somebody feel one, and the command
    /// <c>change_mood {who} {mood} {add} {to} {by} {status} {diminishesBy}</c>.</summary>
    /// <param name="setup">The game.</param>
    /// <param name="brains">From <see cref="BrainRules.AddBrain"/>.</param>
    /// <param name="statuses">From <see cref="StatusRules.AddStatuses"/>.</param>
    /// <param name="options">What the game says, or null.</param>
    /// <param name="folder">The folder of the moods, which may be empty.</param>
    public static GameMoods AddMoods(this GameSetup setup, Brains brains, GameStatuses statuses, MoodOptions? options = null, string folder = "moods")
    {
        ArgumentNullException.ThrowIfNull(setup);
        ArgumentNullException.ThrowIfNull(brains);
        ArgumentNullException.ThrowIfNull(statuses);
        setup.Facts.AddRole(MoodPlan.User);
        setup.Facts.AddRole(CombatRules.Source);
        setup.Facts.AddRole(MoodPlan.Friend);
        GameMoods moods = new(brains, setup.Facts, setup.Commands, options ?? new MoodOptions());
        DefinitionCatalog<MoodDefinition> catalog = setup.Content.AddDefinitions<MoodDefinition>(folder, optional: true, check: moods.Check);
        moods.Catalog = catalog;
        setup.Rules.AddOperation("ai:change-mood", moods.Change);
        setup.Rules.AddOperation("ai:control-changed", moods.ControlChanged);
        setup.Rules.AddOperation("ai:friend-event", moods.TellFriend);
        setup.Rules.AddOperation("ai:mood-of-kind-changed", moods.KindChanged);
        setup.Rules.AddRule("ai:moods", 1, new MoodsOfAllRule(moods));
        setup.Rules.AddRule("ai:mood", 1, new FeelsMoodRule(moods), MoodForms.Default.MoodState);
        ChangeMood.AddCommand(setup.Commands, moods, catalog, statuses);
        return moods;
    }
}
