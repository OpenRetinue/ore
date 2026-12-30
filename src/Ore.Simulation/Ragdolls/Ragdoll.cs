// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text.Json.Serialization;
using Ore.Content.Formulas;
using Ore.Simulation.Combat;
using Ore.Simulation.Facts;
using Ore.Simulation.Movement;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Ragdolls;

/// <summary>Lets somebody living hang or fall limp as a ragdoll, with the skeleton of their <see cref="DeathBody"/>, unless they resist it. They stand up once nothing moves them any more and
/// they lie still. Content calls it <c>ore:ragdoll</c>, which <see cref="RagdollRules.AddRagdolls"/> adds.</summary>
/// <remarks>
/// While something else moves the body, such as a <see cref="Lift"/>, a <see cref="Fling"/>, a <see cref="Jump"/> or a fall, its place is that of the mover, as if it were stiff, and one bone
/// follows that place. Then the body falls on freely, and its place follows the root. It goes on if the status that gave it ends, and somebody who is limp already goes on as they are.
/// Whoever has no skeleton, or for whom there is no room among those who fall, is moved stiff and stands up as soon as nothing moves them.
/// </remarks>
public sealed record Ragdoll : RuleParameters
{
    /// <summary>The name of the condition of the game in which they are meanwhile, such as stunned, which keeps them from doing anything. It is one that holds its target.</summary>
    public required string Condition { get; init; }

    /// <summary>The name of the bone that follows the place of the body while something moves it, or null for the root. A skeleton without the bone hangs from its root.</summary>
    public string? Bone { get; init; }

    /// <summary>How strongly they fight the <see cref="Lift"/> that holds them, from 0, limp, to 1, or null for not at all: the legs kick, the arms reach for the <see cref="Bone"/> and the trunk
    /// twists, in bursts. It is read at every step, without a role for whoever is held and with <c>source</c> for whoever gave this, so it can fade. They go limp when the lift ends or they
    /// die.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public Formula? Strength { get; init; }

    /// <summary>How long they lie or fall at most after the last thing that moved them, before they stand up.</summary>
    public float SettleSeconds { get; init; } = 3;

    /// <summary>What kind of push it is, for the <see cref="PushResistance"/>, or empty.</summary>
    public string Kind { get; init; } = "";
}

/// <summary>Somebody living goes limp, see <see cref="Ragdoll"/>.</summary>
/// <param name="Body">Who.</param>
public readonly record struct RagdollBegan(EntityId Body);

/// <summary>Somebody is limp no more: they stand up, have died or have left. The dead can fall on as ragdolls.</summary>
/// <param name="Body">Who.</param>
public readonly record struct RagdollEnded(EntityId Body);

internal sealed class RagdollRule(ConditionsByName conditions, FactNames names) : Rule<Ragdoll>, IReactTo<Attached>, IReactTo<StartedRuleEnded>
{
    public const string Name = "ore:ragdoll";

    private readonly ConditionsByName _conditions = conditions;
    private readonly FactNames _names = names;
    private readonly PushResistanceValue _resistance = new();

    protected internal override Lifetime? GetLifetime(Ragdoll parameters) => Lifetime.UntilAway;

    [IgnoreAllocation]
    protected internal override string? FindFault(Ragdoll parameters) =>
        !(parameters.SettleSeconds is > 0 and <= DeathBody.MostSeconds) ? $"'settleSeconds' is above 0 and at most {DeathBody.MostSeconds}"
        : !_conditions.HoldsTarget(parameters.Condition) ? $"the game has no condition '{parameters.Condition}' that holds somebody"
        : parameters.Strength is not { } strength ? null
        : strength.IsConstant && !(strength.Evaluate(null) is >= 0 and <= 1) ? "'strength' is from 0 to 1"
        : !CombatRules.ReadsOnlyOwnerAndSource(_names, strength) ? $"'strength' reads only whoever is limp, without a role, and the '{CombatRules.Source}'"
        : null;

    [IgnoreAllocation]
    public void React(RuleContext rule, in Attached happened)
    {
        Ragdoll ragdoll = Parameters(rule);
        double resisted = rule.World.Get(_resistance, new PushResistance(rule.Owner, rule.Source, ragdoll.Kind));
        if (resisted > 0 && rule.Random.Chance(resisted))
        {
            rule.End();
            return;
        }
        // It outlasts the status that gave it, since whoever is let go has yet to come down.
        Limp limp = new(ragdoll.Condition, ragdoll.Bone, ragdoll.SettleSeconds) { Struggles = ragdoll.Strength is { } strength ? new(strength, rule.World.Tick) : null };
        rule.Attach(new Attach(rule.Owner, limp), out _).IfRefused(static (rule, _) => rule.End());
    }

    public void React(RuleContext rule, in StartedRuleEnded happened) => rule.End();
}
