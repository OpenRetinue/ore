// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text.Json.Serialization;
using Ore.Content.References;

namespace Ore.Content.Formulas;

/// <summary>Something that holds or does not, written in content like a <see cref="Formula"/>, such as
/// <c>met_smith and rats_killed >= 3</c>.</summary>
[JsonConverter(typeof(UnknownNamesJsonConverter))]
public sealed class Condition : IHoldsReferences
{
    private readonly Formula _formula;

    private Condition(Formula formula) => _formula = formula;

    internal Formula Formula => _formula;

    /// <inheritdoc cref="Formula.Variables"/>
    public IReadOnlyList<int> Variables => _formula.Variables;

    /// <inheritdoc cref="Formula.Functions"/>
    public IReadOnlyList<int> Functions => _formula.Functions;

    /// <inheritdoc cref="Formula.Calls"/>
    public IEnumerable<(int Function, DefinitionId Argument)> Calls => _formula.Calls;

    /// <inheritdoc cref="Formula.ArgumentsOf"/>
    public IEnumerable<DefinitionId> ArgumentsOf<T>()
        where T : class, IDefinition => _formula.ArgumentsOf<T>();

    /// <inheritdoc cref="Formula.AsksAbout"/>
    public bool AsksAbout<T>(string id)
        where T : class, IDefinition => _formula.AsksAbout<T>(id);

    IEnumerable<IDefinitionReference> IHoldsReferences.References => _formula.References;

    /// <exception cref="FormatException">The text is not a formula, uses a name that is not in <paramref name="variables"/>, or
    /// gives something else than a flag.</exception>
    public static Condition Parse(string text, FormulaVariables variables) =>
        new(Formula.Parse(text, variables, FormulaType.Flag));

    /// <summary>Whether it holds for a scope. It does not if one of its functions has no answer.</summary>
    public bool Holds(IFormulaScope scope) => _formula.Evaluate(scope) is not (0 or float.NaN);

    /// <inheritdoc cref="Formula.ReadAll"/>
    public void ReadAll(IFormulaScope scope) => _formula.ReadAll(scope);

    /// <summary>The text it was read from.</summary>
    public override string ToString() => _formula.ToString();
}
