// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.Content.Formulas;

/// <summary>What a value in a formula is, so that a formula that mixes them up is a problem when it is read.</summary>
public sealed class FormulaType
{
    private readonly string _name;

    private FormulaType(string name, IReadOnlyList<string> values)
    {
        _name = name;
        Values = values;
    }

    /// <summary>A value that is counted or measured, as against a flag.</summary>
    public static FormulaType Number { get; } = new("a number", []);

    /// <summary>Something that holds, with the value 1, or does not, with the value 0.</summary>
    public static FormulaType Flag { get; } = new("a flag", []);

    /// <summary>What <c>&lt;</c> gives, which can be used as a flag and as a number.</summary>
    internal static FormulaType Comparison { get; } = new("a comparison", []);

    /// <summary>The names that a choice has, in their order. Empty for any other type.</summary>
    public IReadOnlyList<string> Values { get; }

    internal bool IsChoice => Values.Count > 0;

    internal bool IsNumber => this == Number || this == Comparison;

    internal bool IsFlag => this == Flag || this == Comparison;

    /// <summary>One of several names. Its value is the place of the name, from 0.</summary>
    /// <exception cref="ArgumentException">There is no name, one is not a name that a formula can hold, or one is given twice.
    /// </exception>
    public static FormulaType Choice(params IEnumerable<string> values)
    {
        string[] names = [.. values];
        if (names.Length == 0 || names.Any(name => !FormulaVariables.IsName(name))
            || names.Distinct(StringComparer.Ordinal).Count() != names.Length)
        {
            throw new ArgumentException(
                $"A choice needs different names that a formula can hold, not '{string.Join(", ", names)}'.", nameof(values));
        }
        return new FormulaType("a choice", names);
    }

    /// <summary>The type of a value that is one of these two, or null when they do not fit together.</summary>
    internal static FormulaType? Common(FormulaType left, FormulaType right) =>
        left == right ? left
        : left == Comparison && !right.IsChoice ? right
        : right == Comparison && !left.IsChoice ? left
        : null;

    /// <summary>What the type is called in a message, such as <c>a number</c>.</summary>
    public override string ToString() => _name;
}
