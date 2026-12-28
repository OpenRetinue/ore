// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

#nullable enable

using System;
using System.Collections.Generic;
using Godot;
using Ore.Presentation.Debugging;
using Ore.Simulation;
using Ore.Simulation.State;

namespace Ore.Godot;

/// <summary>
/// Draws what the engine thinks, for whoever makes a game: paths, volumes, projectiles, regions, and what a game adds. Add it to the tree where it is wanted, and turn
/// on the layers to see. Without the node, or with every layer off, nothing is read and nothing is drawn. It changes nothing in the world.
/// </summary>
/// <remarks>It draws anew after each step of the world that the <see cref="WorldHost"/> shows. Call <see cref="Refresh"/> after a change while the world stands still,
/// such as when another one is selected in a pause.</remarks>
public sealed partial class DebugView : Node3D
{
    private readonly WorldHost _host;
    private readonly DebugDrawing _drawing = new();
    private readonly ImmediateMesh _mesh = new();
    private readonly StandardMaterial3D _material = new()
    {
        ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
        VertexColorUseAsAlbedo = true,
        NoDepthTest = true,
        DisableFog = true,
    };

    private readonly List<Label3D> _labels = [];
    private bool _isEmpty = true;

    /// <param name="host">Which shows the world.</param>
    /// <param name="layers">The layers, in the order in which they are drawn. They are off until <see cref="DebugLayer.IsOn"/> is set.</param>
    public DebugView(WorldHost host, params IReadOnlyList<DebugLayer> layers)
    {
        ArgumentNullException.ThrowIfNull(host);
        ArgumentNullException.ThrowIfNull(layers);
        _host = host;
        Layers = layers;
        // Its lines are given in the coordinates of the world.
        TopLevel = true;
        AddChild(new MeshInstance3D { Mesh = _mesh, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, IgnoreOcclusionCulling = true });
    }

    /// <summary>The layers, to turn on and off.</summary>
    public IReadOnlyList<DebugLayer> Layers { get; }

    /// <summary>Who is looked at, or the default for nobody. Things are shown around them.</summary>
    public EntityId Selected { get; set; }

    /// <summary>What is shown lies around this point while nobody is selected, such as where the camera looks.</summary>
    public Vector3 Around { get; set; }

    /// <summary>How far around things are shown, in metres. The larger, the longer it takes.</summary>
    public float RadiusMeters { get; set; } = 40;

    /// <summary>Whether what lies behind something solid is seen too.</summary>
    public bool IsSeenThroughWalls
    {
        get => _material.NoDepthTest;
        set => _material.NoDepthTest = value;
    }

    public override void _EnterTree()
    {
        _host.Stepped += OnStepped;
        Refresh();
    }

    public override void _ExitTree() => _host.Stepped -= OnStepped;

    /// <summary>Draws anew.</summary>
    public void Refresh()
    {
        _drawing.Clear();
        if (_host.World is { } world)
        {
            WorldView view = world.View;
            System.Numerics.Vector3 around = view.Exists(Selected) && view.TryGetPlace(Selected, out Navigation.NavigationPlace place)
                ? place.Position : Around.ToNumerics();
            DebugFocus focus = new(Selected, around, RadiusMeters);
            foreach (DebugLayer layer in Layers)
            {
                if (layer.IsOn)
                {
                    layer.Draw(view, focus, _drawing);
                }
            }
        }
        Show();
    }

    private void OnStepped(World world) => Refresh();

    private new void Show()
    {
        if (_drawing.Lines.Count > 0 || !_isEmpty)
        {
            _mesh.ClearSurfaces();
        }
        _isEmpty = _drawing.Lines.Count == 0;
        if (!_isEmpty)
        {
            _mesh.SurfaceBegin(Mesh.PrimitiveType.Lines, _material);
            foreach (DebugLine line in _drawing.Lines)
            {
                _mesh.SurfaceSetColor(ColorOf(line.Color));
                _mesh.SurfaceAddVertex(line.From.ToGodot());
                _mesh.SurfaceAddVertex(line.To.ToGodot());
            }
            _mesh.SurfaceEnd();
        }
        for (int index = 0; index < Math.Max(_labels.Count, _drawing.Texts.Count); index++)
        {
            if (index == _labels.Count)
            {
                Label3D made = new() { Billboard = BaseMaterial3D.BillboardModeEnum.Enabled, NoDepthTest = true, FixedSize = true, PixelSize = 0.001f, OutlineSize = 8, VerticalAlignment = VerticalAlignment.Bottom };
                _labels.Add(made);
                AddChild(made);
            }
            Label3D label = _labels[index];
            label.Visible = index < _drawing.Texts.Count;
            if (label.Visible)
            {
                DebugText text = _drawing.Texts[index];
                (label.Position, label.Text, label.Modulate) = (text.At.ToGodot(), text.Text, ColorOf(text.Color));
            }
        }
    }

    private static Color ColorOf(DebugColor color) => new(color.Red, color.Green, color.Blue);
}
