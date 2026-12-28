// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Abilities;

/// <summary>Asks for a number of an ability, so that rules can change it.</summary>
/// <param name="User">Who uses it.</param>
/// <param name="Ability">The ability.</param>
/// <param name="What">Which number: one of <see cref="AbilityNumbers"/>, or one of the game.</param>
/// <param name="Base">The number without any change.</param>
public readonly record struct AbilityNumber(EntityId User, AbilityDefinition Ability, DefinitionId What, double Base);

/// <summary>The numbers that ORE asks for.</summary>
public static class AbilityNumbers
{
    /// <summary>The greatest distance.</summary>
    public static readonly DefinitionId Range = new("range");

    /// <summary>Each of the costs.</summary>
    public static readonly DefinitionId Cost = new("cost");

    /// <summary>The seconds of the cooldown.</summary>
    public static readonly DefinitionId Cooldown = new("cooldown");

    /// <summary>The seconds from the beginning to the effect.</summary>
    public static readonly DefinitionId WindUp = new("wind_up");

    /// <summary>The seconds after the effect until the user can act again.</summary>
    public static readonly DefinitionId Recovery = new("recovery");

    /// <summary>The radius of each area.</summary>
    public static readonly DefinitionId Area = new("area");

    /// <summary>How many shots leave together.</summary>
    public static readonly DefinitionId Shots = new("shots");

    /// <summary>How many turns a chain has.</summary>
    public static readonly DefinitionId Turns = new("turns");

    internal static readonly IReadOnlyList<DefinitionId> All = [Range, Cost, Cooldown, WindUp, Recovery, Area, Shots, Turns];
}

internal sealed class AbilityNumberValue : Value<AbilityNumber>
{
    protected internal override void Describe(in AbilityNumber question, QuestionScope scope) => scope.AddTarget(question.User);

    protected internal override double GetBase(in AbilityNumber question, WorldView world) => question.Base;
}

/// <summary>Changes a number of the abilities that its owner uses, such as a tenth less for all that are marked as <c>fire</c>. Content calls it
/// <c>abilities:change</c>.</summary>
/// <param name="What">Which number, such as <c>cost</c>.</param>
public sealed record ChangeAbilities(DefinitionId What) : RuleParameters
{
    /// <summary>The marks of which an ability needs one, or none for all abilities.</summary>
    public IReadOnlyList<DefinitionId> Marks { get; init; } = [];

    /// <summary>What is added at first.</summary>
    public double Add { get; init; }

    /// <summary>A share that is added to those of others, such as -0.1.</summary>
    public double Share { get; init; }

    /// <summary>By what the result is multiplied at last.</summary>
    public double Factor { get; init; } = 1;
}

internal sealed class ChangeAbilitiesRule : Rule<ChangeAbilities>, IContribute<AbilityNumber>
{
    public void Contribute(RuleAnswer rule, in AbilityNumber question, Role role, Contributions to)
    {
        ChangeAbilities change = Parameters(rule);
        if (change.What != question.What || (change.Marks.Count > 0 && !question.Ability.HasAnyMark(change.Marks)))
        {
            return;
        }
        to.Add(change.Add);
        to.Scale(change.Share);
        to.Multiply(change.Factor);
    }
}
