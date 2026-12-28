// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text.Json.Serialization;
using Ore.Navigation;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Movement;

/// <summary>Turns a body to face something for as long as it lasts, also when that moves, and tells <see cref="Faced"/> once. It
/// waits while the body walks, and stands still while the body is held. It ends when the body goes down, dies or leaves, or when the
/// body that it faces is removed.</summary>
/// <remarks>Of several on one body the one with the highest <see cref="Priority"/> counts, and the others go on when it ends. A new
/// one takes the place of one with the same priority.</remarks>
public sealed record Face : RuleParameters
{
    /// <param name="body">Whom to face. While they are away, nothing turns.</param>
    public Face(EntityId body)
        : this(new WeakId(body))
    {
    }

    /// <summary>One of the three is given.</summary>
    /// <param name="body">Whom to face. While they are away, nothing turns.</param>
    /// <param name="place">Where to look. Its height does not count.</param>
    /// <param name="facing">The angle to turn to, as in <see cref="Turning"/>.</param>
    /// <exception cref="ArgumentException">None or several are given, or a number is not finite.</exception>
    [JsonConstructor]
    public Face(WeakId? body = null, NavigationPlace? place = null, float? facing = null)
    {
        Body = body;
        Place = place;
        Facing = facing;
        int given = (body is null ? 0 : 1) + (place is null ? 0 : 1) + (facing is null ? 0 : 1);
        if (given != 1 || !BodyBounds.IsFinite(place?.Position ?? default) || !float.IsFinite(facing ?? 0))
        {
            throw new ArgumentException("There has to be one thing to face: a body, a place or an angle.");
        }
    }

    /// <summary>Whom to face, or null for a place or an angle. While they are away, nothing turns.</summary>
    public WeakId? Body { get; }

    /// <summary>Where to look, or null for a body or an angle. Its height does not count.</summary>
    public NavigationPlace? Place { get; }

    /// <summary>The angle to turn to, as in <see cref="Turning"/>, or null for a body or a place.</summary>
    public float? Facing { get; }

    /// <summary>Whether it turns its back to it.</summary>
    public bool IsBackward { get; init; }

    /// <summary>Of several on one body the highest counts. A new one takes the place of one with the same.</summary>
    public int Priority { get; init; }

    /// <summary>Whether it also turns a body that walks, which then walks sideways or backward.</summary>
    public bool TurnsWalkers { get; init; }
}
