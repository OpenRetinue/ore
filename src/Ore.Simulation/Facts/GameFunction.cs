// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Content.Formulas;

namespace Ore.Simulation.Facts;

/// <summary>A name by which conditions ask something about a definition, such as <c>holds(rusty_key)</c>. Nobody is told when the answer
/// changes.</summary>
public sealed class GameFunction
{
    private GameFunction(FormulaFunction function, Func<FactScope, IDefinition, IDefinition?, float> read) => (Function, Read) = (function, read);

    internal FormulaFunction Function { get; }

    internal Func<FactScope, IDefinition, IDefinition?, float> Read { get; }

    /// <inheritdoc cref="GameName.IsSteady"/>
    internal bool IsSteady { get; init; }

    /// <summary>What has to be in the <see cref="FactScope"/> for it besides the roles, or null.</summary>
    internal string? Needs { get; init; }

    internal GameFunction AsSteady() => new(Function, Read) { IsSteady = true, Needs = Needs };

    /// <param name="name">The name in a formula.</param>
    /// <param name="result">What it gives.</param>
    /// <param name="read">Reads it, as for a <see cref="GameName"/>. The scope is valid only during the call.</param>
    /// <param name="check">What is wrong with a definition that it is asked about, or null if it can be asked about it, as for <see cref="FormulaFunction.Of{T}"/>.</param>
    /// <param name="needs">What a <see cref="FactScope"/> has to hold besides the roles for it, such as the scene whose steps ask. Content that is read without
    /// it is refused, as for a role that nobody has. A name with a space cannot be mistaken for a role.</param>
    /// <typeparam name="T">The kind of definition in the parentheses.</typeparam>
    public static GameFunction Of<T>(string name, FormulaType result, Func<FactScope, T, float> read, Func<T, string?>? check = null, string? needs = null)
        where T : class, IDefinition
    {
        ArgumentNullException.ThrowIfNull(read);
        return new GameFunction(FormulaFunction.Of(name, result, check), (scope, argument, _) => read(scope, (T)argument)) { Needs = needs };
    }

    /// <summary>A function of two definitions, as in <c>distance(captain, gate)</c>.</summary>
    /// <param name="name">The name in a formula.</param>
    /// <param name="result">What it gives.</param>
    /// <param name="read">Reads it. The scope is valid only during the call. It gives <see cref="float.NaN"/> if there is no answer, and then a condition
    /// with it does not hold.</param>
    /// <param name="check">What is wrong with asking about the two together, or null, as for <see cref="FormulaFunction.Of{TFirst, TSecond}"/>.</param>
    /// <typeparam name="TFirst">The kind of definition that is first in the parentheses. For <see cref="RoleOrThing"/> it can be a role or a thing.</typeparam>
    /// <typeparam name="TSecond">The kind of the second.</typeparam>
    public static GameFunction Of<TFirst, TSecond>(string name, FormulaType result, Func<FactScope, TFirst, TSecond, float> read, Func<TFirst, TSecond, string?>? check = null)
        where TFirst : class, IDefinition
        where TSecond : class, IDefinition
    {
        ArgumentNullException.ThrowIfNull(read);
        return new GameFunction(FormulaFunction.Of(name, result, check), (scope, first, second) => read(scope, (TFirst)first, (TSecond)second!));
    }
}
