// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Narrative.Scenes;
using Ore.Simulation.State;

namespace Ore.Presentation.Scenes;

/// <summary>Where a scene has the picture look, with its points found now.</summary>
/// <param name="Scene">The scene at work.</param>
/// <param name="Point">What it shows.</param>
/// <param name="Since">The tick in which the step began, which changes when the scene goes on to another one.</param>
/// <param name="Elapsed">The seconds since then.</param>
/// <param name="Flight">How the camera gets there, or null for a cut.</param>
/// <param name="Through">What it passes on the way.</param>
/// <param name="Returns">How the view goes back to the player once the scene is over, or null for a cut.</param>
public readonly record struct SceneShot(
    EntityId Scene, ShotPoint Point, long Since, float Elapsed, SceneFlight? Flight = null, IReadOnlyList<ShotPoint>? Through = null, SceneFlight? Returns = null)
{
    /// <summary>Where the flight begins, or null for where the camera is.</summary>
    public ShotPoint? Start { get; init; }
}

/// <summary>What a camera shows, and from where.</summary>
/// <param name="At">The point it looks at.</param>
/// <param name="From">Where it is, or null for the side and the distance from which the player looks.</param>
/// <param name="FieldOfView">How wide it sees from side to side, in degrees, or null for as wide as the camera of the player.</param>
/// <param name="Roll">By how many degrees it leans around its line of sight, to its right above 0.</param>
public readonly record struct ShotPoint(Vector3 At, Vector3? From = null, float? FieldOfView = null, float Roll = 0)
{
    /// <summary>On the way of a flight, as <see cref="FlightPoint.At"/>.</summary>
    public float? ShareOfTime { get; init; }

    /// <summary>What is sharp, or null for everything.</summary>
    public ShotFocus? Focus { get; init; }
}

/// <summary>What a shot has in focus.</summary>
/// <param name="On">The point that it is on, or null for a distance.</param>
/// <param name="Meters">Without <paramref name="On"/>: how far from the camera it is, along its line of sight.</param>
/// <param name="Blur">How soft what lies far behind it is, from 0 for sharp to 1.</param>
public readonly record struct ShotFocus(Vector3? On, float Meters, float Blur);

/// <summary>Where the camera is for a picture, and how it looks.</summary>
/// <param name="Position">Where it is.</param>
/// <param name="Orientation">Turns -Z, along which a camera looks, to where this one looks.</param>
/// <param name="FieldOfView">How wide it sees from side to side, in degrees.</param>
public readonly record struct ShotPose(Vector3 Position, Quaternion Orientation, float FieldOfView)
{
    /// <summary>How far from the camera all is sharp, in metres along its line of sight, or null if everything is.</summary>
    public float? FocusDistance { get; init; }

    /// <summary>As <see cref="ShotFocus.Blur"/>. It counts only with a <see cref="FocusDistance"/>.</summary>
    public float Blur { get; init; }

    internal LensFocus Focus { get; init; }

    /// <summary>With the distance of its focus from where it is.</summary>
    internal ShotPose Focused() => Focus.DistanceFrom(Position, Orientation) is { } meters ? this with { FocusDistance = meters, Blur = Focus.Blur } : this;
}
