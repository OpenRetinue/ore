// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Simulation.Facts;
using Ore.Simulation.Rules;
using Ore.Simulation.Setup;
using Ore.Simulation.State;

namespace Ore.Narrative.Quests;

/// <summary>The setup call of quests for a game.</summary>
public static class QuestRules
{
    /// <summary>Adds quests, and lets conditions ask for them: <c>quest_active(rats)</c>, <c>quest_done(rats)</c>
    /// for one that has ended without failing, and <c>quest_failed(rats)</c>. The game adds the kinds of rewards
    /// with <see cref="ContentCatalog.AddVariant"/>, under <see cref="QuestReward"/>.</summary>
    /// <exception cref="ArgumentException">They are added already.</exception>
    public static QuestLog AddQuests(this GameSetup setup, QuestOptions? options = null) => setup.AddQuests<QuestDefinition>(options);

    /// <inheritdoc cref="AddQuests(GameSetup, QuestOptions?)"/>
    /// <typeparam name="T">The game's own kind of quest.</typeparam>
    public static QuestLog AddQuests<T>(this GameSetup setup, QuestOptions? options = null)
        where T : QuestDefinition
    {
        ArgumentNullException.ThrowIfNull(setup);
        options ??= new QuestOptions();
        QuestLog? log = null;
        DefinitionCatalog<T> quests = setup.Content.AddDefinitions<T>(options.Folder, check: quest => log!.Check(quest));
        RuleSchemaBuilder rules = setup.Rules;
        ListKind<QuestEntry> entries = rules.States.AddList(
            KeepQuestsRule.Name, 1, QuestForms.Default.QuestEntry, isLasting: true,
            comesBackAs: entries => quests.WithCurrentIds(entries, static entry => entry.Quest, static (entry, id) => entry with { Quest = id }));
        log = new QuestLog(options, () => quests.All, setup.Facts, entries, setup.Commands)
        {
            Changes = rules.ChangeAspects.Add("narrative:quests"),
        };
        rules.CountChanges(entries, log.Changes);
        foreach (QuestRole role in options.Roles.Where(role => !setup.Facts.Roles.Contains(role.Name)))
        {
            setup.Facts.AddRole(role.Name);
        }
        foreach (GameFunction function in log.Functions)
        {
            setup.Facts.AddFunction(function);
        }
        rules.AddOperation("narrative:advance-quest", log.Advance);
        rules.AddOperation("narrative:quest-acts", log.Act);
        rules.AddOperation("narrative:quests-due", log.Look);
        rules.AddRule(KeepQuestsRule.Name, 1, new KeepQuestsRule(log));
        setup.AddLastStep(log.Prepare);
        setup.AddLastStep(() => log.CheckPlaces(setup.Content.FindAll<QuestTask>()));
        rules.AddLoadCheck(log.TakeLost);
        return log;
    }
}
