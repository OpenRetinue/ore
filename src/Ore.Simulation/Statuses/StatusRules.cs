// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Content.Formulas;
using Ore.Simulation.Attributes;
using Ore.Simulation.Combat;
using Ore.Simulation.Commands;
using Ore.Simulation.Definitions;
using Ore.Simulation.Facts;
using Ore.Simulation.Rules;
using Ore.Simulation.Setup;
using Ore.Simulation.State;

namespace Ore.Simulation.Statuses;

/// <summary>The setup call for statuses.</summary>
public static class StatusRules
{
    internal const string GiveStatus = "give_status";

    private const string Value = "value";

    /// <summary>Adds statuses from the content, such as blessings and poisons, the rule <c>statuses:active</c> that gives one, the role <c>source</c> for whoever gave it, and the
    /// function <c>value(name)</c>, by which what a status gives reads its numbers. The function <c>has_status(poison)</c> asks for a status or a kind of them, <c>status_seconds(poison)</c> for its time left, <c>has_status_from(poison, user)</c> for one of a giver, and the
    /// commands are <c>give_status {who} {status}</c> and <c>end_status {who} {status}</c>.</summary>
    /// <param name="setup">The game.</param>
    /// <param name="folder">The folder of the statuses, which may be empty.</param>
    public static GameStatuses AddStatuses(this GameSetup setup, string folder = "statuses")
    {
        ArgumentNullException.ThrowIfNull(setup);
        FactNames names = setup.Facts;
        names.AddRole(CombatRules.Source);
        DefinitionCatalog<StatusDefinition> catalog = setup.Content.AddDefinitions<StatusDefinition>(folder, optional: true, check: status => FindFaults(status, names));
        GameStatuses statuses = new(names, catalog);
        setup.Rules.AddOperation("statuses:began", statuses.TellBegan);
        setup.Rules.AddOperation("statuses:renewed", statuses.TellRenewed);
        setup.Rules.AddOperation("statuses:ended", statuses.TellEnded);
        setup.Rules.AddOperation("statuses:end", statuses.End);
        setup.Rules.AddRule(ActiveStatusRule.Name, 2, new ActiveStatusRule(statuses, names), StatusForms.Default.ActiveStatusState);

        setup.Content.AddNamesOf(
            catalog, static status => IdKeys.Read(status.Values.Keys), static id => new StatusValue(id), static id => $"No status has a value '{id}'.");
        // It changes only when the status is renewed, which counts as a change of what the status gave.
        names.AddFunction(GameFunction.Of<StatusValue>(Value, FormulaType.Number, static (scope, value) => GameStatuses.Read(scope, value.Id)).AsSteady());

        setup.Content.AddNamesOf(
            catalog, static status => [status.Id, status.KindOrId], static id => new StatusName(id), static id => $"There is no status '{id}', and no kind of them.");
        names.AddFunction(ActorFunction.Of<StatusName>("has_status", FormulaType.Flag, static (world, who, name) => GameStatuses.Has(world, who, name.Id) ? 1 : 0, isSteady: false));
        names.AddFunction(ActorFunction.Of<StatusName>("status_seconds", FormulaType.Number, static (world, who, name) => GameStatuses.GetSecondsLeft(world, who, name.Id), isSteady: false));
        names.AddFunction(ActorFunction.Of<StatusName, RoleOrThing>(
            "has_status_from", FormulaType.Flag, static (scope, who, name, giver) => giver.Find(scope) is { } from && GameStatuses.Has(scope.World, who, name.Id, from) ? 1 : 0,
            static (_, giver) => giver.FindFaultAsSomebody()));
        setup.Commands.Add(
            GiveStatus,
            [CommandParameter.Somebody("who"), CommandParameter.Definition("status", catalog)],
            static (rule, call, giver) => giver.Follow(rule.Attach(
                new Attach(call["who"], new ActiveStatus(new DefinitionReference<StatusDefinition>(call.GetDefinition<StatusDefinition>("status")))) { Source = call.Source != default ? call.Source : call.User, Ability = call.Ability }, out _)));
        setup.Commands.Add(
            "end_status",
            [
                CommandParameter.Somebody("who"),
                CommandParameter.Definition("status", id => catalog.All.Any(status => status.Is(id)) ? new StatusName(id) : null, "a status or a kind of them"),
            ],
            statuses.End,
            static call => new EndStatus(call["who"], call.GetDefinition<StatusName>("status").Id));
        return statuses;
    }

    private static IEnumerable<DefinitionFault> FindFaults(StatusDefinition status, FactNames names)
    {
        if (status.Again == SecondStatus.KeepsStronger && status.Strength is null)
        {
            yield return new("$.strength", "'keepsStronger' compares the 'strength', so there has to be one.");
        }
        if (status.Seconds is { IsConstant: true } seconds && !(seconds.Evaluate(null) > 0))
        {
            yield return new("$.seconds", "A status lasts more than 0 seconds. One without 'seconds' lasts until something ends it.");
        }
        foreach (DefinitionFault fault in IdKeys.FindFaults(status.Values.Keys, "$.values"))
        {
            yield return fault;
        }
        IEnumerable<(string Path, Formula? Formula)> once = [("$.seconds", status.Seconds), ("$.strength", status.Strength), .. status.Values.Select(static one => ($"$.values.{one.Key}", (Formula?)one.Value))];
        foreach ((string path, Formula? formula) in once)
        {
            if (formula is null)
            {
                continue;
            }
            if (names.RolesIn(formula).Any(static role => role is not (FactNames.Owner or CombatRules.Source)))
            {
                yield return new(path, $"The numbers of a status read only whoever has it, without a role, and the '{CombatRules.Source}'.");
            }
            else if (path.StartsWith("$.values.", StringComparison.Ordinal) ? ValuesIn(formula, names).Any() : FindUnknown(formula) is not null)
            {
                yield return new(path, FindUnknown(formula) is { } unknown ? NoValue(unknown) : "The values of a status do not read each other.");
            }
        }
        foreach ((string key, RuleParameters rule) in status.Gives)
        {
            if (rule is OverTime dose && (dose.Seconds is not null || dose.Stack is not null || dose.Again != default))
            {
                yield return new($"$.gives.{key}", "A dose in a status lasts as long as that and meets no other, so it has no 'seconds', 'stack' or 'again'.");
            }
            if (rule is Hold { Seconds: not null })
            {
                yield return new($"$.gives.{key}", "A hold in a status lasts as long as that, so it has no 'seconds'.");
            }
            IEnumerable<Formula> read = rule switch
            {
                OverTime beats => [beats.Amount],
                AttributeChange change => change.Formulas,
                Absorbs shield => [shield.Amount],
                SharesHarm shares => [shares.Share],
                _ => [],
            };
            if (read.Select(FindUnknown).FirstOrDefault(static name => name is not null) is { } unknown)
            {
                yield return new($"$.gives.{key}", NoValue(unknown));
            }
        }

        string? FindUnknown(Formula formula) => ValuesIn(formula, names).FirstOrDefault(name => !status.Values.ContainsKey(name));

        string NoValue(string name) => $"The status has no value '{name}'.";
    }

    private static IEnumerable<string> ValuesIn(Formula formula, FactNames names) =>
        formula.Calls.Where(call => names.Functions[call.Function].Name == Value).Select(static call => call.Argument.Value);
}
