// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.Rules;

namespace Ore.Simulation.Movement;

/// <summary>Lifts a body above its place and holds it there, unless they resist it. In a status it lasts as long as that. As it ends, the body falls on a <see cref="Jump"/> with
/// <see cref="Jump.IsFall"/>, which has the source of the lift. Content calls it <c>ore:lift</c>.</summary>
/// <remarks>
/// The place of the body is in the air meanwhile, so blows, shots and volumes find it there, and <see cref="WorldView.GetPlaceOnGround"/> tells the ground below. It moves nowhere but
/// with <see cref="MoveLifted"/>, and what it may do is said by others, such as <see cref="Combat.Hold"/>. A second lift takes the place of the first and goes on from the height that the body has.
/// It ends what else moves the body, also a jump, which goes no further, and is refused while something with a higher priority moves it, such as a cutscene. Whoever is taken by such a
/// mover, leaves the world, or is on a platform on its way as it ends, stands on the ground below at once, and <see cref="PutBodies"/> puts them where it says. None of them lands.
/// </remarks>
public sealed record Lift : RuleParameters
{
    /// <summary>How far above the ground, in metres. It is less below something solid.</summary>
    public required float Height { get; init; }

    /// <summary>How long it lasts with the rise, or null until something ends it.</summary>
    public float? Seconds { get; init; }

    /// <summary>How long the rise takes, rounded to steps.</summary>
    public float RiseSeconds { get; init; } = 0.3f;

    /// <summary>How fast <see cref="MoveLifted"/> moves whoever is held, in metres per second, or 0 if nobody can move them.</summary>
    public float MoveSpeed { get; init; }

    /// <summary>How far from the source of the lift they can be moved, in metres along the ground, or null for any distance. Whoever is farther away already, since the source has gone, stays
    /// where they are.</summary>
    public float? MoveRange { get; init; }

    /// <summary>What kind of push it is, for the <see cref="PushResistance"/>, or empty.</summary>
    public string Kind { get; init; } = "";
}

internal sealed class LiftRule : Rule<Lift>, IReactTo<Attached>, IReactTo<StartedRuleEnded>
{
    public const string Name = "ore:lift";

    private readonly PushResistanceValue _resistance = new();

    protected internal override Lifetime? GetLifetime(Lift parameters) => Lifetime.UntilAway;

    protected internal override float GetDuration(Lift parameters) => parameters.Seconds ?? float.PositiveInfinity;

    protected internal override string? FindFault(Lift parameters) =>
        !(parameters.Height > 0 && float.IsFinite(parameters.Height)) ? "'height' is above 0 and finite"
        : !(parameters.RiseSeconds > 0 && float.IsFinite(parameters.RiseSeconds)) ? "'riseSeconds' is above 0 and finite"
        : parameters.Seconds is { } seconds && !(seconds > 0 && float.IsFinite(seconds)) ? "it lasts no time"
        : !(parameters.MoveSpeed >= 0 && float.IsFinite(parameters.MoveSpeed)) ? "'moveSpeed' is 0 or more and finite"
        : parameters.MoveRange is { } range && !(range > 0 && float.IsFinite(range)) ? "'moveRange' is above 0 and finite"
        : parameters is { MoveRange: not null, MoveSpeed: 0 } ? "'moveRange' goes with a 'moveSpeed', without which nobody moves them"
        : null;

    // Resisted before anything takes hold of the body, so that a lift that does not take stops nobody on their way.
    [IgnoreAllocation]
    public void React(RuleContext rule, in Attached happened)
    {
        Lift lift = Parameters(rule);
        double resisted = rule.World.Get(_resistance, new PushResistance(rule.Owner, rule.Source, lift.Kind));
        if (resisted > 0 && rule.Random.Chance(resisted))
        {
            rule.End();
            return;
        }
        rule.Attach(new Attach(rule.Owner, new Aloft(lift.Height, lift.RiseSeconds, lift.MoveSpeed, lift.MoveRange)) { Lasts = Lasts.WithRule }, out _).MayBeRefused();
    }

    public void React(RuleContext rule, in StartedRuleEnded happened) => rule.End();
}
