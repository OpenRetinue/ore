// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.


using System.Text.Json.Serialization;
using Ore.Simulation.Rules;

namespace Ore.Simulation.Movement;

/// <summary>Throws a body along the ground, such as back from a blow, whatever it wants. It ends what else moves the body, and
/// is refused while another one of the same <see cref="Priority"/> lasts.</summary>
/// <remarks>
/// It flies through others, who do not notice it, and stops before walls and edges, unless <see cref="FallsOverEdges"/>. Where its way is cut short it still lasts as
/// long. It goes on if its body goes down or dies, and after the return if that leaves. If the dead body falls as a ragdoll, the bones take over at a speed that
/// brings them to about the same place.
/// Whoever lands in somebody who keeps their place is led out on the shortest way, so it can last up to a second longer than
/// <see cref="Seconds"/>. Where there is no way out, it stays there. Those who may be moved part as after
/// <see cref="PutBodies"/>.
/// </remarks>
public sealed record Fling : RuleParameters
{
    /// <param name="direction">Where to, as an angle like in <see cref="Turning"/>.</param>
    /// <param name="distance">In metres along the ground.</param>
    /// <param name="seconds">How long it takes, rounded to steps.</param>
    /// <exception cref="ArgumentException">A number is not finite, or the distance or the time is not positive.</exception>
    [JsonConstructor]
    public Fling(float direction, float distance, float seconds)
    {
        Direction = direction;
        Distance = distance;
        Seconds = seconds;
        if (!float.IsFinite(direction)
            || !(distance > 0 && float.IsFinite(distance))
            || !(seconds > 0 && float.IsFinite(seconds)))
        {
            throw new ArgumentException($"Nobody is thrown {distance} metres in {seconds} seconds in the direction {direction}.");
        }
    }

    /// <summary>Where to, as an angle like in <see cref="Turning"/>.</summary>
    public float Direction { get; }

    /// <summary>In metres along the ground, if nothing is in the way.</summary>
    public float Distance { get; }

    /// <summary>How long it takes, rounded to steps.</summary>
    public float Seconds { get; }

    /// <summary>Whether it is as fast all the way, such as for somebody who is drawn to a place. Otherwise it begins twice as fast
    /// and slows down until it stops.</summary>
    public bool IsEven { get; init; }

    /// <summary>Whether it goes on over an edge with walkable ground below, at most <see cref="MovementOptions.MostMetersToFall"/> down. It ends there as finished, and the
    /// body falls on a <see cref="Jump"/> with <see cref="Jump.IsFall"/>, which has the source of the fling. If there is no such ground, it stops at the edge. The world needs
    /// solid ground (<see cref="WorldPhysics"/>) to tell a wall with lower ground behind it from an edge.</summary>
    public bool FallsOverEdges { get; init; }

    /// <summary>The name of a condition of the game that ends it, and with which it does not begin, such as stunned. Without it, the fling and what holds the body both go on.
    /// Whoever is over the edge already falls on.</summary>
    public string? StoppedBy { get; init; }

    /// <summary>The angle that the body turns to on the way. Without it, the body keeps the one it has, and so goes backward if it
    /// looked at whoever threw it.</summary>
    /// <exception cref="ArgumentOutOfRangeException">It is not finite.</exception>
    public float? Facing
    {
        get;
        init => field = Turning.CheckFacing(value);
    }

    /// <summary>Of its claim on <see cref="BodyMovement.Moves"/>.</summary>
    public int Priority { get; init; } = 100;
}
