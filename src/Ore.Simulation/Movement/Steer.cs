// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text.Json.Serialization;
using Ore.Simulation.Rules;

namespace Ore.Simulation.Movement;

/// <summary>Lets a body go in a direction until it is ended, also after a load and after something held the body. So whoever reads a
/// key or a stick ends it when nothing is pressed any more. It slides along walls, and ends when its body goes down, dies or leaves,
/// and when a stronger mover such as a <see cref="Fling"/> takes the body.</summary>
/// <remarks>
/// Attach another one to change the direction or the speed. It renews the present one, which stays the same use of the rule, unless
/// its source, <see cref="Precedence"/> or <see cref="IgnoresOthers"/> is another. Of a <see cref="Walk"/> and a <see cref="Steer"/>
/// the newest takes the place of the other.
/// It is not led around others: it comes up against those who keep their place. Walkers avoid it.
/// Without a navigator no wall stops it, it stays at its height, and it pushes nobody who stands.
/// </remarks>
public sealed record Steer : RuleParameters, IMover
{
    /// <param name="direction">Where to, as an angle like in <see cref="Turning"/>.</param>
    /// <param name="speed">In metres per second. Rules contribute to it on the way, see <see cref="MoveSpeed"/>.</param>
    /// <exception cref="ArgumentException">A number is not finite, or the speed is not positive.</exception>
    [JsonConstructor]
    public Steer(float direction, float speed)
    {
        Direction = direction;
        Speed = speed;
        if (!float.IsFinite(direction) || !(speed > 0 && float.IsFinite(speed)))
        {
            throw new ArgumentException($"Nobody goes {speed} metres per second in the direction {direction}.");
        }
    }

    /// <summary>Where to, as an angle like in <see cref="Turning"/>.</summary>
    public float Direction { get; }

    /// <summary>In metres per second, before what rules contribute.</summary>
    public float Speed { get; }

    /// <inheritdoc cref="Walk.IgnoresOthers"/>
    public bool IgnoresOthers { get; init; }

    /// <inheritdoc cref="Walk.Precedence"/>
    public int Precedence { get; init; }
}
