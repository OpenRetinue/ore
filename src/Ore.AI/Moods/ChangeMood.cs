// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Simulation.Commands;
using Ore.Simulation.Rules;
using Ore.Simulation.State;
using Ore.Simulation.Statuses;

namespace Ore.AI.Moods;

/// <summary>Changes the level of a mood on purpose, see <see cref="GameMoods.Change"/>. It does nothing to whoever does not feel it.</summary>
/// <param name="Who">Whose mood.</param>
/// <param name="Mood">Which.</param>
/// <param name="By">Towards whom they feel it if it begins a stage, or the default for nobody.</param>
public readonly record struct ChangeMood(EntityId Who, DefinitionId Mood, EntityId By = default)
{
    /// <summary>What is added to the level, before <see cref="To"/>. Below 0 it calms.</summary>
    public double Add { get; init; }

    /// <summary>The level to which it rises at least.</summary>
    public double To { get; init; }

    /// <summary>What a stage gives that it begins, or null for the status of the stage. With a status it begins the stage anew also while one holds.</summary>
    public ActiveStatus? Status { get; init; }

    /// <summary>As <see cref="MoodRise.DiminishesBy"/>.</summary>
    public double? DiminishesBy { get; init; }

    private const string WhoName = "who";
    private const string MoodName = "mood";
    private const string AddName = "add";
    private const string ToName = "to";
    private const string ByName = "by";
    private const string StatusName = "status";
    private const string DiminishesByName = "diminishesBy";

    internal static void AddCommand(GameCommands commands, GameMoods moods, DefinitionCatalog<MoodDefinition> catalog, GameStatuses statuses) => commands.Add(
        "change_mood",
        [
            CommandParameter.Somebody(WhoName), CommandParameter.Definition(MoodName, catalog), CommandParameter.Formula(AddName).AsOptional(), CommandParameter.Formula(ToName, 0).AsOptional(),
            CommandParameter.Somebody(ByName).AsOptional(), CommandParameter.Definition(StatusName, id => statuses.All.FirstOrDefault(status => status.Id == id)).AsOptional(),
            CommandParameter.Formula(DiminishesByName, 0).AsOptional(),
        ],
        moods.Change,
        static call => new ChangeMood(call[WhoName], call.GetDefinition<MoodDefinition>(MoodName).Id, call.Has(ByName) ? call[ByName] : default)
        {
            Add = call.Has(AddName) ? call.GetNumber(AddName) : 0,
            To = call.Has(ToName) ? call.GetNumber(ToName) : 0,
            Status = call.Has(StatusName) ? new ActiveStatus(new DefinitionReference<StatusDefinition>(call.GetDefinition<StatusDefinition>(StatusName))) : null,
            DiminishesBy = call.Has(DiminishesByName) ? call.GetNumber(DiminishesByName) : null,
        },
        findFault: static given => given.ContainsKey(AddName) == given.ContainsKey(ToName) ? $"'change_mood' needs '{AddName}' or '{ToName}'."
            : given.ContainsKey(DiminishesByName) && given.GetValueOrDefault(MoodName) is MoodDefinition { Diminishes: null } ? $"'{DiminishesByName}' counts only for a mood with 'diminishes'."
            : null);
}

/// <summary>A player controls somebody now, or no longer does, see <see cref="GameMoods.ControlChanged"/>.</summary>
/// <param name="Who">Whom.</param>
public readonly record struct ControlChanged(EntityId Who);
