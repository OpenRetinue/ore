// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text.Json;
using Ore.Simulation.State;

namespace Ore.Narrative.Scenes;

/// <summary>A script of the game that changes the pose of somebody while a scene lasts, see <see cref="SceneStep.Script"/>.</summary>
public sealed record StepScript
{
    /// <summary>How many steps of a script a scene remembers. Those before them are forgotten.</summary>
    public const int MostStepsKept = 16;

    /// <summary>On whom: a role that the scene holds.</summary>
    public required string Who { get; init; }

    /// <summary>What the game calls it. A later step with this name for the same person goes on with the one that is there.</summary>
    public required string Name { get; init; }

    /// <summary>What the script is told. The engine does not read it.</summary>
    public IReadOnlyDictionary<string, JsonElement> Parameters { get; init; } = new Dictionary<string, JsonElement>();

    /// <summary>Places by a name of their own, each written as <see cref="StepGaze.At"/>. They go along with what moves.</summary>
    public IReadOnlyDictionary<string, JsonElement> Places { get; init; } = new Dictionary<string, JsonElement>();

    /// <summary>How much of what it does is seen, from 0 to 1. Once it has come to 0 the script is over.</summary>
    public float Weight { get; init; } = 1;

    /// <summary>How long the weight takes to get there. 0 is at once.</summary>
    public float Seconds { get; init; }

    internal IEnumerable<string> FindFaults()
    {
        if (Name.Length == 0)
        {
            yield return "'name' is not empty.";
        }
        if (!(Weight is >= 0 and <= 1 && Seconds >= 0 && float.IsFinite(Seconds)))
        {
            yield return "'weight' is from 0 to 1, and 'seconds' is 0 or more.";
        }
    }
}

/// <summary>What a scene has told a script on somebody.</summary>
/// <param name="Scene">The scene at work.</param>
/// <param name="Who">On whom it is.</param>
/// <param name="Script">What the step says.</param>
/// <param name="Step">Which one of the steps of the scene it is.</param>
/// <param name="Since">The tick in which the step began.</param>
/// <param name="Began">The tick in which the script itself began.</param>
public readonly record struct SceneScript(EntityId Scene, EntityId Who, StepScript Script, int Step, long Since, long Began);
