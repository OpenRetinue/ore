// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Combat;

/// <summary>Holds its owner in a condition of the game, such as stunned, for a while, unless they resist it. What the condition stops is
/// said where the game adds it; the mind of whoever is held is kept and goes on afterwards. In a status it lasts as long as that. Content calls it <c>ore:hold</c>, which
/// <see cref="CombatRules.AddHolds"/> adds.</summary>
public sealed record Hold : RuleParameters
{
    /// <summary>The name of the condition, one of those that the game gave to <see cref="CombatRules.AddHolds"/>.</summary>
    public required string Condition { get; init; }

    /// <summary>How long it lasts, or null until something ends it.</summary>
    public float? Seconds { get; init; }
}

internal sealed class HoldRule(IReadOnlyList<ConditionKind> conditions) : Rule<Hold>, IReactTo<Attached>
{
    internal const string Name = "ore:hold";

    private readonly IReadOnlyList<ConditionKind> _conditions = conditions;
    private readonly Held[] _held = [.. conditions.Select(static condition => new Held(condition.Name))];
    private readonly HoldResistanceValue _resistance = new();

    protected internal override float GetDuration(Hold parameters) => parameters.Seconds ?? float.PositiveInfinity;

    [IgnoreAllocation]
    protected internal override string? FindFault(Hold parameters) =>
        parameters.Seconds is { } seconds && !(seconds > 0 && float.IsFinite(seconds)) ? "it lasts no time"
            : Find(parameters.Condition) is null ? "the game holds nobody in the condition '" + parameters.Condition + "'"
            : null;

    // Resisted before anything is held, so that a hold that does not take does not stop anybody for a moment.
    public void React(RuleContext rule, in Attached happened)
    {
        Hold hold = Parameters(rule);
        double resisted = rule.World.Get(_resistance, new HoldResistance(rule.Owner, rule.Source, hold.Condition));
        if (resisted > 0 && rule.Random.Chance(resisted))
        {
            rule.End();
            return;
        }
        if (IndexOf(hold.Condition) is int index and >= 0)
        {
            rule.Attach(new Attach(rule.Owner, _held[index]) { Lasts = Lasts.WithRule }, out _).IfRefused(static (rule, _) => rule.End());
        }
    }

    internal ConditionKind? Find(string name) => IndexOf(name) is int index and >= 0 ? _conditions[index] : null;

    private int IndexOf(string name)
    {
        for (int index = 0; index < _conditions.Count; index++)
        {
            if (_conditions[index].Name == name)
            {
                return index;
            }
        }
        return -1;
    }

    private sealed class HoldResistanceValue : Value<HoldResistance>
    {
        protected internal override void Describe(in HoldResistance question, QuestionScope scope) =>
            question.Describe(scope);

        protected internal override double GetBase(in HoldResistance question, WorldView world) => 0;
    }
}

/// <summary>The condition of a <see cref="Hold"/> that was not resisted.</summary>
internal sealed record Held(string Condition) : RuleParameters;

internal sealed class HeldRule(HoldRule holds) : Rule<Held>
{
    internal const string Name = "ore:held";

    private readonly HoldRule _holds = holds;

    protected internal override void AddClaims(Held parameters, EntityId owner, ClaimList claims)
    {
        ArgumentNullException.ThrowIfNull(claims);
        if (_holds.Find(parameters.Condition) is { } condition)
        {
            claims.Add(condition.On(owner));
        }
    }
}
