// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content.References;

namespace Ore.Content.Formulas;

/// <summary>A name that a formula uses with the id of a definition, such as <c>holds(rusty_key)</c>.</summary>
public sealed class FormulaFunction
{
    private readonly Func<IDefinition, string?>? _check;
    private readonly Func<IDefinition, IDefinition, string?>? _checkBoth;

    private FormulaFunction(
        string name, FormulaType result, Type argument, Func<IDefinition, string?>? check, Func<DefinitionId, IDefinitionReference> refer,
        Type? second = null, Func<DefinitionId, IDefinitionReference, IDefinitionReference>? referSecond = null, Func<IDefinition, IDefinition, string?>? checkBoth = null)
    {
        (Second, ReferSecond, _checkBoth) = (second, referSecond, checkBoth);
        Name = name;
        Result = result;
        Argument = argument;
        _check = check;
        Refer = refer;
    }

    /// <summary>The name that a formula writes before the id in parentheses.</summary>
    public string Name { get; }

    /// <summary>The type of what it gives.</summary>
    public FormulaType Result { get; }

    /// <summary>The kind of definition that it is asked about.</summary>
    public Type Argument { get; }

    /// <summary>The kind of definition that comes second in the parentheses, after a comma, or null for a function that takes one.</summary>
    public Type? Second { get; }

    internal Func<DefinitionId, IDefinitionReference> Refer { get; }

    /// <summary>Makes the second reference of a call, which is given the first one too, since the two are checked together.</summary>
    internal Func<DefinitionId, IDefinitionReference, IDefinitionReference>? ReferSecond { get; }

    /// <summary>A function of one kind of definition. The <see cref="ContentCatalog"/> that reads its formulas needs a folder with
    /// that kind, and an id that is not there is a problem as for any <see cref="DefinitionReference{T}"/>.</summary>
    /// <param name="name">The name.</param>
    /// <param name="result">What it gives.</param>
    /// <param name="check">What is wrong with a definition that it is asked about, or null if it can be asked about it. It is a problem where the id is
    /// written, once all definitions are loaded.</param>
    public static FormulaFunction Of<T>(string name, FormulaType result, Func<T, string?>? check = null)
        where T : class, IDefinition
    {
        ArgumentNullException.ThrowIfNull(result);
        return new FormulaFunction(name, result, typeof(T), check is null ? null : definition => check((T)definition), id => new DefinitionReference<T>(id, check));
    }

    /// <summary>A function of two definitions, as in <c>distance(captain, gate)</c>. An id in it has no comma.</summary>
    /// <param name="name">The name.</param>
    /// <param name="result">What it gives.</param>
    /// <param name="check">What is wrong with asking about the two together, or null, as for <see cref="Of{T}"/>.</param>
    public static FormulaFunction Of<TFirst, TSecond>(string name, FormulaType result, Func<TFirst, TSecond, string?>? check = null)
        where TFirst : class, IDefinition
        where TSecond : class, IDefinition
    {
        ArgumentNullException.ThrowIfNull(result);
        return new FormulaFunction(
            name, result, typeof(TFirst), null, static id => new DefinitionReference<TFirst>(id), typeof(TSecond),
            (id, first) => new DefinitionReference<TSecond>(
                id, check is null ? null : second => ((DefinitionReference<TFirst>)first).TryGet(out TFirst? about) ? check(about, second) : null),
            check is null ? null : (first, second) => check((TFirst)first, (TSecond)second));
    }

    /// <summary>What is wrong with asking about a definition, or null. A reader of content that does not go through a <see cref="ContentCatalog"/>, such as a
    /// compiler of scripts, asks it once all definitions are loaded.</summary>
    /// <param name="definition">What it is asked about, of the kind in <see cref="Argument"/>.</param>
    public string? FindFault(IDefinition definition)
    {
        ArgumentNullException.ThrowIfNull(definition);
        return _check?.Invoke(definition);
    }

    /// <summary>What is wrong with asking about two definitions together, or null, as <see cref="FindFault(IDefinition)"/>.</summary>
    /// <param name="first">What comes first, of the kind in <see cref="Argument"/>.</param>
    /// <param name="second">What comes second, of the kind in <see cref="Second"/>.</param>
    public string? FindFault(IDefinition first, IDefinition second)
    {
        ArgumentNullException.ThrowIfNull(first);
        ArgumentNullException.ThrowIfNull(second);
        return _checkBoth?.Invoke(first, second);
    }
}
