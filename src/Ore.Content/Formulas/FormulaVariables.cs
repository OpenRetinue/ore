// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Buffers;
using System.Collections.Frozen;

namespace Ore.Content.Formulas;

/// <summary>
/// The names that formulas may use, each with an index: the order in which they are given, from 0. A name is one or
/// more ASCII letters, digits and underscores, and does not start with a digit. Names that differ in case are different
/// names. <c>and</c>, <c>or</c> and <c>not</c> are operators and no names.
/// </summary>
/// <remarks>A variable or a function may have up to three names with dots between them, such as <c>speaker.mood</c>, <c>my_mod.met_king</c> and
/// <c>speaker.my_mod.mood</c>: a role, a source and a name.</remarks>
public sealed class FormulaVariables
{
    private static readonly SearchValues<char> NameCharacters =
        SearchValues.Create("ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789_");

    internal const string BaseWord = "base";

    /// <summary>The functions of values, with how many they take. Like <see cref="BaseWord"/> each is a word only before "(".</summary>
    internal static readonly FrozenDictionary<string, (FormulaOperation Operation, int Count)> ValueFunctions =
        new Dictionary<string, (FormulaOperation, int)>
        {
            ["floor"] = (FormulaOperation.Floor, 1),
            ["ceil"] = (FormulaOperation.Ceiling, 1),
            ["min"] = (FormulaOperation.Minimum, 2),
            ["max"] = (FormulaOperation.Maximum, 2),
        }.ToFrozenDictionary(StringComparer.Ordinal);

    private static readonly string[] Words = ["and", "or", "not"];

    private readonly Dictionary<string, int> _indices = new(StringComparer.Ordinal);
    private readonly Dictionary<string, int> _functionIndices = new(StringComparer.Ordinal);
    private readonly List<FormulaVariable> _variables = [];
    private readonly FormulaFunction[] _functions = [];

    /// <param name="variables">The variables. A text alone is a number with that name.</param>
    /// <exception cref="ArgumentException">A name is not one that a formula can hold, or is given twice.</exception>
    public FormulaVariables(params IEnumerable<FormulaVariable> variables)
        : this(variables, [])
    {
    }

    /// <param name="variables">The variables.</param>
    /// <param name="functions">The functions, which have indices of their own from 0. One may have the name of a variable, since it stands before "(".</param>
    /// <exception cref="ArgumentException">A name is not one that a formula can hold, or is given twice.</exception>
    public FormulaVariables(IEnumerable<FormulaVariable> variables, IEnumerable<FormulaFunction> functions)
    {
        ArgumentNullException.ThrowIfNull(variables);
        ArgumentNullException.ThrowIfNull(functions);
        foreach (FormulaVariable variable in variables)
        {
            Add(variable, nameof(variables));
        }
        _functions = [.. functions];
        foreach (FormulaFunction function in _functions)
        {
            if (!IsNameWithRole(function.Name) || function.Name == BaseWord || ValueFunctions.ContainsKey(function.Name))
            {
                throw new ArgumentException($"'{function.Name}' cannot be a name in a formula.", nameof(functions));
            }
            if (!_functionIndices.TryAdd(function.Name, _functionIndices.Count))
            {
                throw new ArgumentException($"'{function.Name}' is given twice.", nameof(functions));
            }
        }
    }

    /// <summary>What has to be called for a name that a formula could have here and that is not one of these. A text that uses it is told so.</summary>
    public IReadOnlyDictionary<string, string> AddedBy { get; init; } = FrozenDictionary<string, string>.Empty;

    /// <summary>How a name is written that a text could have in another form, such as with <c>owner.</c> in front. A text that has the other form is told so.</summary>
    public IReadOnlyDictionary<string, string> WrittenAs { get; init; } = FrozenDictionary<string, string>.Empty;

    /// <summary>The kinds of definition that the functions take.</summary>
    internal IEnumerable<Type> ArgumentKinds => _functions.SelectMany(static function => new[] { function.Argument, function.Second }).OfType<Type>();

    /// <summary>The index of a name, or null when it is not one of these.</summary>
    public int? IndexOf(string name) => _indices.TryGetValue(name, out int index) ? index : null;

    /// <summary>The index of a function, or null when it is not one of these.</summary>
    public int? IndexOfFunction(string name) => _functionIndices.TryGetValue(name, out int index) ? index : null;

    internal FormulaType TypeOf(int variable) => _variables[variable].Type;

    internal bool HasBase(int variable) => _variables[variable].HasBase;

    internal FormulaFunction FunctionAt(int index) => _functions[index];

    /// <summary>Whether a formula can hold a text as a single name, without a dot.</summary>
    public static bool IsName(string? text) =>
        !string.IsNullOrEmpty(text) && NameLength(text) == text.Length && !IsWord(text);

    /// <summary>The name of a definition in a formula, which has a dot after the source, since <c>:</c> belongs to <c>a ? b : c</c> there:
    /// <c>my_mod.met_king</c> for <c>my_mod:met_king</c>.</summary>
    /// <returns>Whether a formula can hold it.</returns>
    public static bool TryGetName(DefinitionId id, out string name)
    {
        name = id.Value.Replace(':', '.');
        return id.Value.Split(':').All(IsName);
    }

    /// <summary>The id that <see cref="TryGetName"/> gives a name for.</summary>
    public static bool TryGetId(string name, out DefinitionId id)
    {
        ArgumentNullException.ThrowIfNull(name);
        return DefinitionId.TryCreate(name.Replace('.', ':'), out id);
    }

    /// <summary>Whether a name is an operator.</summary>
    internal static bool IsWord(ReadOnlySpan<char> name)
    {
        foreach (string word in Words)
        {
            if (name.SequenceEqual(word))
            {
                return true;
            }
        }
        return false;
    }

    private static bool IsNameWithRole(string? name) => name?.Split('.') is { Length: <= 3 } parts && parts.All(IsName);

    private void Add(FormulaVariable variable, string argument)
    {
        string name = variable.Name;
        if (!IsNameWithRole(name))
        {
            throw new ArgumentException($"'{name}' cannot be a name in a formula.", argument);
        }
        if (!_indices.TryAdd(name, _indices.Count))
        {
            throw new ArgumentException($"'{name}' is given twice.", argument);
        }
        _variables.Add(variable);
    }

    /// <summary>The length of the name that a text starts with, or 0.</summary>
    internal static int NameLength(ReadOnlySpan<char> text)
    {
        if (text.IsEmpty || char.IsAsciiDigit(text[0]))
        {
            return 0;
        }
        int end = text.IndexOfAnyExcept(NameCharacters);
        return end < 0 ? text.Length : end;
    }
}
