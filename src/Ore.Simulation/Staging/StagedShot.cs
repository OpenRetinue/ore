// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using System.Text.Json.Serialization;
using Ore.Content;
using Ore.Navigation;
using Ore.Physics;
using Ore.Simulation.Definitions;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Staging;

/// <summary>A shot whose end a scene has decided has left whoever looses it. It is no projectile of the world: nothing stands in its way, and <see cref="StagedShots"/> says where it is.</summary>
/// <param name="User">Who shoots.</param>
/// <param name="Target">At whom.</param>
/// <param name="Ability">The ability.</param>
/// <param name="What">What flies.</param>
/// <param name="Point">Where it left, in world coordinates.</param>
public readonly record struct StagedShotLeft(EntityId User, EntityId Target, DefinitionId Ability, DefinitionId What, Vector3 Point);

/// <summary>A shot on its way to an end that is decided. It is a rule of the world, so it flies on if whoever loosed it goes down.</summary>
/// <param name="User">Who shoots.</param>
/// <param name="Blow">What it is and how it ends.</param>
/// <param name="What">What flies.</param>
/// <param name="From">Where it left.</param>
/// <param name="Seconds">How long it flies until it counts.</param>
internal sealed record StagedShot(EntityId User, StagedBlow Blow, DefinitionReference<EntityDefinition> What, Vector3 From, float Seconds) : RuleParameters, IOnlyInPlay
{
    /// <summary>How it flies back from its target, or null if it does not. It leaves from where it turned, and not from its <see cref="From"/>.</summary>
    public StagedShot? Back { get; init; }
}

/// <summary>How far a staged shot is.</summary>
/// <param name="Aim">Where it was to end as it left, for a target that is gone by then.</param>
/// <param name="Past">How it flies on once it has counted, or null before.</param>
/// <param name="Turned">Where it turned, or null if it has not.</param>
internal readonly record struct StagedShotState(Vector3 Aim, StagedFall? Past, Vector3? Turned);

internal enum StagedShotTimer
{
    Counts,
    Gone,
}

[JsonSourceGenerationOptions(Converters = [typeof(Vector3JsonConverter), typeof(QuaternionJsonConverter)])]
[JsonSerializable(typeof(StagedShotState))]
[JsonSerializable(typeof(StagedPropState))]
[JsonSerializable(typeof(StagedPropScaleState))]
internal sealed partial class StagingForms : JsonSerializerContext;

internal sealed class StagedShotRule(StagedBlows blows) : Rule<StagedShot, StagedShotState>, IReactTo<Attached>, IReactToTimer<StagedShotTimer>
{
    public const string Name = "abilities:staged-shot";

    private readonly StagedBlows _blows = blows;

    protected internal override bool EndsWhenItThrows => true;

    public void React(RuleContext rule, in Attached happened)
    {
        StagedShot shot = Parameters(rule);
        SetState(rule, new() { Aim = StagedShots.FindEnd(rule.World, shot, shot.From, shot.From) });
        rule.StartTimer(StagedShotTimer.Counts, shot.Seconds);
    }

    public void ReactToTimer(RuleContext rule, StagedShotTimer timer, int times)
    {
        if (timer == StagedShotTimer.Gone)
        {
            rule.End();
            return;
        }
        StagedShotState state = State(rule);
        (StagedShot shot, Vector3 from) = StagedShots.FindWay(Parameters(rule), state);
        Vector3 end = StagedShots.FindEnd(rule.World, shot, from, state.Aim);
        bool met = _blows.Land(rule, shot.User, shot.Blow, end, isShot: true);
        if (met && shot.Blow.Outcome == StagedOutcome.Hit)
        {
            rule.End();
            return;
        }
        if (met && shot.Back is { } back)
        {
            SetState(rule, new() { Aim = StagedShots.FindEnd(rule.World, back, end, end), Turned = end });
            rule.StartTimer(StagedShotTimer.Counts, back.Seconds);
            return;
        }
        EntityProjectile flight = shot.What.Definition.Projectile!;
        Vector3 velocity = StagedShots.GetVelocity(shot, from, end, shot.Seconds);
        StagedFall past = met && shot.Blow.Outcome == StagedOutcome.Blocked ? StagedFlight.BounceBack(rule.World, shot.Blow.Target, end, velocity)
            : StagedFlight.FlyOn(rule.World, end, velocity, flight.Gravity, Math.Clamp(flight.Seconds - shot.Seconds, 0, StagedFlight.LongestSecondsPast)).Way;
        SetState(rule, state with { Past = past });
        rule.StartTimer(StagedShotTimer.Gone, past.Seconds);
    }
}
