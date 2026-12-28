// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using System.Text.Json.Serialization;
using Ore.Content;
using Ore.Simulation.Commands;
using Ore.Simulation.State;

namespace Ore.Narrative.Scenes;

/// <summary>A lamp that a scene has in the world, see <see cref="SceneStep.Lamp"/>.</summary>
public sealed record StepLamp
{
    /// <summary>Which one of the scene. A later step with this name changes it, and says all of it anew.</summary>
    public required string Name { get; init; }

    /// <summary>Where it is, written as <see cref="StepGaze.At"/>. It goes along with what moves. Without it the lamp goes out where it is.</summary>
    [JsonConverter(typeof(NameOrPointJsonConverter))]
    public string? At { get; init; }

    /// <summary>Its colour, with red, green and blue from 0 to 1 as on a screen, or null for white.</summary>
    [JsonConverter(typeof(PictureColorJsonConverter))]
    public Vector3? Color { get; init; }

    /// <summary>How strong it is.</summary>
    public float Strength { get; init; } = 1;

    /// <summary>How many metres it reaches.</summary>
    public float Range { get; init; } = 5;

    /// <summary>Whether what stands in its light throws a shadow. Without it the lamp shines through walls.</summary>
    public bool CastsShadows { get; init; }

    /// <summary>How long it takes to be so. 0 is at once.</summary>
    public float Seconds { get; init; }

    internal IEnumerable<string> FindFaults()
    {
        if (Name.Length == 0)
        {
            yield return "'name' is not empty.";
        }
        if (!(Strength >= 0 && float.IsFinite(Strength) && Range > 0 && float.IsFinite(Range) && Seconds >= 0 && float.IsFinite(Seconds)))
        {
            yield return "'strength' and 'seconds' are 0 or more, and 'range' is above 0.";
        }
        if (At is null && this != new StepLamp { Name = Name, Seconds = Seconds })
        {
            yield return "Without 'at' the lamp goes out, and has only 'name' and 'seconds'.";
        }
    }
}

/// <summary>What a scene has begun with a lamp.</summary>
/// <param name="Scene">The scene at work.</param>
/// <param name="Lamp">How it is at the end of it.</param>
/// <param name="At">Where it is then, and nowhere if it goes out or what carries it is gone.</param>
/// <param name="Since">The tick in which it began.</param>
public readonly record struct SceneLamp(EntityId Scene, StepLamp Lamp, CameraPlace At, long Since);
