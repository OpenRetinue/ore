// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Collections.ObjectModel;
using System.Diagnostics.CodeAnalysis;
using Ore.Content;
using Ore.Content.Formulas;
using Ore.Simulation.Facts;
using Ore.Simulation.Regions;
using Ore.Simulation.Rules;

namespace Ore.Simulation.Commands;

/// <summary>A command of content that was read and found right, ready to be given.</summary>
public sealed class PreparedCommand
{
    private readonly StartCommand _start;
    private readonly Dictionary<string, object> _arguments;
    private readonly FactNames _names;
    private readonly (string Role, string StandIn)? _standIn;

    private readonly PersonName[] _people;
    private readonly (string Name, IReadOnlyList<PersonName> People, bool AreTogether)? _several;
    private readonly (string Name, FormulaArgument Argument, string[] Roles)[] _formulas;
    private readonly (string Name, PlaceName Place)[] _places;
    private readonly (string Name, WrittenPlace Place)[] _foundFromPeople;

    internal PreparedCommand(StartCommand start, Dictionary<string, object> arguments, float? limit, FactNames names, (string Role, string StandIn)? standIn)
    {
        (_start, _arguments, Limit, _names, _standIn) = (start, arguments, limit, names, standIn);
        _formulas = [.. arguments.Where(static one => one.Value is FormulaArgument)
            .Select(one => (one.Key, (FormulaArgument)one.Value, RolesIn(((FormulaArgument)one.Value).Formula).ToArray()))];
        _places = [.. arguments.Where(static one => one.Value is PlaceName).Select(static one => (one.Key, (PlaceName)one.Value))];
        Dictionary<string, WrittenPlace>? written = null;
        List<PersonName> people = [];
        foreach ((string name, object value) in arguments)
        {
            if (value is PersonName person)
            {
                people.Add(person);
            }
            else if (value is WrittenPlace place)
            {
                (written ??= new(StringComparer.Ordinal)).Add(name, place);
                people.AddRange(place.Moment is not null ? [] : place.Names.Select(one => (names.Roles.Contains(one) ? new PersonName(one, default) : new(null, new(one))) with { IsPresent = true }));
            }
            else if (value is PersonNames several)
            {
                _several = (name, several.People, several.AreTogether);
            }
        }
        Places = written ?? (IReadOnlyDictionary<string, WrittenPlace>)ReadOnlyDictionary<string, WrittenPlace>.Empty;
        _foundFromPeople = written is null ? [] : [.. written.Where(static one => one.Value.Form is PlaceForms.Before or PlaceForms.Between).Select(static one => (one.Key, one.Value))];
        _people = [.. people];
        Several = (_several?.People ?? []).Select(static person => person.Name).ToArray();
        Names = _people.Select(person => person.Name).Concat(Several).ToArray();
        Actors = _people.Concat(_several?.People ?? []).Where(person => person.TakesOrder).Select(person => person.Name).ToArray();
        Leaving = _people.Where(person => person.Leaves).Select(person => person.Name).ToArray();
        Roles = _people.Concat(_several?.People ?? []).Select(person => person.Role).OfType<string>().Concat(_formulas.SelectMany(static formula => formula.Roles)).Distinct().ToArray();

        IReadOnlySet<string> RolesIn(Formula formula) => standIn is { } one ? names.RolesIn(formula, one.Role, one.StandIn) : names.RolesIn(formula);
    }

    /// <summary>After how many seconds whoever waits for it gives up, unless content says otherwise, or null for never. A talk does not
    /// give up.</summary>
    public float? Limit { get; }

    /// <summary>Everybody whom it names, by their role or the name of a thing.</summary>
    public IReadOnlyList<string> Names { get; }

    /// <summary>Those of <see cref="Names"/> for whom it does the same, so that it can do without some of them, see <see cref="CommandParameter.Several"/>.</summary>
    public IReadOnlyList<string> Several { get; }

    /// <summary>Those of <see cref="Names"/> who take an order.</summary>
    public IReadOnlyList<string> Actors { get; }

    /// <summary>Those of <see cref="Names"/> whom it takes out of the world.</summary>
    public IReadOnlyList<string> Leaving { get; }

    /// <summary>The places that content has written for it, by the names of their parameters.</summary>
    public IReadOnlyDictionary<string, WrittenPlace> Places { get; }

