// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text.Json.Serialization;
using Ore.Simulation.Rules;

namespace Ore.Simulation.Formations;

/// <summary>Gives the members of a group places around their leader. It is attached to the group, whose newest formation counts, and
/// <see cref="KeepPlace"/> leads somebody to their place. Content calls it <c>ore:formation</c>.</summary>
/// <remarks>
/// <para>While the leader walks, the places lie where the walk will end, turned as its last stretch. Under <see cref="Movement.Steer"/> they
/// lie around the leader, turned to where the leader goes. They do not turn when the leader turns on the spot.</para>
/// <para>Up to <see cref="PlaceAssignment.MaxMembers"/> share the places so that they walk least. Of more, whoever is nearest to a place gets
/// it. Whoever has none, or cannot stand there, as behind a wall, gets a point where the leader has walked or will walk.</para>
/// </remarks>
public sealed record Formation : RuleParameters
{
    /// <param name="places">The places of the followers.</param>
    /// <exception cref="ArgumentException">There is no place, or one is not finite or is that of the leader.</exception>
    [JsonConstructor]
    public Formation(IReadOnlyList<FormationPlace> places)
    {
        ArgumentNullException.ThrowIfNull(places);
        Places = [.. places];
        if (Places.Count == 0 || !Places.All(static place => place.Distance is > 0 and < float.PositiveInfinity))
        {
            throw new ArgumentException("A formation needs places, all of them finite and beside the leader.", nameof(places));
        }
    }

    /// <summary>The places of the followers, none of them that of the leader.</summary>
    public IReadOnlyList<FormationPlace> Places { get; }

    /// <summary>How far a leader who is on no <see cref="Movement.Walk"/> moves before the places are laid anew, in metres.</summary>
    public float StartDistance { get; init; } = 3;

    /// <summary>How far the direction of <see cref="FaceFormation"/> has to be from that of the places before they are laid anew, in radians. It is 15 degrees by default.</summary>
    public float StartAngle { get; init; } = MathF.PI / 12;

    /// <summary>Whether the other has the same places in the same order.</summary>
    public bool Equals(Formation? other) =>
        other is not null && Places.SequenceEqual(other.Places) && StartDistance == other.StartDistance && StartAngle == other.StartAngle;

    /// <inheritdoc/>
    public override int GetHashCode() => HashCode.Combine(Places[0], Places.Count, StartDistance, StartAngle);
}
