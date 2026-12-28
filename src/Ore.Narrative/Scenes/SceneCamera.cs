// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Simulation.Commands;
using Ore.Simulation.State;

namespace Ore.Narrative.Scenes;

/// <summary>Where a scene has a group look. The time of the world counts, and the picture follows it.</summary>
/// <param name="Scene">The scene at work, so that the picture notices when another takes over.</param>
/// <param name="View">What it shows.</param>
/// <param name="Since">The tick in which this began.</param>
/// <param name="Seconds">How long the step lasts. The camera can stay longer.</param>
/// <param name="Flight">How the camera gets there, or null for a cut.</param>
/// <param name="Through">What it passes on the way.</param>
/// <param name="Returns">How the view goes back to the player once the scene is over, or null for a cut.</param>
public readonly record struct SceneCamera(
    EntityId Scene, CameraView View, long Since, float Seconds, SceneFlight? Flight, IReadOnlyList<CameraView> Through, SceneFlight? Returns)
{
    /// <summary>The number of the step among those of the scene that move the camera, so that the picture knows it again.</summary>
    public int Step { get; init; }

    /// <summary>Where the flight begins, or null for where the camera is.</summary>
    public CameraView? Start { get; init; }
}

/// <summary>What a camera shows, and from where.</summary>
/// <param name="At">What to look at. If it <see cref="CameraPlace.IsNowhere"/>, that is gone.</param>
/// <param name="From">From where. If it is nowhere, that is where the camera of the player is.</param>
/// <param name="FieldOfView">How wide it sees from side to side, in degrees, or null for as wide as the camera of the player.</param>
/// <param name="Roll">As <see cref="Shot.Roll"/>.</param>
public readonly record struct CameraView(CameraPlace At, CameraPlace From, float? FieldOfView, float Roll)
{
    /// <summary>On the way of a flight, as <see cref="FlightPoint.At"/>.</summary>
    public float? ShareOfTime { get; init; }

    /// <summary>What is sharp, or null for everything.</summary>
    public CameraFocus? Focus { get; init; }
}

/// <summary>A place that a camera shows, where it is or that it has in focus, or at which somebody looks or to which they reach: a point, or one that goes along with somebody.</summary>
/// <param name="Of">With whom or what it goes along, or the default if it is <paramref name="Point"/>.</param>
/// <param name="Point">The point, or null.</param>
public readonly record struct CameraPlace(EntityId Of, Vector3? Point)
{
    /// <summary>The bone of <see cref="Of"/>, or null for the body.</summary>
    public string? Bone { get; init; }

    /// <summary>How many metres to the right, up and ahead of <see cref="Of"/> it is, by the way they face, or null.</summary>
    public Vector3? Offset { get; init; }

    /// <summary>From whom <see cref="Point"/> was found, which is on the ground then. The camera counts it as high above it as it does for them. The default for a point as it is.</summary>
    public EntityId HeightOf { get; init; }

    /// <summary>The other end if it is between two, or null. A camera has none.</summary>
    public BodyAnchor? Second { get; init; }

    /// <summary>How much of the way from the first end to <see cref="Second"/> it is.</summary>
    public float Share { get; init; }

    /// <summary>Whether it is no point, and nobody is there with whom it goes along.</summary>
    public bool IsNowhere => Of == default && Point is null;
}

/// <summary>What a camera has in focus.</summary>
/// <param name="On">Whom or what it is on. If it <see cref="CameraPlace.IsNowhere"/> and there are no <paramref name="Meters"/>, that is gone.</param>
/// <param name="Meters">How far from the camera it is, or null.</param>
/// <param name="Blur">As <see cref="SceneFocus.Blur"/>.</param>
public readonly record struct CameraFocus(CameraPlace On, float? Meters, float Blur);
