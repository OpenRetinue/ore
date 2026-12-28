// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text.Json.Serialization;
using Ore.Content.Formulas;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Ragdolls;

/// <summary>Keeps somebody limp whose <see cref="Ragdoll"/> was not resisted. The engine moves the bones, and ends it.</summary>
internal sealed record Limp(string Condition, string? Bone, float SettleSeconds) : RuleParameters
{
    /// <summary>Where the bones are thrown from the start, or null if they hang from whatever moves the body.</summary>
    public LimpThrow? Away { get; init; }

    /// <summary>After how long they stand up, also without bones, or null for as soon as they lie still.</summary>
    public float? EndsAfterSeconds { get; init; }

    /// <summary>How they fight what holds them in the air, or null for not at all.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public LimpStruggle? Struggles { get; init; }
}

/// <param name="Strength">See <see cref="Ragdoll.Strength"/>.</param>
/// <param name="SinceTick">When they went limp, so that they fight alike whenever the same begins.</param>
internal sealed record LimpStruggle(Formula Strength, long SinceTick);

/// <param name="Direction">In radians, as a facing.</param>
/// <param name="Meters">How far.</param>
/// <param name="Seconds">After how long the hips are on the ground.</param>
internal sealed record LimpThrow(float Direction, float Meters, float Seconds)
{
    /// <summary>How far the hips rise, or null for as far as the seconds need.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public float? Height { get; init; }
}

internal enum LimpTimer
{
    StandsUp,
}

internal sealed class LimpRule(ConditionsByName conditions, TellOperation<RagdollBegan> began, TellOperation<RagdollEnded> ended)
    : Rule<Limp>, IReactTo<Attached>, IReactTo<Ended>, IReactToTimer<LimpTimer>
{
    public const string Name = "ore:limp";

    private static readonly Refusal IsLimp = new("they are limp already");

    private readonly ConditionsByName _conditions = conditions;
    private readonly TellOperation<RagdollBegan> _began = began;
    private readonly TellOperation<RagdollEnded> _ended = ended;

    protected internal override Lifetime? GetLifetime(Limp parameters) => Lifetime.UntilAway;

    protected internal override StackId? GetStack(Limp parameters) => new(Name);

    protected internal override StackAnswer Meet(PresentRule present, in ArrivingRule<Limp> arriving) => StackAnswer.KeepPresent(IsLimp);

    protected internal override void AddClaims(Limp parameters, EntityId owner, ClaimList claims)
    {
        ArgumentNullException.ThrowIfNull(claims);
        if (_conditions.ListOf(parameters.Condition) is [ConditionKind condition])
        {
            claims.Add(condition.On(owner));
        }
    }

    public void React(RuleContext rule, in Attached happened)
    {
        if (Parameters(rule).EndsAfterSeconds is { } seconds)
        {
            rule.StartTimer(LimpTimer.StandsUp, seconds);
        }
        rule.Request(_began, new RagdollBegan(rule.Owner));
    }

    public void ReactToTimer(RuleContext rule, LimpTimer timer, int times) => rule.End();

    public void React(RuleContext rule, in Ended happened)
    {
        if (happened.Reason != EndReason.OwnerRemoved && rule.Exists(rule.Owner))
        {
            rule.Request(_ended, new RagdollEnded(rule.Owner));
        }
    }
}
