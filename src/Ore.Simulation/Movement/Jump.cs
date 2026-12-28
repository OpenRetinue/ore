// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.


using System.Text.Json.Serialization;
using Ore.Navigation;
using Ore.Simulation.Rules;

namespace Ore.Simulation.Movement;

/// <summary>Takes a body through the air to a place, also over a gap. It begins with the takeoff and ends with the landing, so
/// whatever comes before and after that belongs to the rule that attaches it.</summary>
/// <remarks>
/// It is refused where its body cannot stand at the landing, while another mover of the same <see cref="Priority"/> lasts, and
/// with a <see cref="Lasts"/> other than <see cref="Lasts.ByItself"/>. What is in between is not asked.
/// Nothing lets a body hang in the air. It goes on if it is held, goes down or dies, and after the return if it leaves. If the
/// jump is ended or a stronger mover takes the body, the body stands at the landing at once. A <see cref="Lift"/> holds it where it is.
/// Only <see cref="PutBodies"/> takes it out of the air to somewhere else, and a ragdoll, whose bones go on from there and come down about at the landing.
/// Should the landing be closed meanwhile, it comes down at the nearest place within two metres, or else where it took off.
/// Whoever lands in somebody is treated as after a <see cref="Fling"/>.
/// </remarks>
public sealed record Jump : RuleParameters
{
    internal const int DefaultPriority = 100;

    /// <param name="to">Where it lands.</param>
    /// <param name="seconds">How long it is in the air, rounded to steps.</param>
    /// <param name="height">How far the middle of the way is above the straight line, in metres.</param>
    /// <exception cref="ArgumentException">A number is not finite, the time is not positive, or the height is negative.</exception>
    [JsonConstructor]
    public Jump(NavigationPlace to, float seconds, float height)
    {
        To = to;
        Seconds = seconds;
        Height = height;
        if (!BodyBounds.IsFinite(to.Position)
            || !(seconds > 0 && float.IsFinite(seconds))
            || !(height >= 0 && float.IsFinite(height)))
        {
            throw new ArgumentException($"Nobody jumps to {to.Position} in {seconds} seconds and {height} metres high.");
        }
    }

    /// <summary>Where it lands.</summary>
    public NavigationPlace To { get; }

    /// <summary>How long it is in the air, rounded to steps.</summary>
    public float Seconds { get; }

    /// <summary>How far the middle of the way is above the straight line, in metres.</summary>
    public float Height { get; }

    /// <summary>The angle that the body turns to on the way. Without it, the body turns to the landing.</summary>
    /// <exception cref="ArgumentOutOfRangeException">It is not finite.</exception>
    public float? Facing
    {
        get;
        init => field = Turning.CheckFacing(value);
    }

    /// <summary>Whether the body falls, as after a <see cref="Fling"/> over an edge or at the end of a <see cref="Lift"/>, and does not jump by itself. See <see cref="Landed.IsFall"/>.</summary>
    public bool IsFall { get; init; }

    /// <summary>Whether it ends at the first one in its way, whom the body strikes, see <see cref="Collided"/>. A <see cref="Push"/> of somebody who is held in the air does that.</summary>
    public bool StrikesBodies { get; init; }

    /// <summary>Whether the landing harms nobody, however deep or fast it is.</summary>
    public bool IsHarmless { get; init; }

    /// <summary>Of its claim on <see cref="BodyMovement.Moves"/>.</summary>
    public int Priority { get; init; } = DefaultPriority;
}
