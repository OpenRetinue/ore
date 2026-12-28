// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using System.Text.Json;
using Ore.Content;
using Ore.Content.Formulas;
using Ore.Simulation.Facts;
using Ore.Simulation.Regions;
using Ore.Simulation.Rules;
using Ore.Simulation.State;
using Ore.Simulation.Things;

namespace Ore.Simulation.Commands;

/// <summary>A rule that does what content says, and hears of what is refused along the way.</summary>
public interface IActionGiver : ICommandGiver
{
    /// <summary>Something along the way was refused, and the rest goes on.</summary>
    void Report(RuleContext rule, Refusal why);

    void ICommandGiver.ReportOne(RuleContext rule, Refusal why) => Report(rule, why);
}

/// <summary>An action with its command found, ready to be done.</summary>
public sealed class PlannedAction
{
    private readonly GameAction _action;
    private readonly FactNames _names;
    private readonly Levels? _levels;
    private readonly string? _everybody;
    private readonly (string Role, string StandIn)? _standIn;
    private string[]? _roles;
    private string[]? _conditionRoles;

    /// <param name="action">The action.</param>
    /// <param name="names">The names that content uses.</param>
    /// <param name="commands">The commands of the game.</param>
    /// <param name="levels">The things that it can name, or null for none.</param>
    /// <param name="everybody">What else <see cref="GameAction.To"/> may be, for whoever sees to that itself.</param>
    /// <param name="isInScene">Whether a step of a scene does it, which can give the commands of <see cref="GameCommands.KeepForScenes"/>.</param>
    /// <param name="isInTimeline">Whether that is in a timeline, whose places can be where somebody was at a moment. Whoever does it gives them with <see cref="WithPoint"/>.</param>
    public PlannedAction(GameAction action, FactNames names, GameCommands commands, Levels? levels, string? everybody = null, bool isInScene = false, bool isInTimeline = false)
        : this(action, names, commands, levels, everybody, isInTimeline ? CommandPlaces.Moment : CommandPlaces.None, isInScene: isInScene)
    {
    }

    private PlannedAction(PlannedAction other, PreparedCommand? command) =>
        (_action, _names, _levels, _everybody, _standIn, Command, Problem) = (other._action, other._names, other._levels, other._everybody, other._standIn, command, other.Problem);

    internal PlannedAction(GameAction action, FactNames names, GameCommands commands, Levels? levels, string? everybody, CommandPlaces places, (string Role, string StandIn)? standIn = null, bool isInScene = false)
    {
        (_action, _names, _levels, _everybody, _standIn) = (action, names, levels, everybody, standIn);
        if (action.Command is { } name)
        {
            Dictionary<string, JsonElement> arguments = new(action.Arguments, StringComparer.Ordinal);
            if (action.To is { } to)
            {
                arguments.Add("to", JsonSerializer.SerializeToElement(to));
            }
            _ = commands.TryRead(name, arguments, places, standIn, isInScene, out PreparedCommand? command, out string? problem);
            (Command, Problem) = (command, problem);
        }
    }

    /// <summary>The command, ready to be given, or null if the action has none or it has a <see cref="Problem"/>.</summary>
    public PreparedCommand? Command { get; }

    /// <summary>Why its command cannot be given.</summary>
    public string? Problem { get; }

    /// <summary>The same action with a point of the world for its command that was found before, in place of what content has written.</summary>
    /// <param name="parameter">The name of the parameter.</param>
    /// <param name="point">The point.</param>
    public PlannedAction WithPoint(string parameter, Vector3 point) => new(this, Command?.With(parameter, point));

    /// <summary>The same action without some of those for whom its command does the same, see <see cref="PreparedCommand.Several"/>.</summary>
    /// <param name="isMissing">Says it for a name.</param>
    public PlannedAction Without(Func<string, bool> isMissing)
    {
        ArgumentNullException.ThrowIfNull(isMissing);
        return new(this, Command?.Without(isMissing));
    }

    /// <summary>The roles without which it is left out.</summary>
    public IReadOnlyList<string> Roles => _roles ??=
    [
        .. ConditionRoles
            .Concat(Command?.Roles ?? [])
            .Concat(_action.Sets?.Select(static change => change.Fact.Role).OfType<string>() ?? [])
            .Concat(_action.Attach is not null && _action.To is { } to && _names.Roles.Contains(to) ? [to] : Array.Empty<string>()),
    ];

    private string[] ConditionRoles => _conditionRoles ??=
        [
            .. _action.When is { } when ? (_standIn is { } one ? _names.RolesIn(when, one.Role, one.StandIn) : _names.RolesIn(when)) : Enumerable.Empty<string>(),
            .. _action.Chance is { } chance ? (_standIn is { } other ? _names.RolesIn(chance, other.Role, other.StandIn) : _names.RolesIn(chance)) : Enumerable.Empty<string>(),
        ];

    /// <summary>Finds what is wrong with it, apart from its roles.</summary>
    public string? FindFault() =>
        new object?[] { _action.Command, _action.Attach, _action.Sets }.Count(static one => one is not null) != 1
            || (_action.Command is null && (_action.Arguments.Count > 0 || _action.Attach is null != _action.To is null))
            || _action.Sets is { Count: 0 }
            ? "An action has one of 'command' with its arguments, 'attach' and 'to', and 'sets'."
            : Problem is not null ? Problem
            : _action.Chance is { IsConstant: true } chance && chance.Evaluate(null) is not (>= 0 and <= 1) ? "'chance' is from 0 to 1."
            : _action.Attach is not null && _action.To != _everybody && !_names.Roles.Contains(_action.To!) && FindThing() is null && !IsOtherName()
                ? $"'{_action.To}' is not a role or a thing of a level, so nobody gets the rule."
            : null;

