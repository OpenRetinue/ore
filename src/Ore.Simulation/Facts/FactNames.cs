// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Collections.Frozen;
using System.Text.Json.Serialization;
using Ore.Content;
using Ore.Content.Formulas;
using Ore.Simulation.Commands;
using Ore.Simulation.State;

namespace Ore.Simulation.Facts;

/// <summary>Every name that the conditions of a game may use. It is filled while the game is set up, and closed when that is built.</summary>
public sealed class FactNames
{
    // The names of the engine that not every game has.
    private static readonly (string Name, bool IsOfActor, string Call)[] Optional =
    [
        ("bearing", false, "AddHarmBonuses"),
        ("behind", false, "AddHarmBonuses"),
        ("height", false, "AddHarmBonuses"),
        ("distance", false, "AddHarmBonuses"),
        ("life_share", true, "AddHarmBonuses"),
        ("is_down", true, "AddHarmBonuses"),
        ("seconds_since_down", true, "AddHarmBonuses"),
        ("life_coming", true, "AddLifeEffects"),
    ];

    private readonly List<FactDefinition> _facts = [];
    private readonly HashSet<string> _roles = new(StringComparer.Ordinal);
    private readonly List<GameName> _names = [];
    private readonly List<GameFunction> _functions = [];

    // Asked for each role of each scope that is made, so without going through the functions.
    private readonly HashSet<string> _needs = new(StringComparer.Ordinal);
    private readonly List<ActorName> _actorNames = [];
    private readonly List<ActorFunction> _actorFunctions = [];
    private Closed? _closed;

    // The names that are not facts, once they are asked for, until another is added.
    private HashSet<string>? _taken;

    // All names, once they are asked for. It grows with each that is added, since content asks before each, and a new role makes it anew.
    private HashSet<string>? _known;
    private HashSet<string>? _knownRoles;
    private string[]? _ownerAndRoles;
    private readonly HashSet<string> _namesOfActors = new(StringComparer.Ordinal);
    private Dictionary<string, IReadOnlySet<string>> _alone = [];
    private string?[] _rolesOfVariables = [];
    private string?[] _rolesOfFunctions = [];
    private string[][] _rolesReadBy = [];

    /// <summary>The role of whoever a name without a role is about, such as <c>strength</c>: the one who has the attribute or the rule, or who
    /// wears the item. Only a formula that has an owner can read such a name.</summary>
    public const string Owner = "owner";

    /// <summary>Gives facts from a record the names that they have today, if they come from content.</summary>
    internal Func<IReadOnlyList<FactEntry>, IReadOnlyList<FactEntry>>? BringBack { get; private set; }

    /// <summary>Names to be filled in, for <see cref="Setup.GameSetup"/>.</summary>
    internal FactNames()
    {
    }

    /// <param name="facts">The facts.</param>
    /// <param name="roles">Whose facts a condition can read, such as <c>speaker</c> in <c>speaker.mood</c>.</param>
    /// <param name="names">What conditions can read from the world.</param>
    /// <param name="functions">What conditions can ask about a definition.</param>
    /// <exception cref="ArgumentException">A name cannot be in a formula, or is there twice, also as a fact and as something of the game.
    /// </exception>
    public FactNames(
        IEnumerable<FactDefinition> facts,
        IEnumerable<string>? roles = null,
        IEnumerable<GameName>? names = null,
        IEnumerable<GameFunction>? functions = null)
    {
        ArgumentNullException.ThrowIfNull(facts);
        _roles.UnionWith(roles ?? []);
        _names.AddRange(names ?? []);
        _functions.AddRange(functions ?? []);
        Close(facts);
    }

    /// <summary>The roles whose facts and numbers a condition can read, such as <c>speaker</c> in <c>speaker.mood</c>.</summary>
    public IReadOnlySet<string> Roles => _roles;

    /// <summary>All names that have a value: the facts, those of actors once for each role, and what the game reads.</summary>
    public IReadOnlyList<FormulaVariable> Variables => All.Variables;

    /// <summary>What conditions can ask with an argument, such as <c>has_mark(beast)</c>, once for each role that can be asked.</summary>
    public IReadOnlyList<FormulaFunction> Functions => All.Functions;

    /// <summary>Whether a scope can hold somebody or something by this name.</summary>
    internal bool IsForScopes(string role) => role == Owner || _roles.Contains(role) || _needs.Contains(role);

    /// <summary>Whether a save at a waypoint leaves out any fact.</summary>
    internal bool AnyResetsOnLoad => _facts.Exists(static fact => fact.ResetsOnLoad);

