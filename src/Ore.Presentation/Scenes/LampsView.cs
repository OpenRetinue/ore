// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Narrative.Scenes;
using Ore.Presentation.Bodies;
using Ore.Simulation;
using Ore.Simulation.State;

namespace Ore.Presentation.Scenes;

/// <summary>A lamp of a scene as it is seen now.</summary>
/// <param name="Scene">The scene at work. Another one can have a lamp of the same name.</param>
/// <param name="Name">Its name in the scene.</param>
/// <param name="Position">Where it is, in world space.</param>
/// <param name="Color">Its colour, with red, green and blue from 0 to 1.</param>
/// <param name="Strength">How strong it is, and 0 while it is out.</param>
/// <param name="Range">How many metres it reaches.</param>
/// <param name="CastsShadows">Whether what stands in its light throws a shadow.</param>
public readonly record struct LampLight(EntityId Scene, string Name, Vector3 Position, Vector3 Color, float Strength, float Range, bool CastsShadows);

/// <summary>Works out the lamps of scenes that are seen, and lets those go out softly whose scene is over or whose bearer is gone.</summary>
/// <remarks>While a scene is at work, its lamps follow from the state of the world alone, so they are the same after a load.</remarks>
/// <param name="scenes">The scenes of the game.</param>
/// <param name="find">Gives where a place or a bone is in the picture, or null if it is not there. For a lamp between two it is asked for each.</param>
public sealed class LampsView(ScenesView scenes, Func<BodyTarget, Vector3?> find)
{
    private readonly Steps _steps = new(scenes, find);

    /// <summary>Begins without a lamp, for another world.</summary>
    public void Clear() => _steps.Clear();

    /// <summary>Finds the lamps that are seen now. Call it once for each picture.</summary>
    /// <param name="world">The world.</param>
    /// <param name="found">Gets them in place of what it has.</param>
    /// <param name="seconds">Since the last call.</param>
    /// <param name="fraction">How far the picture is on its way from the step before the last to the last one, as for bodies.</param>
    public void Follow(WorldView world, List<LampLight> found, float seconds, float fraction = 1)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(found);
        _steps.Follow(world, found, seconds, fraction);
    }

    private sealed class Steps(ScenesView scenes, Func<BodyTarget, Vector3?> find) : FollowedSteps<SceneLamp, LampLight>
    {
        protected override void Find(WorldView world, float fraction, List<SceneLamp> found) => scenes.FindLamps(world, found);

        protected override bool AreSame(in SceneLamp one, in SceneLamp other) => one.Scene == other.Scene && one.Lamp.Name == other.Lamp.Name;

        protected override bool AreSame(in LampLight one, in LampLight other) => one.Scene == other.Scene && one.Name == other.Name;

        protected override (long Since, float Seconds) TimesOf(in SceneLamp step) => (step.Since, step.Lamp.Seconds);

        protected override bool HasRest(in LampLight seen) => seen.Strength > 0;

        protected override LampLight Rest(in LampLight seen, float share) => seen with { Strength = seen.Strength * (1 - share) };

        protected override LampLight? Go(WorldView world, in LampLight? from, in SceneLamp step, float share)
        {
            StepLamp lamp = step.Lamp;
            if (lamp.At is null)
            {
                return from is { } goesOut ? goesOut with { Strength = goesOut.Strength * (1 - share) } : null;
            }
            if (SceneTargets.FindPoint(world, step.At, find) is not { } position)
            {
                return null;
            }
            LampLight to = new(step.Scene, lamp.Name, position, lamp.Color ?? Vector3.One, lamp.Strength, lamp.Range, lamp.CastsShadows);
            // One that is out begins where it is lit.
            return from is not { Strength: > 0 } before ? to with { Strength = to.Strength * share } : to with
            {
                Position = Vector3.Lerp(before.Position, to.Position, share),
                Color = Vector3.Lerp(before.Color, to.Color, share),
                Strength = float.Lerp(before.Strength, to.Strength, share),
                Range = float.Lerp(before.Range, to.Range, share),
            };
        }
    }
}
