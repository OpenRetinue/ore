// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using Ore.Content;
using Ore.Content.Formulas;
using Ore.Simulation.Facts;
using Ore.Simulation.Items;
using Ore.Simulation.Movement;
using Ore.Simulation.Rules;

namespace Ore.Simulation.Commands;

/// <summary>The commands that content can give, such as the texts of talks. What follows from the answer is up to the
/// <see cref="ICommandGiver"/>.</summary>
/// <param name="names">The names that the content uses, for the roles.</param>
public sealed class GameCommands(FactNames names)
{
    private readonly FactNames _names = names ?? throw new ArgumentNullException(nameof(names));
    private readonly Dictionary<string, Command> _commands = new(StringComparer.Ordinal);
    private readonly List<(string Command, IReadOnlyList<CommandParameter> Parameters, Func<CommandCall, bool> IsProp, StartCommand Start)> _forProps = [];

    // Several threads read commands at once while the content is checked, so neither has an order.
    private readonly ConcurrentDictionary<(string Command, CommandParameter Parameter, string Argument), bool> _unchecked = [];
    private readonly ConcurrentQueue<Formula> _unresolved = [];
    private ContentCatalog? _content;
    private bool _isClosed;
    private bool _isLoaded;

    /// <summary>Whether a level has something with a name, so that commands can name it. Without it they can name only roles.</summary>
    internal Func<DefinitionId, bool>? IsThing { get; set; }

    /// <summary>Adds a command that asks for an operation.</summary>
    /// <param name="name">The name.</param>
    /// <param name="parameters">What it is given.</param>
    /// <param name="operation">The operation.</param>
    /// <param name="getRequest">Makes the request.</param>
    /// <param name="onlyShows">Whether it only shows or plays something, such as a picture or a sound. It is no use of an item then.</param>
    /// <param name="findFault">Finds what is wrong with arguments that are each right by themselves, such as two that exclude each other, or gives null. It gets those that content
    /// has written, by their names. Several threads ask it at once while content is checked.</param>
    /// <exception cref="ArgumentException">There is such a command already.</exception>
    public void Add<TRequest, TOutcome>(
        string name, IReadOnlyList<CommandParameter> parameters, Operation<TRequest, TOutcome> operation, Func<CommandCall, TRequest> getRequest, bool onlyShows = false,
        Func<IReadOnlyDictionary<string, object>, string?>? findFault = null)
        where TRequest : struct
        where TOutcome : struct
    {
        ArgumentNullException.ThrowIfNull(operation);
        ArgumentNullException.ThrowIfNull(getRequest);
        Add(name, parameters, (rule, call, giver) => giver.Follow(rule.Request(operation, getRequest(call))), findFault: findFault, onlyShows: onlyShows);
    }

    /// <summary>Adds a command that puts bodies somewhere, such as one that takes somebody to another place at once.</summary>
    /// <exception cref="ArgumentException">There is such a command already.</exception>
    public void Add(string name, IReadOnlyList<CommandParameter> parameters, Func<CommandCall, PutBodies> getRequest)
    {
        ArgumentNullException.ThrowIfNull(getRequest);
        Add(name, parameters, (rule, call, giver) =>
        {
            PutBodies request = getRequest(call);
            giver.Follow(rule.PutBodies(request.Placements, request.Within));
        });
    }

    /// <summary>Adds a command that attaches a rule.</summary>
    /// <param name="name">The name.</param>
    /// <param name="parameters">What it is given.</param>
    /// <param name="getRule">Makes the rule.</param>
    /// <param name="waits">Whether a talk goes on only when the rule has finished, such as a shop, and takes it along if it ends. Otherwise it
    /// goes on at once, and the rule stays.</param>
    /// <param name="limit">After how many seconds a scene that waits gives up, unless it says otherwise, or infinity.</param>
    /// <param name="findFault">Finds what is wrong with arguments that are each right by themselves, such as two that exclude each other, or gives null. It gets those that content
    /// has written, by their names. Several threads ask it at once while content is checked.</param>
    /// <exception cref="ArgumentException">There is such a command already.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The limit is not above 0.</exception>
    public void Add(string name, IReadOnlyList<CommandParameter> parameters, Func<CommandCall, Attach> getRule, bool waits, float limit = 30,
        Func<IReadOnlyDictionary<string, object>, string?>? findFault = null)
    {
        ArgumentNullException.ThrowIfNull(getRule);
        ArgumentNullException.ThrowIfNull(parameters);
        if (waits && parameters.Any(static parameter => parameter.IsSeveral))
        {
            throw new ArgumentException($"'{name}' waits for one rule, and so it is not for several.", nameof(parameters));
        }
        if (!(limit > 0))
        {
            throw new ArgumentOutOfRangeException(nameof(limit), limit, "A limit is above 0.");
        }
        Add(name, parameters, (rule, call, giver) =>
        {
            if (waits)
            {
                giver.FollowRule(rule, getRule(call));
            }
            else
            {
                giver.Follow(rule.Attach(getRule(call), out _));
            }
        }, waits && float.IsFinite(limit) ? limit : null, findFault);
    }