    private Closed All => _closed ?? throw new InvalidOperationException("The names are known only once the game is built.");

    /// <summary>Declares a fact that code uses. One that only content uses is declared there.</summary>
    /// <returns>The same fact.</returns>
    /// <exception cref="ArgumentException">It is declared already.</exception>
    /// <exception cref="InvalidOperationException">The game is already built.</exception>
    public FactDefinition Add(FactDefinition fact)
    {
        ArgumentNullException.ThrowIfNull(fact);
        CheckThatOpen();
        if (_facts.Any(other => other.Id == fact.Id))
        {
            throw new ArgumentException($"The fact '{fact.Id}' is already declared.", nameof(fact));
        }
        _facts.Add(fact);
        _known?.UnionWith(NamesOf(fact).Select(static name => name.ToString()));
        return fact;
    }

    /// <summary>Lets facts from a record come back under the names that they have today, where the content lists their former ids.</summary>
    /// <param name="facts">The content that has the facts. It is asked when something is made from a record.</param>
    public void UseFormerIds(DefinitionCatalog<FactDefinition> facts)
    {
        ArgumentNullException.ThrowIfNull(facts);
        BringBack = entries => facts.WithCurrentIds(entries, static entry => new(entry.Name), static (entry, id) => entry with { Name = id.Value });
    }