    /// <summary>Whether its condition holds.</summary>
    public bool Applies(FactScope scope) => HasAll(scope, ConditionRoles) && _action.When?.Holds(scope) != false;

    /// <summary>Whether it reads anything that another action may have changed, so that it has to be done in a call of its own.</summary>
    /// <param name="isFirst">Whether nothing was done for the same one before it.</param>
    /// <param name="each">The role of whom the list is done for, one after the other.</param>
    internal bool ReadsWhatOthersChange(bool isFirst, string each)
    {
        if (!isFirst && Command is not null)
        {
            return true;
        }
        IEnumerable<Formula> formulas = Command?.Formulas ?? [];
        return (_action.When is { } when && Reads(when.Variables, when.Functions))
            || (_action.Chance is { } chance ? formulas.Append(chance) : formulas).Any(formula => Reads(formula.Variables, formula.Functions));

        bool Reads(IReadOnlyList<int> variables, IReadOnlyList<int> functions) =>
            functions.Count > 0 || variables.Any(variable => !isFirst || _names.RoleOf(_names.Variables[variable].Name) != each);
    }

    private static bool HasAll(FactScope scope, IReadOnlyList<string> roles)
    {
        for (int index = 0; index < roles.Count; index++)
        {
            if (!scope.Has(roles[index]))
            {
                return false;
            }
        }
        return true;
    }

    /// <summary>Does it, and returns whether there was anything to do. The giver follows the last thing that it asks for.</summary>
    /// <param name="rule">The rule that does it.</param>
    /// <param name="scope">Who has which role.</param>
    /// <param name="source">Who causes it, or the default for nobody.</param>
    /// <param name="giver">What follows.</param>
    /// <param name="secondsToEffect">As <see cref="CommandCall.SecondsToEffect"/>.</param>
    public bool Start(RuleContext rule, FactScope scope, EntityId source, IActionGiver giver, float? secondsToEffect = null) =>
        Start(rule, scope, source, giver, secondsToEffect is null ? null : new CommandSetting { SecondsToEffect = secondsToEffect });

    /// <param name="rule">The rule that does it.</param>
    /// <param name="scope">Who has which role.</param>
    /// <param name="source">Who causes it, or the default for nobody.</param>
    /// <param name="giver">What follows.</param>
    /// <param name="setting">What its command gets beside its roles, or null.</param>
    /// <param name="user">Who uses the ability that does it, or the default. What they attach to themselves is from them, which the rule that does it cannot know.</param>
    /// <param name="ability">The ability that does it, or the default for none.</param>
    /// <param name="maker">Whose deed it is instead of that of the user, or null.</param>
    internal bool Start(RuleContext rule, FactScope scope, EntityId source, IActionGiver giver, CommandSetting? setting, EntityId user = default, DefinitionId ability = default, EntityId? maker = null)
    {
        if (!Applies(scope) || !_action.Draw(rule, scope))
        {
            return false;
        }
        if (Command is not null)
        {
            if (!Command.CanStart(scope, setting))
            {
                return false;
            }
            if (!Command.TryMakeCall(scope, setting, out CommandCall? call, out string? problem))
            {
                rule.ReportError($"The command '{_action.Command}' is left out, since {problem}.");
                return false;
            }
            Command.Start(rule, call, giver);
            return true;
        }
        if (_action.Sets is null && !HasAll(scope, Roles))
        {
            return false;
        }
        if (_action.Attach is { } parameters)
        {
            if (FindWhoGets(rule, scope) is not { } who)
            {
                return false;
            }
            giver.Follow(rule.Attach(new Attach(who, parameters) { Source = maker ?? (user != default && who == user ? user : null), Ability = ability }, out _));
            return true;
        }
        if (_action.Sets is { } sets)
        {
            int last = -1;
            for (int index = 0; index < sets.Count; index++)
            {
                if (sets[index].Fact.Role is not { } role || scope.Has(role))
                {
                    last = index;
                }
            }
            for (int index = 0; index <= last; index++)
            {
                if (sets[index].Fact.Role is { } role && !scope.Has(role))
                {
                    continue;
                }
                Request<FactSet> request = rule.SetFact(sets[index].For(scope, source));
                if (index == last)
                {
                    giver.Follow(request);
                }
                else
                {
                    request.IfRefused(giver.Report);
                }
            }
            return last >= 0;
        }
        giver.Report(rule, new Refusal(Problem ?? "it cannot be done") { IsMistake = true });
        return false;
    }

    /// <summary>Finds who gets the rule that it attaches. A thing of a level that the regions have not made, or have removed, is made for it.</summary>
    /// <param name="rule">The rule that does it.</param>
    /// <param name="scope">Who has which role.</param>
    public EntityId? FindWhoGets(RuleContext rule, FactScope scope) =>
        scope.Has(_action.To!) ? scope.World.Exists(scope[_action.To!]) ? scope[_action.To!] : null
            : FindThing() is { } thing && WorldRegions.TryFindOrMake(rule, thing.Id, out EntityId found) ? found
            : null;

    private bool IsOtherName() => DefinitionId.TryCreate(_action.To, out DefinitionId id) && _levels?.OtherNames.Contains(id) == true;

    private PlacedThing? FindThing() => DefinitionId.TryCreate(_action.To, out DefinitionId id) ? _levels?.Find(id) : null;
}