    /// <summary>The same command with something else in place of an argument.</summary>
    internal PreparedCommand With(string parameter, object argument) =>
        new(_start, new(_arguments, StringComparer.Ordinal) { [parameter] = argument }, Limit, _names, _standIn) { OnlyShows = OnlyShows, KeepsNothing = KeepsNothing, EffectTime = EffectTime };

    /// <summary>The same command without some of <see cref="Several"/>.</summary>
    internal PreparedCommand Without(Func<string, bool> isMissing) =>
        _several is { } several ? With(several.Name, new PersonNames([.. several.People.Where(person => !isMissing(person.Name))]) { AreTogether = several.AreTogether }) : this;

    /// <summary>Whether it can do what it does with one of <see cref="Names"/> if that is a prop of a scene, or if it is none, see <see cref="CommandParameter.Prop"/>.</summary>
    /// <param name="name">The role or the name of a thing.</param>
    /// <param name="isProp">Whether it is a prop.</param>
    public bool TakesAs(string name, bool isProp) =>
        _people.Concat(_several?.People ?? []).Where(person => person.Name == name).All(person => person.Props != (isProp ? PropUse.None : PropUse.Only));

    /// <summary>Whether it only shows or plays something and changes nothing.</summary>
    internal bool OnlyShows { get; init; }

    /// <summary>Whether it is a command of ORE that keeps nothing of its scope once it is started, as <see cref="GameCommands.MarkAsKeepingNothing"/> says.</summary>
    internal bool KeepsNothing { get; init; }

    internal EffectTime? EffectTime { get; init; }

    /// <summary>The least seconds that are certain from the command to the moment when it counts, or null if it never counts later than it is given, see
    /// <see cref="GameCommands.AddEffectTime"/>.</summary>
    public float? LeastSecondsToEffect => EffectTime?.GetLeast(_arguments);

    /// <summary>Finds how many seconds from now it would count if it were given now, or infinity if that cannot be said yet.</summary>
    /// <param name="scope">Who has which role.</param>
    /// <param name="seconds">The seconds.</param>
    /// <returns>Whether it can be given and says so.</returns>
    public bool TryGetSecondsToEffect(FactScope scope, out float seconds)
    {
        seconds = 0;
        if (EffectTime is not { } time || !CanStart(scope) || !TryMakeCall(scope, null, out CommandCall? call, out _))
        {
            return false;
        }
        seconds = time.GetSeconds(call);
        return !float.IsNaN(seconds);
    }

    /// <summary>The ids of one kind that the functions in its formulas ask about.</summary>
    public IEnumerable<DefinitionId> ArgumentsOf<T>()
        where T : class, IDefinition => _formulas.SelectMany(static one => one.Argument.Formula.ArgumentsOf<T>());

    internal bool HasFormulas => _formulas.Length > 0;

    internal IEnumerable<Formula> Formulas => _formulas.Select(static one => one.Argument.Formula);

    /// <summary>The first of its formulas that reads a role, with the name of its parameter, or null.</summary>
    public (string Parameter, Formula Formula)? FindReader(string role)
    {
        foreach ((string name, FormulaArgument argument, string[] roles) in _formulas)
        {
            if (roles.Contains(role))
            {
                return (name, argument.Formula);
            }
        }
        return null;
    }

    /// <summary>The roles that it names or that its formulas read, so that content which fills only some of them can refuse the others.</summary>
    public IReadOnlyList<string> Roles { get; }

    /// <summary>Whether everybody and everything that it names is there, of several at least one, and everybody whom its formulas read. A thing of a level that the regions
    /// have not made, or have removed, counts as there, since they make it when the command is given, unless that only shows something.</summary>
    public bool CanStart(FactScope scope) => CanStart(scope, null);

    internal bool CanStart(FactScope scope, CommandSetting? setting)
    {
        ArgumentNullException.ThrowIfNull(scope);
        foreach ((string name, _, string[] roles) in _formulas)
        {
            if (setting?.Kept?.ContainsKey(name) != true && !AreThere(roles, scope))
            {
                return false;
            }
        }
        foreach (PersonName person in _people)
        {
            if (!person.IsThere(scope, orCanBeMade: !OnlyShows))
            {
                return false;
            }
        }
        if (_several is not { } several)
        {
            return true;
        }
        for (int index = 0; index < several.People.Count; index++)
        {
            if (several.People[index].IsThere(scope, orCanBeMade: !OnlyShows))
            {
                return true;
            }
        }
        return false;
    }