    /// <summary>Adds somebody whose facts a condition can read, such as <c>speaker</c> in <c>speaker.mood</c>. Several parts of a game may
    /// add the same role.</summary>
    /// <exception cref="InvalidOperationException">The game is already built.</exception>
    public void AddRole(string role)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(role);
        CheckThatOpen();
        if (_roles.Add(role))
        {
            (_known, _knownRoles, _ownerAndRoles) = (null, null, null);
        }
    }

    /// <summary>Adds something that conditions can read from the world.</summary>
    /// <exception cref="InvalidOperationException">The game is already built.</exception>
    public void AddName(GameName name)
    {
        ArgumentNullException.ThrowIfNull(name);
        CheckThatOpen();
        _names.Add(name);
        _known?.Add(name.Name);
    }

    /// <summary>Adds something that conditions can ask about a definition.</summary>
    /// <exception cref="InvalidOperationException">The game is already built.</exception>
    public void AddFunction(GameFunction function)
    {
        ArgumentNullException.ThrowIfNull(function);
        CheckThatOpen();
        _functions.Add(function);
        _knownRoles = null;
    }

    /// <summary>Adds a number that formulas read of somebody: of their owner by the name alone, and of a role as in <c>target.name</c>. Nobody is told when it
    /// changes, so what is kept until something changes cannot read it.</summary>
    /// <param name="name">The name in a formula.</param>
    /// <param name="read">Reads it.</param>
    /// <exception cref="ArgumentException">The name is taken, or is no name.</exception>
    public void AddActorNumber(string name, Func<WorldView, EntityId, float> read)
    {
        ArgumentNullException.ThrowIfNull(read);
        AddName(new ActorName(name, FormulaType.Number, read) { IsSteady = false });
    }

    /// <summary>Adds a flag that conditions read of somebody, as <see cref="AddActorNumber"/> does a number, such as <c>not target.in_party</c>.</summary>
    /// <param name="name">The name in a condition.</param>
    /// <param name="read">Reads it.</param>
    /// <exception cref="ArgumentException">The name is taken, or is no name.</exception>
    public void AddActorFlag(string name, Func<WorldView, EntityId, bool> read)
    {
        ArgumentNullException.ThrowIfNull(read);
        AddName(new ActorName(name, FormulaType.Flag, (world, who) => read(world, who) ? 1 : 0) { IsSteady = false });
    }

    /// <summary>Adds something that formulas can read of their owner, by its name alone, and of each role, such as <c>target.strength</c>.</summary>
    internal void AddName(ActorName name)
    {
        CheckThatOpen();
        _actorNames.Add(name);
        _namesOfActors.Add(name.Name);
        _known?.UnionWith(OwnerAndRoles.Select(role => ActorName.NameFor(name.Name, role)));
    }

    /// <summary>Adds something that formulas can ask about their owner and each role, such as <c>target.has_mark(beast)</c>.</summary>
    internal void AddFunction(ActorFunction function)
    {
        CheckThatOpen();
        _actorFunctions.Add(function);
        _knownRoles = null;
    }

    /// <summary>A fact by its name, for code.</summary>
    /// <exception cref="KeyNotFoundException">There is none.</exception>
    /// <exception cref="InvalidOperationException">The game is not built yet.</exception>
    public FactDefinition this[string name] => FactOf(name)
        ?? throw new KeyNotFoundException($"There is no fact '{name}'.");

    /// <summary>Converters for the <see cref="ContentReader"/> of content with formulas, conditions and changes of facts.</summary>
    public IEnumerable<JsonConverter> CreateConverters() =>
        [
            new FormulaJsonConverter(All.Formulas),
            new ConditionJsonConverter(All.Formulas),
            new FactNameJsonConverter(this),
        ];

    /// <exception cref="FormatException">The text is no formula with these names.</exception>
    internal Formula Read(string text) => Formula.Parse(text, All.Formulas);

    /// <summary>Whether a condition reads a fact, of anybody. It has to be looked at again when that changes.</summary>
    public bool Reads(Condition condition, FactDefinition fact) => FactsIn(condition).Any(name => name.Fact.Id == fact.Id);

    /// <summary>Whether a condition reads nothing but facts. Any other has to be looked at from time to time, since nobody is told when
    /// something else changes.</summary>
    public bool ReadsOnlyFacts(Condition condition)
    {
        ArgumentNullException.ThrowIfNull(condition);
        return condition.Functions.Count == 0 && condition.Variables.All(variable => All.FactNames[variable] is not null);
    }

    /// <summary>The roles that a condition reads, so that content which fills only some of them can refuse the others. A name of the game such as
    /// <c>user.level</c> has a role too.</summary>
    public IReadOnlySet<string> RolesIn(Condition condition)
    {
        ArgumentNullException.ThrowIfNull(condition);
        return RolesIn(condition.Variables, condition.Functions, condition.Functions.Count == 0 ? null : condition.AsksAbout<RoleOrThing>);
    }

    /// <summary>As <see cref="RolesIn(Condition)"/>, for content in which somebody with another role stands in for one that a name such as <c>distance</c> reads. A name
    /// with the role itself in front still reads that.</summary>
    /// <param name="condition">The condition.</param>
    /// <param name="role">The role, such as <c>source</c>.</param>
    /// <param name="standIn">The role of who stands in for it, such as <c>user</c>.</param>
    public IReadOnlySet<string> RolesIn(Condition condition, string role, string standIn) => WithStandIn(RolesIn(condition), role, standIn, NamesRole(condition, role));

    /// <inheritdoc cref="RolesIn(Condition, string, string)"/>
    /// <param name="formula">The formula.</param>
    /// <param name="role">The role, such as <c>source</c>.</param>
    /// <param name="standIn">The role of who stands in for it, such as <c>user</c>.</param>
    public IReadOnlySet<string> RolesIn(Formula formula, string role, string standIn) => WithStandIn(RolesIn(formula), role, standIn, NamesRole(formula, role));

    private static IReadOnlySet<string> WithStandIn(IReadOnlySet<string> roles, string role, string standIn, bool isNamed) =>
        isNamed || !roles.Contains(role) ? roles : roles.Where(read => read != role).Append(standIn).ToHashSet();

    /// <summary>Finds the first name or function of a condition that reads a role, such as <c>source.level</c>, for the message of a problem. Null if none does.</summary>
    public string? FindReader(Condition condition, string role)
    {
        ArgumentNullException.ThrowIfNull(condition);
        return FindReader(condition.Variables, condition.Functions, role);
    }

    /// <inheritdoc cref="FindReader(Condition, string)"/>
    public string? FindReader(Formula formula, string role)
    {
        ArgumentNullException.ThrowIfNull(formula);
        return FindReader(formula.Variables, formula.Functions, role);
    }

    // A function that is asked about the role, such as distance(source, target), is not told apart from others beside it, so it counts only alone.
    private string? FindReader(IReadOnlyList<int> variables, IReadOnlyList<int> functions, string role) =>
        variables.Where(variable => ReadsRole(variable, role)).Select(variable => Variables[variable].Name)
            .Concat(functions.Where(function => FunctionReadsRole(function, role) || functions.Count == 1).Select(function => Functions[function].Name)).FirstOrDefault();

    /// <summary>Whether a condition has a name with a role in front, such as <c>source.level</c>, and not only one that reads the role, such as
    /// <c>behind</c>.</summary>
    public bool NamesRole(Condition condition, string role)
    {
        ArgumentNullException.ThrowIfNull(condition);
        return NamesRole(condition.Variables, condition.Functions, role) || condition.AsksAbout<RoleOrThing>(role);
    }

    /// <inheritdoc cref="NamesRole(Condition, string)"/>
    public bool NamesRole(Formula formula, string role)
    {
        ArgumentNullException.ThrowIfNull(formula);
        return NamesRole(formula.Variables, formula.Functions, role) || formula.AsksAbout<RoleOrThing>(role);
    }

    /// <summary>Whether a condition reads a name of <see cref="AddActorNumber"/> or <see cref="AddActorFlag"/>, of the owner or of any role.</summary>
    public bool ReadsOfActor(Condition condition, string name)
    {
        ArgumentNullException.ThrowIfNull(condition);
        return ReadsOfActor(condition.Variables, name);
    }

    /// <inheritdoc cref="ReadsOfActor(Condition, string)"/>
    public bool ReadsOfActor(Formula formula, string name)
    {
        ArgumentNullException.ThrowIfNull(formula);
        return ReadsOfActor(formula.Variables, name);
    }

    private bool ReadsOfActor(IReadOnlyList<int> variables, string name)
    {
        for (int index = 0; index < variables.Count; index++)
        {
            string read = All.Variables[variables[index]].Name;
            if (read.EndsWith(name, StringComparison.Ordinal) && (read.Length == name.Length || read[read.Length - name.Length - 1] == '.'))
            {
                return true;
            }
        }
        return false;
    }

    // Asked in blows, so without a list of its own.
    private bool NamesRole(IReadOnlyList<int> variables, IReadOnlyList<int> functions, string role) =>
        IsAnyOf(role, variables, _rolesOfVariables) || IsAnyOf(role, functions, _rolesOfFunctions);

    private static bool IsAnyOf(string role, IReadOnlyList<int> named, string?[] roles)
    {
        for (int index = 0; index < named.Count; index++)
        {
            if (roles[named[index]] == role)
            {
                return true;
            }
        }
        return false;
    }

    /// <inheritdoc cref="RolesIn(Condition)"/>
    public IReadOnlySet<string> RolesIn(Formula formula)
    {
        ArgumentNullException.ThrowIfNull(formula);
        return RolesIn(formula.Variables, formula.Functions, formula.Functions.Count == 0 ? null : formula.AsksAbout<RoleOrThing>);
    }

    // Most read nobody or one, and share the answer.
    private IReadOnlySet<string> RolesIn(IReadOnlyList<int> variables, IReadOnlyList<int> functions, Func<string, bool>? isNamed)
    {
        string? only = null;
        HashSet<string>? several = null;
        for (int index = 0; index < variables.Count; index++)
        {
            foreach (string role in _rolesReadBy[variables[index]])
            {
                Add(role);
            }
        }
        for (int index = 0; index < functions.Count; index++)
        {
            if (_rolesOfFunctions[functions[index]] is { } role)
            {
                Add(role);
            }
        }
        if (isNamed is not null)
        {
            foreach (string role in _roles)
            {
                if (isNamed(role))
                {
                    Add(role);
                }
            }
            // It is no role, but known only where there is one, as a role is.
            if (isNamed(PlaceName.Point))
            {
                Add(PlaceName.Point);
            }
        }
        return several ?? (only is null ? FrozenSet<string>.Empty : _alone[only]);

        void Add(string role)
        {
            if (only is null || only == role)
            {
                only = role;
                return;
            }
            several ??= [only];
            several.Add(role);
        }
    }

    private IEnumerable<string> RolesOfName(string name) =>
        RoleOf(name) is { } role ? [role] : _names.FirstOrDefault(game => game.Name == name)?.Roles ?? [];

    internal bool ReadsRole(int variable, string role) => _rolesReadBy[variable].Contains(role);

    internal bool FunctionReadsRole(int function, string role) => _rolesOfFunctions[function] == role;

    internal bool ReadsRoleNotIn(int variable, FactScope scope)
    {
        foreach (string role in _rolesReadBy[variable])
        {
            if (!scope.IsThere(role))
            {
                return true;
            }
        }
        return false;
    }

    internal bool FunctionReadsRoleNotIn(int function, FactScope scope) => _rolesOfFunctions[function] is { } role && !scope.IsThere(role);

    /// <summary>Whom a name with a value is about: a role, <see cref="Owner"/>, or null for the world.</summary>
    public string? RoleOf(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        return RoleBefore(name) ?? (_namesOfActors.Contains(name) ? Owner : null);
    }

    /// <summary>Whom a function asks about, as <see cref="RoleOf"/> says for a name with a value.</summary>
    public string? RoleOfFunction(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        return RoleBefore(name) ?? (_actorFunctions.Any(one => one.Name == name) ? Owner : _functions.Find(one => one.Function.Name == name)?.Needs);
    }

    private string? RoleBefore(string name) =>
        name.IndexOf('.', StringComparison.Ordinal) is > 0 and int dot && name[..dot] is var role && (role == Owner || _roles.Contains(role)) ? role : null;

    internal FactDefinition? FactOf(string name) => All.Facts.GetValueOrDefault(name);

    /// <summary>The fact that a name stands for, such as <c>speaker.mood</c>, or null if it is none.</summary>
    public FactName? Find(string text) => All.Formulas.IndexOf(text) is { } index ? All.FactNames[index] : null;

    internal int? IndexOf(string name) => All.Formulas.IndexOf(name);

    internal int? IndexOfFunction(string name) => All.Formulas.IndexOfFunction(name);

    internal float Read(int variable, FactScope scope)
    {
        if (All.FactNames[variable] is { } name)
        {
            return name.Role is { } role ? scope.World.GetFact(name.Fact, scope[role]) : scope.World.GetFact(name.Fact);
        }
        GameName read = GameNameOf(variable);
        NoteRead(scope, read.IsSteady);
        return read.Read(scope);
    }

    /// <summary>Whether a name reads nothing that can change without <see cref="Rules.KeptValues"/> being told.</summary>
    internal bool IsSteady(int variable) =>
        All.FactNames[variable] is { } fact ? fact.Role is null or Owner : GameNameOf(variable).IsSteady;

    internal bool IsSteadyFunction(int function) => All.GameFunctions[function].IsSteady;

    internal bool HasBase(int variable) => All.Variables[variable].HasBase;

    internal float ReadBase(int variable, FactScope scope)
    {
        GameName read = GameNameOf(variable);
        NoteRead(scope, read.IsSteady);
        return read.ReadBase!(scope);
    }

    internal float Read(int function, IDefinition argument, IDefinition? second, FactScope scope)
    {
        GameFunction read = All.GameFunctions[function];
        NoteRead(scope, read.IsSteady);
        return read.Read(scope, argument, second);
    }

    private GameName GameNameOf(int variable) => All.GameNames[variable - (All.FactNames.Length - All.GameNames.Length)];

    private static void NoteRead(FactScope scope, bool isSteady)
    {
        if (!isSteady)
        {
            scope.World.Kept.NoteOtherRead();
        }
    }

    private IEnumerable<FactName> FactsIn(Condition condition)
    {
        ArgumentNullException.ThrowIfNull(condition);
        return condition.Variables.Select(variable => All.FactNames[variable]).OfType<FactName>();
    }

    /// <summary>What is wrong with a fact of the content beyond its form: code has declared it too, or its name is taken.</summary>
    internal IEnumerable<DefinitionFault> FindFaults(FactDefinition fact)
    {
        if (_facts.Any(other => other.Id == fact.Id))
        {
            yield return new("$.id", $"The game declares the fact '{fact.Id}' in code already.");
            yield break;
        }
        if (FindRoleAsSource(fact.Id) is { } role)
        {
            yield return new("$.id", role);
            yield break;
        }
        _taken ??= [.. AllNames.Select(static name => name.Name)];
        foreach (FactName name in NamesOf(fact).Where(name => _taken.Contains(name.ToString())))
        {
            yield return new("$.id", $"The game has something else called '{name}'.");
        }
    }

    /// <summary>Takes the facts of the content. Nothing can be added after it.</summary>
    /// <exception cref="ArgumentException">A name cannot be in a formula, or is there twice.</exception>
    internal void Close(IEnumerable<FactDefinition> facts)
    {
        CheckThatOpen();
        _facts.AddRange(facts);
        GameName[] names = [.. AllNames];
        GameFunction[] gameFunctions = [.. AllFunctions];
        _needs.UnionWith(gameFunctions.Select(static function => function.Needs).OfType<string>());
        FactName[] named =
        [
            .. _facts.Where(fact => fact.Of == FactOwner.World).SelectMany(NamesOf),
            .. _facts.Where(fact => fact.Of == FactOwner.Actor).SelectMany(NamesOf),
        ];
        FormulaVariable[] variables =
        [
            .. named.Select(name => new FormulaVariable(name.ToString(), name.Fact.FormulaType)),
            .. names.Select(name => new FormulaVariable(name.Name, name.Type) { HasBase = name.ReadBase is not null }),
        ];
        FormulaFunction[] functions = [.. gameFunctions.Select(function => function.Function)];
        _closed = new Closed(
            _facts.ToDictionary(fact => fact.Id.Value, StringComparer.Ordinal),
            [.. named, .. names.Select(name => (FactName?)null)],
            names,
            gameFunctions,
            variables,
            functions,
            new FormulaVariables(variables, functions)
            {
                AddedBy = Optional.SelectMany(one => (one.IsOfActor ? OwnerAndRoles : [Owner]).Select(role => (Name: ActorName.NameFor(one.Name, role), one.Call)))
                    .ToDictionary(static one => one.Name, static one => one.Call, StringComparer.Ordinal),
                WrittenAs = FindOtherForms(),
            });
        _rolesOfVariables = [.. variables.Select(variable => RoleOf(variable.Name))];
        _rolesReadBy = [.. variables.Select(variable => RolesOfName(variable.Name).ToArray())];
        _rolesOfFunctions = [.. functions.Select(function => RoleOfFunction(function.Name))];
        _alone = _rolesReadBy.SelectMany(static read => read).Concat(_rolesOfFunctions.OfType<string>()).Concat(_roles).Append(PlaceName.Point).Distinct()
            .ToDictionary(static role => role, static role => (IReadOnlySet<string>)new[] { role }.ToFrozenSet());
    }

    // Only a fact of the owner has the role in front.
    private Dictionary<string, string> FindOtherForms()
    {
        Dictionary<string, string> forms = new(StringComparer.Ordinal);
        foreach (string name in _actorNames.Select(static one => one.Name).Concat(_actorFunctions.Select(static one => one.Name)))
        {
            forms[$"{Owner}.{name}"] = name;
        }
        foreach (FactDefinition fact in _facts.Where(static fact => fact.Of == FactOwner.Actor))
        {
            string name = new FactName(fact, Owner).ToString();
            forms.TryAdd(name[(Owner.Length + 1)..], name);
        }
        return forms;
    }

    /// <summary>What to say of an id whose source is also a role, or null. <c>speaker.mood</c> would mean two things.</summary>
    private string? FindRoleAsSource(DefinitionId id) =>
        id.Value.Split(':') is [string source, _] && IsRole(source) ? $"The source of '{id}' has the name of the role '{source}'." : null;

    /// <summary>Whether a formula knows somebody by a name, without regard to case.</summary>
    public bool IsRole(string name) =>
        (_knownRoles ??= OwnerAndRoles.Concat(AllFunctions.Select(static function => function.Needs).OfType<string>()).ToHashSet(StringComparer.OrdinalIgnoreCase)).Contains(name);

    /// <summary>Whether a formula can already mean something else by a name of its owner.</summary>
    internal bool IsTaken(string name)
    {
        if (name.Split('.') is [string source, _] && IsRole(source))
        {
            return true;
        }
        HashSet<string> known = _known ??=
        [
            .. _facts.SelectMany(NamesOf).Select(static fact => fact.ToString()),
            .. _names.Select(static one => one.Name),
            .. _actorNames.SelectMany(one => OwnerAndRoles.Select(role => ActorName.NameFor(one.Name, role))),
        ];
        return Array.Exists(OwnerAndRoles, role => known.Contains(ActorName.NameFor(name, role)));
    }

    private IEnumerable<GameName> AllNames => [.. _names, .. _actorNames.SelectMany(name => OwnerAndRoles.Select(name.For))];

    private IEnumerable<GameFunction> AllFunctions => [.. _functions, .. _actorFunctions.SelectMany(function => OwnerAndRoles.Select(function.For))];

    private string[] OwnerAndRoles => _ownerAndRoles ??= [Owner, .. _roles.Where(static role => role != Owner)];

    private IEnumerable<FactName> NamesOf(FactDefinition fact) =>
        fact.Of == FactOwner.World ? [new FactName(fact, null)] : OwnerAndRoles.Select(role => new FactName(fact, role));

    private void CheckThatOpen()
    {
        if (_closed is not null)
        {
            throw new InvalidOperationException("The game is already built.");
        }
        _taken = null;
    }

    private sealed record Closed(
        Dictionary<string, FactDefinition> Facts,
        FactName?[] FactNames,
        GameName[] GameNames,
        GameFunction[] GameFunctions,
        IReadOnlyList<FormulaVariable> Variables,
        IReadOnlyList<FormulaFunction> Functions,
        FormulaVariables Formulas);
}
