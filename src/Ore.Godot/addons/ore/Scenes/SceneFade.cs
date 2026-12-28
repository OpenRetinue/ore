// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

#nullable enable

using System;
using Godot;
using Ore.Presentation.Scenes;
using Ore.Simulation;
using Ore.Simulation.State;

namespace Ore.Godot;

/// <summary>Draws the fades of scenes, over the world and below everything else that is on the screen. Another <see cref="CanvasLayer.Layer"/> changes that.</summary>
public sealed partial class SceneFade : CanvasLayer
{
    private readonly WorldHost _host;
    private readonly Func<WorldView, EntityId> _findViewer;
    private readonly FadeView _view;
    private readonly ColorRect _color = new() { MouseFilter = Control.MouseFilterEnum.Ignore };
    private FrameFraction _fraction;

    /// <param name="host">Which shows the world.</param>
    /// <param name="scenes">The scenes that the player sees.</param>
    /// <param name="findViewer">Finds whose camera the picture is that of, such as the party of the player.</param>
    public SceneFade(WorldHost host, ScenesView scenes, Func<WorldView, EntityId> findViewer)
    {
        ArgumentNullException.ThrowIfNull(host);
        ArgumentNullException.ThrowIfNull(findViewer);
        (_host, _view, _findViewer) = (host, new FadeView(scenes), findViewer);
        Layer = -1;
        // What is left after a scene goes also in a pause.
        ProcessMode = ProcessModeEnum.Always;
        Visible = false;
        _color.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        AddChild(_color);
    }

    /// <summary>How much of the picture is covered, from 0 to 1, such as for a game that lets a sound go along.</summary>
    public float Strength { get; private set; }

    public override void _EnterTree() => _host.WorldShown += Clear;

    public override void _ExitTree() => _host.WorldShown -= Clear;

    public override void _Process(double delta)
    {
        PictureFade fade = default;
        if (_host.World?.View is { } world)
        {
            fade = _view.Follow(world, _findViewer(world), (float)GameSpeed.ToSecondsOfPlayer(delta), _fraction.Follow(world));
        }
        Strength = fade.Strength;
        Visible = fade.Strength > 0;
        if (Visible)
        {
            _color.Color = new Color(fade.Color.X, fade.Color.Y, fade.Color.Z, fade.Strength);
        }
    }

    private void Clear(World world) => _view.Clear();
}
