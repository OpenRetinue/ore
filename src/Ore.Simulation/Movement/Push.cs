// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text.Json.Serialization;
using Ore.Navigation;
using Ore.Simulation.Rules;

namespace Ore.Simulation.Movement;

/// <summary>Pushes a body away from a place or pulls it towards one, unless it resists (<see cref="PushResistance"/>). It draws how far, throws the body with a
/// <see cref="Fling"/> and ends at once. If nothing is left of the way, such as for somebody who stands at the place, nothing happens.</summary>
public sealed record Push : RuleParameters
{
    /// <param name="place">What it pushes away from or pulls towards.</param>
    /// <param name="least">How far at least, in metres along the ground.</param>
    /// <param name="most">How far at most.</param>
    /// <param name="seconds">How long the way takes, see <see cref="IsSecondsPerMeter"/>.</param>
    /// <exception cref="ArgumentException">A number is not finite, a length is below 0 or the least is above the most, or the time is not positive.</exception>
    [JsonConstructor]
    public Push(NavigationPlace place, float least, float most, float seconds)
    {
        (Place, Least, Most, Seconds) = (place, least, most, seconds);
        if (!BodyBounds.IsFinite(place.Position) || !(least >= 0 && most >= least && float.IsFinite(most)) || !(seconds > 0 && float.IsFinite(seconds)))
        {
            throw new ArgumentException($"Nobody is pushed {least} to {most} metres in {seconds} seconds at {place.Position}.");
        }
    }

    /// <summary>What it pushes away from or pulls towards.</summary>
    public NavigationPlace Place { get; }

    /// <summary>How far at least, in metres along the ground.</summary>
    public float Least { get; }

    /// <summary>How far at most. What lies between is drawn.</summary>
    public float Most { get; }

    /// <summary>How long the way takes.</summary>
    public float Seconds { get; }

    /// <summary>Whether <see cref="Seconds"/> is the time for each metre and not for the whole way.</summary>
    public bool IsSecondsPerMeter { get; init; }

    /// <summary>Whether it pulls towards the place, and at most to it.</summary>
    public bool IsPull { get; init; }

    /// <summary>How far from the place a pull ends, in metres between the middle of the body and the place.</summary>
    public float NearEnough { get; init; }

    /// <summary>What the body turns to on the way, or null if it keeps its facing.</summary>
    public NavigationPlace? Faces { get; init; }

    /// <summary>What kind of push it is, for <see cref="PushResistance"/>, or empty for none.</summary>
    public string Kind { get; init; } = "";

    /// <summary>Which way it pushes whoever is nearer to the place than <see cref="NearerThan"/>, as an angle like that of a body, or null for away from the place, however near they are. Whoever
    /// stands at the place itself has no way of their own, and is pushed only with this.</summary>
    public float? Along { get; init; }

    /// <summary>Below how many metres between the middles, along the ground, it pushes <see cref="Along"/>. With 0 it does only for whoever stands at the place itself.</summary>
    public float NearerThan { get; init; }

    /// <inheritdoc cref="Fling.IsEven"/>
    public bool IsEven { get; init; }

    /// <inheritdoc cref="Fling.FallsOverEdges"/>
    public bool FallsOverEdges { get; init; }

    /// <inheritdoc cref="Fling.StoppedBy"/>
    public string? StoppedBy { get; init; }
}
