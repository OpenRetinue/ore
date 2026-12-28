// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

#nullable enable

using System;
using System.Collections.Generic;
using Godot;
using Ore.Presentation.Bodies;
using Ore.Presentation.Scenes;
using Ore.Simulation;

namespace Ore.Godot;

/// <summary>Lights the lamps of scenes: at a place, or at a bone or a prop with which each goes along.</summary>
public sealed partial class SceneLamps : Node3D
{
    // After the props, on which a lamp can hang.
    private const int Priority = SceneProps.Priority + 1;

    private readonly WorldHost _host;
    private readonly ScenesView _scenes;
    private readonly LampsView _view;
    private readonly List<LampLight> _found = [];
    private readonly List<OmniLight3D> _lights = [];
    private FrameFraction _fraction;
    private bool _hasLamps;
    private int _framesToPrepare = 3;

    /// <param name="host">Which shows the world.</param>
    /// <param name="scenes">The scenes of the game.</param>
    /// <param name="models">The models of the bodies, which know where a bone is drawn, and with <see cref="BodyModels.Props"/> where a prop is.</param>
    public SceneLamps(WorldHost host, ScenesView scenes, BodyModels models)
        : this(host, scenes, models is null ? throw new ArgumentNullException(nameof(models)) : target => models.FindPoint(target))
    {
    }

    /// <param name="host">Which shows the world.</param>
    /// <param name="scenes">The scenes of the game.</param>
    /// <param name="findPoint">Finds where a target is drawn, in world space, or gives null if it is not to be seen. For bodies that <see cref="BodyModels"/> draws, and for props,
    /// <see cref="BodyModels.FindPoint"/> does it.</param>
    public SceneLamps(WorldHost host, ScenesView scenes, Func<BodyTarget, System.Numerics.Vector3?> findPoint)
    {
        ArgumentNullException.ThrowIfNull(host);
        ArgumentNullException.ThrowIfNull(scenes);
        ArgumentNullException.ThrowIfNull(findPoint);
        (_host, _scenes, _view) = (host, scenes, new LampsView(scenes, findPoint));
        ProcessPriority = Priority;
    }

    public override void _EnterTree() => _host.WorldShown += Clear;

    public override void _ExitTree() => _host.WorldShown -= Clear;

    public override void _Ready() => _hasLamps = _scenes.HasLamps();

    public override void _Process(double delta)
    {
        if (!_hasLamps || _host.World is not { } world)
        {
            return;
        }
        _view.Follow(world.View, _found, (float)delta, _fraction.Follow(world.View));
        Prepare();
        for (int index = 0; index < _found.Count; index++)
        {
            if (index == _lights.Count)
            {
                _lights.Add(MakeLight());
            }
            Show(_lights[index], _found[index]);
        }
        for (int index = _found.Count; index < _lights.Count; index++)
        {
            _lights[index].Visible = false;
        }
    }

    // The renderer compiles what it needs for a lamp, and for a shadow of one, when it first draws it. So one of each that nobody notices is in the first pictures.
    private void Prepare()
    {
        if (_framesToPrepare > 0 && GetViewport().GetCamera3D() is { } camera)
        {
            _framesToPrepare--;
            System.Numerics.Vector3 before = (camera.GlobalPosition - camera.GlobalBasis.Z).ToNumerics();
            LampLight unnoticed = new(default, "", before, System.Numerics.Vector3.One, 1e-4f, 0.01f, CastsShadows: false);
            _found.Add(unnoticed);
            if (_scenes.HasLamps(castingShadows: true))
            {
                _found.Add(unnoticed with { CastsShadows = true });
            }
        }
    }

    private static void Show(OmniLight3D light, in LampLight lamp)
    {
        light.Visible = lamp.Strength > 0;
        if (light.Visible)
        {
            light.Position = lamp.Position.ToGodot();
            light.LightColor = new Color(lamp.Color.X, lamp.Color.Y, lamp.Color.Z);
            light.LightEnergy = lamp.Strength;
            light.OmniRange = lamp.Range;
            light.ShadowEnabled = lamp.CastsShadows;
        }
    }

    private OmniLight3D MakeLight()
    {
        // It is drawn between two steps here.
        OmniLight3D light = new() { PhysicsInterpolationMode = PhysicsInterpolationModeEnum.Off, TopLevel = true, Visible = false };
        AddChild(light);
        return light;
    }

    private void Clear(World world) => _view.Clear();
}