    /// <summary>Why a command cannot work, or null, to check content when it is loaded.</summary>
    /// <param name="name">The name.</param>
    /// <param name="arguments">What it is given, with null for what is known only later.</param>
    public string? Check(string name, IReadOnlyList<string?> arguments) => TryRead(name, arguments, out _, out string? problem) ? null : problem;

    /// <summary>Reads a command, unless something is wrong with it.</summary>
    /// <param name="name">The name.</param>
    /// <param name="arguments">What it is given, in the order of its parameters.</param>
    /// <param name="command">The command.</param>
    /// <param name="problem">What is wrong.</param>
    public bool TryRead(
        string name,
        IReadOnlyList<string?> arguments,
        [NotNullWhen(true)] out PreparedCommand? command,
        [NotNullWhen(false)] out string? problem)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        (command, problem) = (null, null);
        if (!_commands.TryGetValue(name, out Command? found))
        {
            problem = NoCommand(name);
            return false;
        }
        int least = found.Parameters.Count(static parameter => !parameter.IsOptional);
        if (arguments.Count < least || arguments.Count > found.Parameters.Count)
        {
            problem = $"'{name}' needs {(least == found.Parameters.Count ? "" : $"{least} to ")}{found.Parameters.Count} arguments and has {arguments.Count}.";
            return false;
        }
        if (found.IsForScenes)
        {
            problem = OnlyInScenes(name);
            return false;
        }
        return TryRead(name, found, arguments, CommandPlaces.None, null, out command, out problem);
    }

    private bool TryRead(
        string name,
        Command found,
        IReadOnlyList<string?> arguments,
        CommandPlaces places,
        (string Role, string StandIn)? standIn,
        [NotNullWhen(true)] out PreparedCommand? command,
        [NotNullWhen(false)] out string? problem)
    {
        (command, problem) = (null, null);
        Dictionary<string, object> read = new(StringComparer.Ordinal);
        for (int index = 0; index < arguments.Count; index++)
        {
            CommandParameter parameter = found.Parameters[index];
            if (arguments[index] is not { } argument)
            {
                continue;
            }
            object? value;
            try
            {
                value = parameter.Parse(argument, this);
            }
            catch (FormatException error)
            {
                problem = $"{NameUnknown(name, parameter, argument)} {error.Message}";
                return false;
            }
            if (value is null)
            {
                problem = NameUnknown(name, parameter, argument);
                return false;
            }
            PlaceName? place = value as PlaceName
                ?? (value is FormulaArgument { Formula: { } formula } && formula.AsksAbout<RoleOrThing>(PlaceName.Point) ? new PlaceName(PlaceName.Point) : null);
            if (place?.FindFault(places) is { } fault)
            {
                problem = fault;
                return false;
            }
            if (value is WrittenPlace { Moment: not null } && places != CommandPlaces.Moment)
            {
                problem = "'when' is for the entries of a timeline.";
                return false;
            }
            if (parameter.IsKnown is not null && !_isLoaded)
            {
                _unchecked.TryAdd((name, parameter, argument), true);
            }
            else if (parameter.IsKnown?.Invoke(argument) == false)
            {
                problem = NameUnknown(name, parameter, argument);
                return false;
            }
            read.Add(parameter.Name, value);
        }
        if (found.FindFault?.Invoke(read) is { } wrong)
        {
            problem = wrong;
            return false;
        }
        command = new PreparedCommand(found.Start, read, found.Limit, _names, standIn) { OnlyShows = found.OnlyShows, KeepsNothing = found.KeepsNothing, EffectTime = found.EffectTime };
        return true;
    }

    /// <summary>Reads a command whose arguments have names, unless something is wrong with it.</summary>
    /// <param name="name">The name.</param>
    /// <param name="arguments">What it is given, by the names of its parameters.</param>
    /// <param name="command">The command.</param>
    /// <param name="problem">What is wrong.</param>
    public bool TryRead(
        string name,
        IReadOnlyDictionary<string, JsonElement> arguments,
        [NotNullWhen(true)] out PreparedCommand? command,
        [NotNullWhen(false)] out string? problem) => TryRead(name, arguments, CommandPlaces.None, null, isInScene: false, out command, out problem);

    internal bool TryRead(
        string name,
        IReadOnlyDictionary<string, JsonElement> arguments,
        CommandPlaces places,
        (string Role, string StandIn)? standIn,
        bool isInScene,
        [NotNullWhen(true)] out PreparedCommand? command,
        [NotNullWhen(false)] out string? problem)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        (command, problem) = (null, null);
        if (!_commands.TryGetValue(name, out Command? found))
        {
            problem = NoCommand(name);
            return false;
        }
        if (found.FindOverload(arguments.Keys) is ({ } overload, { } written))
        {
            if (overload.IsForScenes && !isInScene)
            {
                problem = $"'{written}' of '{name}' is only for the steps of a scene.";
                return false;
            }
            found = overload;
        }
        if (found.IsForScenes && !isInScene)
        {
            problem = OnlyInScenes(name);
            return false;
        }
        IReadOnlyList<CommandParameter> parameters = found.Parameters;
        if (parameters.FirstOrDefault(parameter => !parameter.IsOptional && !arguments.ContainsKey(parameter.Name)) is { } missing)
        {
            problem = $"'{name}' needs '{missing.Name}'.";
            return false;
        }
        if (arguments.Keys.FirstOrDefault(key => parameters.All(parameter => parameter.Name != key)) is { } unknown)
        {
            problem = $"'{name}' has no '{unknown}'.";
            return false;
        }
        return TryRead(name, found, [.. parameters.Select(parameter => arguments.TryGetValue(parameter.Name, out JsonElement argument) ? argument.ToString() : null)], places, standIn, out command, out problem);
    }

    private static string NoCommand(string name) => $"There is no command '{name}'.";

    private static string OnlyInScenes(string name) => $"'{name}' is only for the steps of a scene.";

    /// <summary>Lets nobody add a command any more, since the content was checked with those that there are.</summary>
    internal void Close()
    {
        JoinThoseForProps();
        _isClosed = true;
    }

    /// <summary>All content is loaded. Finds the names that nothing knows, which could not be checked before.</summary>
    internal IEnumerable<string> FindUnknown()
    {
        _isLoaded = true;
        return [.. _unchecked.Keys.Where(one => !one.Parameter.IsKnown!(one.Argument)).Select(one => NameUnknown(one.Command, one.Parameter, one.Argument)).Order(StringComparer.Ordinal)];
    }

    /// <exception cref="FormatException">It is none.</exception>
    internal Formula ReadFormula(string text)
    {
        Formula formula = _names.Read(text);
        if (_content is null)
        {
            _unresolved.Enqueue(formula);
            return formula;
        }
        List<ContentProblem> problems = [];
        _content.Resolve(formula, "commands", problems);
        return problems.Count == 0 ? formula : throw new FormatException(problems[0].Message);
    }

    /// <summary>Finds the definitions that formulas of commands name, now that all content is loaded.</summary>
    internal IReadOnlyList<ContentProblem> ResolveFormulas(ContentCatalog content)
    {
        _content = content;
        List<ContentProblem> problems = [];
        foreach (Formula formula in _unresolved)
        {
            content.Resolve(formula, "commands", problems);
        }
        _unresolved.Clear();
        return [.. problems.Distinct().OrderBy(static one => one.Message, StringComparer.Ordinal).ThenBy(static one => one.JsonPath, StringComparer.Ordinal)];
    }

    private static string NameUnknown(string command, CommandParameter parameter, string argument) =>
        $"'{argument}' is not {parameter.Kind}, which '{command}' needs for '{parameter.Name}'.";

    internal PersonName? FindPerson(string text) => _names.Roles.Contains(text) ? new PersonName(text, default)
        : DefinitionId.TryCreate(text, out DefinitionId id) && IsThing?.Invoke(id) is true ? new PersonName(null, id)
        : null;

    /// <summary>Adds a command that decides itself what it asks for, and may refuse.</summary>
    /// <param name="name">The name.</param>
    /// <param name="parameters">What it is given.</param>
    /// <param name="start">Does it.</param>
    /// <param name="limit">After how many seconds a scene that waits for a rule gives up, unless it says otherwise, or null for never.</param>
    /// <param name="findFault">Finds what is wrong with arguments that are each right by themselves, by their names. Several threads ask it at once while content is checked.</param>
    /// <param name="onlyShows">Whether it only shows or plays something, such as a picture or a sound. It is no use of an item then.</param>
    /// <exception cref="ArgumentException">There is such a command already.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The limit is not above 0.</exception>
    public void Add(
        string name, IReadOnlyList<CommandParameter> parameters, StartCommand start, float? limit = null, Func<IReadOnlyDictionary<string, object>, string?>? findFault = null, bool onlyShows = false)
    {
        ArgumentException.ThrowIfNullOrEmpty(name);
        ArgumentNullException.ThrowIfNull(parameters);
        ArgumentNullException.ThrowIfNull(start);
        if (!(limit is null or > 0))
        {
            throw new ArgumentOutOfRangeException(nameof(limit), limit, "A limit is above 0.");
        }
        if (_isClosed)
        {
            throw new InvalidOperationException("The game is already built.");
        }
        if (parameters.SkipWhile(static parameter => !parameter.IsOptional).Any(static parameter => !parameter.IsOptional))
        {
            throw new ArgumentException($"In '{name}', what can be left out comes last.", nameof(parameters));
        }
        if (parameters.Count(static parameter => parameter.IsSeveral) > 1)
        {
            throw new ArgumentException($"In '{name}', one parameter at most is for several.", nameof(parameters));
        }
        if (!_commands.TryAdd(name, new Command([.. parameters], start, limit, findFault, onlyShows)))
        {
            throw new ArgumentException($"There is a command '{name}' already.", nameof(name));
        }
    }

    /// <summary>Says when a command counts that was added before, such as when a blow lands or a jump ends, so that content can say when that has to be and not when the command is given.</summary>
    /// <param name="command">The name of the command.</param>
    /// <param name="getLeast">Gives the least seconds from the command to that moment that are certain from what content has written, by the names of the parameters, or null if the command
    /// never counts later with that. What content wrote as a formula is no number there.</param>
    /// <param name="getSeconds">Gives how many seconds from now it would count if it were given now, or infinity as long as that cannot be said, such as before they are in reach.</param>
    /// <exception cref="ArgumentException">There is no such command, or that was said already.</exception>
    public void AddEffectTime(string command, Func<IReadOnlyDictionary<string, object>, float?> getLeast, Func<CommandCall, float> getSeconds)
    {
        ArgumentNullException.ThrowIfNull(getLeast);
        ArgumentNullException.ThrowIfNull(getSeconds);
        if (!_commands.TryGetValue(command, out Command? found) || found.EffectTime is not null)
        {
            throw new ArgumentException($"There is no command '{command}' that does not say yet when it counts.", nameof(command));
        }
        _commands[command] = found with { EffectTime = new(getLeast, getSeconds) };
    }

    /// <summary>Says that a command moves somebody that was added before, and where to. Whoever a timeline has moved with it stands there after a skip, and those who are given it together keep
    /// their places to each other.</summary>
    /// <param name="command">The name of the command.</param>
    /// <param name="who">The name of its parameter for whom it moves, see <see cref="CommandParameter.Actor"/> and <see cref="CommandParameter.Actors"/>.</param>
    /// <param name="to">The name of its parameter for where to, see <see cref="CommandParameter.Place"/>.</param>
    /// <param name="kind">How they get there.</param>
    /// <exception cref="ArgumentException">There is no such command, it lacks one of the parameters, or that was said already.</exception>
    public void AddMovement(string command, string who, string to, MovementKind kind)
    {
        Command found = FindToChange(command);
        string[] needed = kind == MovementKind.Walk ? [who, to, "seconds"] : [who, to];
        if (found.Movement is not null || needed.Any(name => found.Parameters.All(parameter => parameter.Name != name)))
        {
            throw new ArgumentException($"'{command}' says already where it moves somebody, or has not all of '{string.Join("', '", needed)}'.", nameof(command));
        }
        _commands[command] = found with { Movement = new(who, to, kind) };
    }

    /// <summary>Whom a command moves and where to, or null for one that moves nobody.</summary>
    /// <param name="command">The name of the command, or null for none.</param>
    public CommandMovement? FindMovement(string? command) => command is not null && _commands.TryGetValue(command, out Command? found) ? found.Movement : null;

    /// <summary>Adds another way to do a command that was added before, for content that gives it one of some more parameters, such as an ability that is used for show. A text of a talk,
    /// whose arguments have no names, never means it.</summary>
    /// <param name="command">The name of the command.</param>
    /// <param name="parameters">The further parameters. The call has those of the command too.</param>
    /// <param name="start">Does it.</param>
    /// <param name="limit">After how many seconds a scene that waits for a rule gives up, unless it says otherwise, or null for never.</param>
    /// <param name="findFault">Finds what is wrong with arguments that are each right by themselves, by their names. Several threads ask it at once while content is checked.</param>
    /// <param name="getLeast">As in <see cref="AddEffectTime"/>, which does not hold for it.</param>
    /// <param name="getSeconds">As in <see cref="AddEffectTime"/>. Both are given or none.</param>
    /// <param name="isForScenes">Whether only the steps of a scene can give it, see <see cref="KeepForScenes"/>.</param>
    /// <exception cref="ArgumentException">There is no such command, it has one of the parameters already, or none is given.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The limit is not above 0.</exception>
    public void AddOverload(
        string command, IReadOnlyList<CommandParameter> parameters, StartCommand start, float? limit = null, Func<IReadOnlyDictionary<string, object>, string?>? findFault = null,
        Func<IReadOnlyDictionary<string, object>, float?>? getLeast = null, Func<CommandCall, float>? getSeconds = null, bool isForScenes = false)
    {
        ArgumentNullException.ThrowIfNull(parameters);
        ArgumentNullException.ThrowIfNull(start);
        Command found = FindToChange(command);
        if (!(limit is null or > 0))
        {
            throw new ArgumentOutOfRangeException(nameof(limit), limit, "A limit is above 0.");
        }
        if (getLeast is null != getSeconds is null)
        {
            throw new ArgumentException("When it counts is said by both functions.", nameof(getSeconds));
        }
        if (parameters.Count == 0 || parameters.Any(static parameter => parameter.IsSeveral)
            || found.Overloads.SelectMany(static one => one.Parameters).Concat(found.Parameters).Any(one => parameters.Any(parameter => parameter.Name == one.Name)))
        {
            throw new ArgumentException($"An overload of '{command}' has parameters that no other has, and none for several.", nameof(parameters));
        }
        Command overload = new([.. found.Parameters, .. parameters], start, limit, findFault, OnlyShows: false)
        {
            IsForScenes = isForScenes,
            EffectTime = getLeast is null ? null : new(getLeast, getSeconds!),
        };
        _commands[command] = found with { Overloads = [.. found.Overloads, overload] };
    }

    /// <summary>Says that only the steps of a scene can give a command that was added before, such as one that decides what is otherwise up to the rules of the game. Anywhere else, also in
    /// what a scene does <c>afterwards</c>, it is a problem of the content.</summary>
    /// <param name="command">The name of the command.</param>
    /// <exception cref="ArgumentException">There is no such command.</exception>
    public void KeepForScenes(string command) => _commands[command] = FindToChange(command) with { IsForScenes = true };

    /// <summary>Has a command do something else with a prop of a scene, which it does not take otherwise. A game that has no such command gets it for props alone.</summary>
    /// <param name="command">The name of the command, which can also be added later.</param>
    /// <param name="parameters">What it is given. The first is the prop, by the name that the command has for whom it is about.</param>
    /// <param name="isProp">Says whether a call is about a prop.</param>
    /// <param name="start">Does it for a prop.</param>
    internal void AddForProps(string command, IReadOnlyList<CommandParameter> parameters, Func<CommandCall, bool> isProp, StartCommand start) =>
        _forProps.Add((command, parameters, isProp, start));

    private void JoinThoseForProps()
    {
        foreach ((string command, IReadOnlyList<CommandParameter> parameters, Func<CommandCall, bool> isProp, StartCommand start) in _forProps)
        {
            if (_commands.TryGetValue(command, out Command? found))
            {
                _commands[command] = found with
                {
                    Parameters =
                    [
                        .. found.Parameters.Select(one => one.Name == parameters[0].Name ? one.OrProp() : one),
                        .. parameters.Where(one => found.Parameters.All(other => other.Name != one.Name)),
                    ],
                    Start = (rule, call, giver) => (isProp(call) ? start : found.Start)(rule, call, giver),
                };
            }
            else
            {
                Add(command, parameters, start);
                KeepForScenes(command);
            }
        }
    }

    /// <summary>Whether the game has a command.</summary>
    /// <param name="command">Its name.</param>
    public bool Has(string command) => _commands.ContainsKey(command);

    private Command FindToChange(string command) => _isClosed ? throw new InvalidOperationException("The game is already built.")
        : _commands.TryGetValue(command, out Command? found) ? found
        : throw new ArgumentException($"There is no command '{command}'.", nameof(command));

    /// <summary>The name of the parameter for the one who takes the order of a command, or null if nobody or several do, see <see cref="CommandParameter.Actor"/>.</summary>
    /// <param name="command">The name of the command.</param>
    public string? FindActor(string command) =>
        _commands.TryGetValue(command, out Command? found) && found.Parameters.Where(static parameter => parameter.IsActor).ToArray() is [CommandParameter only] ? only.Name : null;

    /// <summary>Gives the arguments of a command with other names for those whom it names, such as for a scene that somebody else plays. A text that names nobody stays, also if it reads the same.</summary>
    /// <param name="command">The name of the command.</param>
    /// <param name="arguments">Its arguments, by the names of the parameters.</param>
    /// <param name="rename">Gives the new name of a role or a thing.</param>
    public Dictionary<string, JsonElement> Rename(string command, IReadOnlyDictionary<string, JsonElement> arguments, Func<string, string> rename)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        ArgumentNullException.ThrowIfNull(rename);
        CommandParameter[] parameters = _commands.TryGetValue(command, out Command? found) ? [.. found.Parameters, .. found.Overloads.SelectMany(static one => one.Parameters)] : [];
        return arguments.ToDictionary(
            static one => one.Key, one => parameters.Any(parameter => parameter.Name == one.Key && parameter.NamesSomebody) ? PersonNames.Rename(one.Value, rename) : one.Value, StringComparer.Ordinal);
    }

    /// <summary>Marks a command of ORE whose function has read all that it needs when it returns, and keeps neither the call nor its scope. What gives it can then rent the scope. A command
    /// of a game is never marked, since nobody here has read it.</summary>
    internal void MarkAsKeepingNothing(string name) => _commands[name] = _commands[name] with { KeepsNothing = true };

    private sealed record Command(IReadOnlyList<CommandParameter> Parameters, StartCommand Start, float? Limit, Func<IReadOnlyDictionary<string, object>, string?>? FindFault, bool OnlyShows)
    {
        public bool KeepsNothing { get; init; }

        public EffectTime? EffectTime { get; init; }

        public CommandMovement? Movement { get; init; }

        public bool IsForScenes { get; init; }

        // Those of the command itself come first in the parameters of each.
        public IReadOnlyList<Command> Overloads { get; init; } = [];

        public (Command? Overload, string? Written) FindOverload(IEnumerable<string> written)
        {
            foreach (Command overload in Overloads)
            {
                if (overload.Parameters.Skip(Parameters.Count).FirstOrDefault(parameter => written.Contains(parameter.Name)) is { } further)
                {
                    return (overload, further.Name);
                }
            }
            return default;
        }
    }
}

/// <summary>When a command counts, see <see cref="GameCommands.AddEffectTime"/>.</summary>
internal sealed record EffectTime(Func<IReadOnlyDictionary<string, object>, float?> GetLeast, Func<CommandCall, float> GetSeconds);
