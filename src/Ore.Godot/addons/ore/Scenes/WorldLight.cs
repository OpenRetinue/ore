// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

#nullable enable

using System;
using Godot;
using Ore.Content;
using Ore.Presentation.Scenes;
using Ore.Simulation;
using Ore.Simulation.State;

namespace Ore.Godot;

/// <summary>Writes the usual light and that of scenes to the sun and the environment of the game. As it leaves the tree, both are again as it found them in its first frame.</summary>
public sealed partial class WorldLight : Node
{
    private readonly WorldHost _host;
    private readonly ScenesView _scenes;
    private readonly Func<WorldView, EntityId> _findViewer;
    private readonly LightView _view;
    private FrameFraction _fraction;
    private Before? _before;
    private LightValues _written;
    private bool _hasPreparedFog;

    /// <param name="host">Which shows the world.</param>
    /// <param name="scenes">The scenes that the player sees.</param>
    /// <param name="findViewer">Finds whose camera the picture is that of, such as the party of the player.</param>
    /// <param name="usualSeconds">For how long the usual light goes over to another one.</param>
    public WorldLight(WorldHost host, ScenesView scenes, Func<WorldView, EntityId> findViewer, float usualSeconds = 2)
    {
        ArgumentNullException.ThrowIfNull(host);
        ArgumentNullException.ThrowIfNull(findViewer);
        (_host, _scenes, _view, _findViewer) = (host, scenes, new LightView(scenes) { UsualSeconds = usualSeconds }, findViewer);
    }

    /// <summary>The light of the game that comes from one side, or null for none.</summary>
    public DirectionalLight3D? Sun { get; init; }

    /// <summary>The environment of the game, or null for none.</summary>
    public global::Godot.Environment? Environment { get; init; }

    /// <summary>Finds the id of the light without a scene, in each frame, such as by the region of the party. Without it and for null, it is what the game has made.</summary>
    public Func<World, DefinitionId?>? Usual { get; init; }

    /// <summary>Finds the hour for a usual light by the hour, in each frame: from 0 to below 24, or null for none. Without it and for null, such a light is what the game has made.</summary>
    public Func<World, double?>? Hour { get; init; }

    // The light that the game has made, and what only Godot knows of it.
    private readonly record struct Before(LightValues Values, Basis SunBasis, PhysicsInterpolationModeEnum SunInterpolation, bool HasFog, float FogDensity, global::Godot.Environment.FogModeEnum FogMode, float FogBegin, float FogEnd);

    public override void _EnterTree()
    {
        _host.WorldShown += _view.Attach;
        if (_host.World is { } world)
        {
            _view.Attach(world);
        }
    }

    public override void _ExitTree()
    {
        _host.WorldShown -= _view.Attach;
        _view.Dispose();
        if (_before is { } before)
        {
            GiveBack(before);
            _before = null;
        }
    }

    public override void _Process(double delta)
    {
        if (_host.World is not { } world)
        {
            return;
        }
        LightValues own = (_before ??= Read()).Values;
        WorldView view = world.View;
        LightValues light = _view.Follow(view, _findViewer(view), own, Usual?.Invoke(world), (float)delta, _fraction.Follow(view), Hour?.Invoke(world));
        if (!_hasPreparedFog && GetViewport().GetCamera3D() is not null)
        {
            _hasPreparedFog = true;
            if (_scenes.HasFogOfKind(withEnds: own.FogEnds is null))
            {
                // Godot compiles for the other kind of fog when it first draws it. So one picture has that kind, unseen.
                light = light with { FogDensity = 0, FogEnds = own.FogEnds is null ? (0, 1) : null };
            }
        }
        Write(light);
    }