    private static bool AreThere(string[] roles, FactScope scope)
    {
        foreach (string role in roles)
        {
            if (!scope.IsThere(role))
            {
                return false;
            }
        }
        return true;
    }

    /// <summary>Gives the command.</summary>
    /// <param name="rule">The rule that gives it.</param>
    /// <param name="scope">Who has which role.</param>
    /// <param name="giver">What follows.</param>
    /// <exception cref="InvalidOperationException">Nobody has a role that it names, or a formula gives no finite number.</exception>
    public void Start(RuleContext rule, FactScope scope, ICommandGiver giver)
    {
        ArgumentNullException.ThrowIfNull(scope);
        ArgumentNullException.ThrowIfNull(giver);
        Start(rule, TryMakeCall(scope, null, out CommandCall? call, out string? problem) ? call : throw new InvalidOperationException(problem), giver);
    }

    internal void Start(RuleContext rule, CommandCall call, ICommandGiver giver)
    {
        foreach (PersonName person in _people)
        {
            Make(rule, person);
        }
        if (_several is not { } several)
        {
            _start(rule, call, giver);
            return;
        }
        if (several is { People: [PersonName only], AreTogether: false })
        {
            Make(rule, only);
            _start(rule, call.ForOne(several.Name, only), giver);
            return;
        }
        List<PersonName> there = [];
        foreach (PersonName person in several.People)
        {
            if (call.IsThere(person, orCanBeMade: !OnlyShows))
            {
                Make(rule, person);
                there.Add(person);
            }
            else if (call.HasRoleOf(person))
            {
                giver.ReportOne(rule, new Refusal("'{Subject}' is not there") { Kind = Refusal.Gone.Kind, Subject = person.Name });
            }
        }
        if (several.AreTogether)
        {
            _start(rule, call.ForAll(several.Name, there), giver);
            return;
        }
        for (int index = 0; index < there.Count; index++)
        {
            _start(rule, call.ForOne(several.Name, there[index]), new OneOfSeveral(giver, there[index].Name, isLast: index == there.Count - 1));
        }
    }

    private void Make(RuleContext rule, PersonName person)
    {
        if (person is { Role: null, IsPresent: false } && !OnlyShows && !(person.AwaitedIf is { } flag && _arguments.TryGetValue(flag, out object? isSet) && isSet is true))
        {
            WorldRegions.TryFindOrMake(rule, person.Thing, out _);
        }
    }

    /// <summary>Works out its formulas and places, unless a formula gives no finite number.</summary>
    internal bool TryMakeCall(
        FactScope scope, CommandSetting? setting, [NotNullWhen(true)] out CommandCall? call, [NotNullWhen(false)] out string? problem)
    {
        (call, problem) = (null, null);
        Dictionary<string, object> arguments = _formulas.Length + _places.Length + _foundFromPeople.Length == 0 ? _arguments : new(_arguments, StringComparer.Ordinal);
        foreach ((string name, FormulaArgument argument, _) in _formulas)
        {
            if ((setting?.Kept?.TryGetValue(name, out float? kept) == true ? kept : argument.Evaluate(scope)) is not { } number)
            {
                problem = $"its '{name}', which is '{argument.Formula}', gives no finite number";
                return false;
            }
            arguments[name] = number;
        }
        foreach ((string name, PlaceName place) in _places)
        {
            arguments[name] = place.Name == PlaceName.Middle ? setting!.Middle!.Value : setting!.Point;
        }
        foreach ((string name, WrittenPlace place) in _foundFromPeople)
        {
            arguments[name] = place.Find(scope)?.Point ?? throw new InvalidOperationException($"Somebody from whom '{name}' is found is not there.");
        }
        call = new CommandCall(scope, arguments, setting ?? CommandSetting.None);
        return true;
    }

    /// <summary>Works out its formulas for later, but for those that read a role that is known only then.</summary>
    internal Dictionary<string, float?> KeepNumbers(FactScope scope, Func<string, bool> isUnknown)
    {
        Dictionary<string, float?> kept = new(StringComparer.Ordinal);
        foreach ((string name, FormulaArgument argument, string[] roles) in _formulas)
        {
            if (!roles.Any(isUnknown))
            {
                kept.Add(name, argument.Evaluate(scope));
            }
        }
        return kept;
    }
}
