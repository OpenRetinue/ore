// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Content.Formulas;
using Ore.Simulation.State;

namespace Ore.Simulation.Facts;

/// <summary>Something that formulas read of somebody: of their owner by the name alone, and of a role as in <c>target.strength</c>.</summary>
internal sealed record ActorName(string Name, FormulaType Type, Func<WorldView, EntityId, float> Read)
{
    /// <inheritdoc cref="GameName.ReadBase"/>
    public Func<WorldView, EntityId, float>? ReadBase { get; init; }

    /// <inheritdoc cref="GameName.IsSteady"/>
    public bool IsSteady { get; init; } = true;

    public GameName For(string role) => new(NameFor(Name, role), Type, scope => Read(scope.World, scope[role]))
    {
        ReadBase = ReadBase is { } read ? scope => read(scope.World, scope[role]) : null,
        IsSteady = IsSteady && role == FactNames.Owner,
    };

    internal static string NameFor(string name, string role) => role == FactNames.Owner ? name : $"{role}.{name}";
}

/// <summary>Something that formulas ask about somebody and a definition, as in <c>target.has_mark(beast)</c>.</summary>
internal sealed record ActorFunction(string Name, Func<string, GameFunction> Create, bool IsSteady)
{
    /// <param name="name">The name in a formula.</param>
    /// <param name="result">What it gives.</param>
    /// <param name="read">Reads it.</param>
    /// <param name="check">What is wrong with a definition that it is asked about, or null.</param>
    /// <param name="isSteady">Whether something tells when it changes for the owner.</param>
    public static ActorFunction Of<T>(string name, FormulaType result, Func<WorldView, EntityId, T, float> read, Func<T, string?>? check = null, bool isSteady = true)
        where T : class, IDefinition =>
        new(name, role => GameFunction.Of(ActorName.NameFor(name, role), result, (scope, argument) => read(scope.World, scope[role], argument), check), isSteady);

    /// <summary>As the other, for two arguments, as in <c>target.has_status_from(taunted, user)</c>. What is asked about somebody else tells no change.</summary>
    public static ActorFunction Of<TFirst, TSecond>(
        string name, FormulaType result, Func<FactScope, EntityId, TFirst, TSecond, float> read, Func<TFirst, TSecond, string?>? check = null)
        where TFirst : class, IDefinition
        where TSecond : class, IDefinition =>
        new(name, role => GameFunction.Of<TFirst, TSecond>(ActorName.NameFor(name, role), result, (scope, first, second) => read(scope, scope[role], first, second), check), IsSteady: false);

    public GameFunction For(string role) => IsSteady && role == FactNames.Owner ? Create(role).AsSteady() : Create(role);
}
