// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Narrative.Scenes;
using Ore.Simulation;
using Ore.Simulation.State;

namespace Ore.Presentation.Scenes;

/// <summary>Works out the light that is seen: the usual one, that of a scene, and the ways between them.</summary>
/// <remarks>Within a scene it follows from the state of the world and the usual light alone, so it is the same after a load.</remarks>
public sealed class LightView : IDisposable
{
    // A clock that runs is far below it in each picture, also with a day of half a minute.
    private const double JumpHours = 0.1;

    private readonly ScenesView _scenes;
    private readonly List<SceneLight> _lights = [];
    private EntityId _scene;
    private LightValues _from;
    private LightValues? _last;
    private SceneFlight? _returns;
    private (LightValues From, SceneFlight Flight, float Elapsed)? _return;
    private DefinitionId? _usual;
    private Lighting? _usualLight;
    private double? _hour;
    private LightValues _lastUsual;
    private (LightValues From, float Elapsed)? _usualChange;
    private IDisposable? _listening;

    /// <param name="scenes">The scenes that the player sees.</param>
    public LightView(ScenesView scenes)
    {
        ArgumentNullException.ThrowIfNull(scenes);
        _scenes = scenes;
    }

    /// <summary>For how long the usual light goes over to another one, and one by the hour after a jump of the hour.</summary>
    public float UsualSeconds { get; init; } = 2;

    /// <summary>Begins with the usual light, and listens for scenes that give the view back before they end, in place of the world before, until <see cref="Dispose"/>.</summary>
    public void Attach(World world)
    {
        ArgumentNullException.ThrowIfNull(world);
        Dispose();
        (_scene, _last, _returns, _return, _usualChange) = (default, null, null, null, null);
        _listening = world.Events.Listen<CameraReturned>(happened => _returns = happened.Event.Flight);
    }

    /// <summary>Gives the light that is seen now. Call it once for each picture.</summary>
    /// <param name="world">The world.</param>
    /// <param name="who">A member of the party, or the party.</param>
    /// <param name="own">The light that the game has made, for what no light of the content says.</param>
    /// <param name="usual">The id of the light without a scene, or null for <paramref name="own"/> alone.</param>
    /// <param name="seconds">Since the last call.</param>
    /// <param name="fraction">How far the picture is on its way from the step before the last to the last one, as for bodies.</param>
    /// <param name="hour">The hour from 0 to below 24 for a usual light by the hour, or null for none, in which case <paramref name="own"/> is seen in its place.</param>
    /// <exception cref="ArgumentException">There is no light <paramref name="usual"/>. It is told once, and that of the game is seen.</exception>
    public LightValues Follow(WorldView world, EntityId who, in LightValues own, DefinitionId? usual, float seconds, float fraction = 1, double? hour = null)
    {
        ArgumentNullException.ThrowIfNull(world);
        LightValues without = FollowUsual(own, usual, hour, seconds);
        _scenes.FindLights(world, who, _lights);
        LightValues light = _lights.Count == 0 ? Return(without, seconds) : FollowScene(world, without, fraction);
        _last = light;
        return light;
    }

    /// <summary>Stops listening.</summary>
    public void Dispose()
    {
        _listening?.Dispose();
        _listening = null;
    }

    private LightValues FollowUsual(in LightValues own, DefinitionId? usual, double? hour, float seconds)
    {
        if (usual != _usual || (_usualLight?.Hours is not null && IsJump(_hour, hour)))
        {
            _usualChange = _last is null ? null : (_lastUsual, 0);
        }
        _hour = hour;
        if (usual != _usual)
        {
            (_usual, _usualLight) = (usual, usual is { } id ? _scenes.FindLight(id) : null);
            if (usual is not null && _usualLight is null)
            {
                throw new ArgumentException($"There is no light '{usual}'.", nameof(usual));
            }
        }
        LightValues to = _usualLight?.Hours is { } hours && hour is { } now ? FindAt(own, hours, now) : own.With(_usualLight);
        if (_usualChange is { } change)
        {
            float elapsed = change.Elapsed + seconds;
            _usualChange = elapsed < UsualSeconds ? change with { Elapsed = elapsed } : null;
            to = _usualChange is null ? to : change.From.Toward(to, elapsed / UsualSeconds);
        }
        return _lastUsual = to;
    }

    private static bool IsJump(double? from, double? to) =>
        from is { } last && to is { } now ? Math.Min(HoursBetween(last, now), HoursBetween(now, last)) > JumpHours : from is null != to is null;

    private static double HoursBetween(double from, double to) => to >= from ? to - from : to - from + 24;

    private static LightValues FindAt(in LightValues own, IReadOnlyList<HourLight> hours, double hour)
    {
        // Before the first entry of a day, the last one of the day before counts.
        int before = hours.Count - 1;
        for (int index = 0; index < hours.Count && hours[index].At <= hour; index++)
        {
            before = index;
        }
        HourLight from = hours[before];
        HourLight to = hours[(before + 1) % hours.Count];
        LightValues light = own.With(from.Light.Definition);
        return from == to ? light : light.Toward(own.With(to.Light.Definition), (float)(HoursBetween(from.At, hour) / HoursBetween(from.At, to.At)));
    }

    private LightValues FollowScene(WorldView world, in LightValues without, float fraction)
    {
        if (_lights[0].Scene != _scene)
        {
            (_scene, _from) = (_lights[0].Scene, _last ?? without);
        }
        LightValues light = _from;
        for (int index = 0; index < _lights.Count; index++)
        {
            SceneLight one = _lights[index];
            // One before the last is where it was when the next began.
            float elapsed = index == _lights.Count - 1 ? ScenesView.SecondsSince(world, one.Since, fraction) : (float)(_lights[index + 1].Since - one.Since) / world.TicksPerSecond;
            light = light.Toward(without.With(one.Lighting, one.SunFrom), ScenesView.ShareOf(one.Change, elapsed));
        }
        (_return, _returns) = (null, _lights[^1].Returns);
        return light;
    }

    private LightValues Return(in LightValues without, float seconds)
    {
        if (_scene != default && _last is { } last && _returns is { } flight)
        {
            _return = (last, flight, 0);
        }
        (_scene, _returns) = (default, null);
        if (_return is not { } way)
        {
            return without;
        }
        float elapsed = way.Elapsed + seconds;
        _return = elapsed < way.Flight.Seconds ? way with { Elapsed = elapsed } : null;
        return _return is null ? without : way.From.Toward(without, way.Flight.Easing.Ease(elapsed / way.Flight.Seconds));
    }
}
