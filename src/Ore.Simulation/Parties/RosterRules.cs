// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Content.Formulas;
using Ore.Simulation.Commands;
using Ore.Simulation.Facts;
using Ore.Simulation.Rules;
using Ore.Simulation.Setup;
using Ore.Simulation.State;

namespace Ore.Simulation.Parties;

/// <summary>The setup call for rosters.</summary>
public static class RosterRules
{
    /// <summary>Lets members join and leave a group that has the rule <c>roster:limits</c>, with the commands <c>recruit {who} {into} {to}</c>,
    /// <c>dismiss {who} {to}</c> and <c>rejoin {who} {into}</c>, and with functions such as <c>in_party</c> and <c>can_recruit</c>. It comes
    /// after <see cref="RuleSchemaBuilder.AddGroups"/>.</summary>
    /// <param name="setup">The game.</param>
    /// <param name="options">What the game decides, or null for the defaults.</param>
    /// <returns>Who joins and leaves, for code that asks for it, such as a screen.</returns>
    /// <exception cref="InvalidOperationException">Groups are not declared yet.</exception>
    public static Roster AddRoster(this GameSetup setup, RosterOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(setup);
        RuleSchemaBuilder rules = setup.Rules;
        if (!rules.HasGroups)
        {
            throw new InvalidOperationException("A roster is declared after groups.");
        }
        // What a load resets of somebody is reset in the reserve too.
        ListKind<SavedReserveEntry> reserve = rules.States.AddList(
            "roster:reserve", 1, RosterForms.Default.SavedReserveEntry, isLasting: true, withoutResets: static (entry, resets) => entry with { Record = entry.Record.Without(resets) });
        Roster roster = new(setup, options ?? new RosterOptions(), reserve, rules.States.AddList("roster:reserve-numbers", 1, RosterForms.Default.SavedNumber, isLasting: true));
        rules.AddOperation("roster:recruit", roster.Recruit);
        rules.AddOperation("roster:dismiss", roster.Dismiss);
        rules.AddOperation("roster:tell-dismissed", roster.TellDismissed);
        rules.AddOperation("roster:rejoin", roster.Rejoin);
        rules.AddOperation("roster:tell-rejoin-failed", roster.TellRejoinFailed);
        rules.AddOperation("roster:enter-reserve", roster.Enter);
        rules.AddOperation("roster:leave-reserve", roster.Leave);
        rules.AddRule("roster:limits", 1, new RosterLimitsRule(roster));
        rules.AddRule("roster:leaving", 1, new LeavingRule(roster));
        setup.Commands.Add(
            "recruit",
            [CommandParameter.Somebody("who").AsPresent(), CommandParameter.Somebody("into").AsPresent(), CommandParameter.OneOf<RosterPlace>("to").AsOptional()],
            roster.Recruit,
            static call => new Recruit(GroupOf(call, "into"), call["who"], call.Has("to") ? call.GetOneOf<RosterPlace>("to") : RosterPlace.Party));
        setup.Commands.Add(
            "dismiss",
            [CommandParameter.Somebody("who").AsPresent(), CommandParameter.OneOf<LeavesTo>("to").AsOptional()],
            roster.Dismiss,
            static call => new Dismiss(GroupOf(call, "who"), call["who"], call.Has("to") ? call.GetOneOf<LeavesTo>("to") : LeavesTo.World));
        // Whoever is in the reserve is nobody in the world, so only their name is asked for.
        setup.Commands.Add(
            "rejoin",
            [CommandParameter.Known("who", "a thing of a level", name => DefinitionId.TryCreate(name, out DefinitionId id) && setup.Levels?.Find(id) is not null), CommandParameter.Somebody("into").AsPresent()],
            roster.Rejoin,
            static call => new Rejoin(GroupOf(call, "into"), new DefinitionId(call.GetText("who")), call["into"]));
        RosterFunctions.Add(setup, roster);
        return roster;
    }

    private static EntityId GroupOf(CommandCall call, string name) => Roster.GroupOf(call.World, call[name]);
}