    private Before Read()
    {
        LightValues values = new() { SunFrom = System.Numerics.Vector3.UnitY };
        DirectionalLight3D? sun = IsInstanceValid(Sun) ? Sun : null;
        if (sun is not null)
        {
            values = values with { SunFrom = sun.GlobalBasis.Z.Normalized().ToNumerics(), SunColor = ToNumerics(sun.LightColor), SunStrength = sun.LightEnergy };
        }
        if (Environment is { } environment)
        {
            values = values with
            {
                AmbientColor = ToNumerics(environment.AmbientLightColor),
                AmbientStrength = environment.AmbientLightEnergy,
                BackgroundColor = ToNumerics(environment.BackgroundColor),
                BackgroundStrength = environment.BackgroundEnergyMultiplier,
                FogColor = ToNumerics(environment.FogLightColor),
                FogDensity = environment.FogEnabled ? environment.FogDensity : 0,
                FogEnds = environment.FogMode == global::Godot.Environment.FogModeEnum.Depth ? (environment.FogDepthBegin, environment.FogDepthEnd) : null,
                Exposure = environment.TonemapExposure,
            };
        }
        Before before = new(values, sun?.Basis ?? default, sun?.PhysicsInterpolationMode ?? default, Environment?.FogEnabled == true, Environment?.FogDensity ?? 0,
            Environment?.FogMode ?? default, Environment?.FogDepthBegin ?? 0, Environment?.FogDepthEnd ?? 0);
        if (sun is not null)
        {
            // It turns in each frame by itself.
            sun.PhysicsInterpolationMode = PhysicsInterpolationModeEnum.Off;
        }
        if (_scenes.HasFog && Environment is { FogEnabled: false } clear)
        {
            // Godot compiles its shaders anew when fog is switched on, which takes some 40 ms. So that comes with the first frame, and later only the density changes.
            clear.FogDensity = 0;
            clear.FogEnabled = true;
        }
        _written = values;
        return before;
    }

    private void Write(in LightValues light)
    {
        if (light == _written)
        {
            return;
        }
        if (IsInstanceValid(Sun))
        {
            if (light.SunFrom != _written.SunFrom)
            {
                Vector3 from = light.SunFrom.ToGodot();
                Sun!.GlobalBasis = Basis.LookingAt(-from, Mathf.Abs(from.Y) > 0.99f ? Vector3.Back : Vector3.Up);
            }
            if (light.SunColor != _written.SunColor)
            {
                Sun!.LightColor = ToGodot(light.SunColor);
            }
            if (light.SunStrength != _written.SunStrength)
            {
                Sun!.LightEnergy = light.SunStrength;
            }
        }
        if (Environment is { } environment)
        {
            WriteTo(environment, light, _written);
        }
        _written = light;
    }

    private static void WriteTo(global::Godot.Environment environment, in LightValues light, in LightValues written)
    {
        if (light.AmbientColor != written.AmbientColor)
        {
            environment.AmbientLightColor = ToGodot(light.AmbientColor);
        }
        if (light.AmbientStrength != written.AmbientStrength)
        {
            environment.AmbientLightEnergy = light.AmbientStrength;
        }
        if (light.BackgroundColor != written.BackgroundColor)
        {
            environment.BackgroundColor = ToGodot(light.BackgroundColor);
        }
        if (light.BackgroundStrength != written.BackgroundStrength)
        {
            environment.BackgroundEnergyMultiplier = light.BackgroundStrength;
        }
        if (light.FogColor != written.FogColor)
        {
            environment.FogLightColor = ToGodot(light.FogColor);
        }
        if (light.FogEnds != written.FogEnds)
        {
            // It sets the density too.
            environment.FogMode = light.FogEnds is null ? global::Godot.Environment.FogModeEnum.Exponential : global::Godot.Environment.FogModeEnum.Depth;
            if (light.FogEnds is { } ends)
            {
                (environment.FogDepthBegin, environment.FogDepthEnd) = ends;
            }
        }
        if (light.FogDensity != written.FogDensity || light.FogEnds != written.FogEnds)
        {
            environment.FogDensity = light.FogDensity;
            environment.FogEnabled |= light.FogDensity > 0;
        }
        if (light.Exposure != written.Exposure)
        {
            environment.TonemapExposure = light.Exposure;
        }
    }

    private void GiveBack(in Before before)
    {
        Write(before.Values);
        if (IsInstanceValid(Sun))
        {
            Sun!.Basis = before.SunBasis;
            Sun.PhysicsInterpolationMode = before.SunInterpolation;
        }
        if (Environment is { } environment)
        {
            (environment.FogMode, environment.FogDepthBegin, environment.FogDepthEnd) = (before.FogMode, before.FogBegin, before.FogEnd);
            environment.FogDensity = before.FogDensity;
            environment.FogEnabled = before.HasFog;
        }
    }

    private static System.Numerics.Vector3 ToNumerics(Color color) => new(color.R, color.G, color.B);

    private static Color ToGodot(System.Numerics.Vector3 color) => new(color.X, color.Y, color.Z);
}
