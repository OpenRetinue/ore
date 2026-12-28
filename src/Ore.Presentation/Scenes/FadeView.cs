// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Narrative.Scenes;
using Ore.Simulation;
using Ore.Simulation.State;

namespace Ore.Presentation.Scenes;

/// <summary>A colour that lies over the picture.</summary>
/// <param name="Color">Red, green and blue from 0 to 1.</param>
/// <param name="Strength">From 0 for nothing to 1 for the colour alone.</param>
public readonly record struct PictureFade(Vector3 Color, float Strength)
{
    /// <summary>The fade on its way to another one, or to none with null.</summary>
    internal PictureFade Toward(Vector3? color, float share)
    {
        float strength = float.Lerp(Strength, color is null ? 0 : 1, share);
        return new(Strength == 0 || color is null ? color ?? Color : Vector3.Lerp(Color, color.Value, share), strength);
    }
}

/// <summary>Works out the fade that a scene has laid over the picture, and takes away what is left of it once no scene has one.</summary>
/// <remarks>Within a scene it follows from the state of the world alone, so it is the same after a load.</remarks>
public sealed class FadeView
{
    /// <summary>For how long at most a fade is seen after its scene.</summary>
    internal const float RestSeconds = 0.5f;

    // It lies whole for so long, so that nothing is seen before a scene that comes right after. A fade that had no longer to go counts as done.
    private const float HoldSeconds = 0.1f;

    private readonly ScenesView _scenes;
    private readonly List<SceneFade> _fades = [];
    private EntityId _scene;
    private PictureFade _from;
    private PictureFade _last;
    private PictureFade _rest;
    private float _restSeconds;

    /// <param name="scenes">The scenes that the player sees.</param>
    public FadeView(ScenesView scenes)
    {
        ArgumentNullException.ThrowIfNull(scenes);
        _scenes = scenes;
    }

    /// <summary>Begins without a fade, for another world.</summary>
    public void Clear() => (_scene, _from, _last, _rest) = (default, default, default, default);

    /// <summary>Gives the fade that is seen now. Call it once for each picture.</summary>
    /// <param name="world">The world.</param>
    /// <param name="who">A member of the party, or the party.</param>
    /// <param name="seconds">Since the last call, as the player counts them.</param>
    /// <param name="fraction">How far the picture is on its way from the step before the last to the last one, as for bodies.</param>
    public PictureFade Follow(WorldView world, EntityId who, float seconds, float fraction = 1)
    {
        ArgumentNullException.ThrowIfNull(world);
        _scenes.FindFades(world, who, _fades);
        if (_fades.Count == 0)
        {
            return _last = Rest(seconds);
        }
        if (_fades[0].Scene != _scene)
        {
            // Another scene can take over in the same step, or once the rest is on its way.
            (_scene, _from) = (_fades[0].Scene, _scene == default ? _last : _rest);
        }
        // The scene can end with the step in which the fade does, so its last picture is a step short of it.
        float nearly = Math.Max(HoldSeconds, 1.5f / world.TicksPerSecond);
        PictureFade fade = _from;
        for (int index = 0; index < _fades.Count; index++)
        {
            SceneFade one = _fades[index];
            // One before the last is where it was when the next began.
            float elapsed = index == _fades.Count - 1 ? ScenesView.SecondsSince(world, one.Since, fraction) : (float)(_fades[index + 1].Since - one.Since) / world.TicksPerSecond;
            float share = ScenesView.ShareOf(one.Change, elapsed);
            _rest = fade.Toward(one.Color, one.Change.Seconds - elapsed <= nearly ? 1 : share);
            fade = fade.Toward(one.Color, share);
        }
        _restSeconds = 0;
        return _last = fade;
    }

    private PictureFade Rest(float seconds)
    {
        _scene = default;
        if (_rest.Strength == 0)
        {
            return default;
        }
        _restSeconds += seconds;
        float left = 1 - ((_restSeconds - HoldSeconds) / (RestSeconds - HoldSeconds));
        if (left <= 0)
        {
            _rest = default;
            return default;
        }
        return _rest with { Strength = _rest.Strength * Math.Min(1, left) };
    }
}
