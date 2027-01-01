// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

#nullable enable

using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Ore.Presentation.Maps;
using Ore.Simulation.Exploration;

namespace Ore.Godot;

/// <summary>
/// Draws the floors of a <see cref="MapGround"/> as a map, with its middle in the middle of this control. Icons, a frame and what a click does are the game's: lay them over it, at the points
/// that <see cref="MapProjection.ToMap"/> gives from the middle. To cut the map to another shape than a rectangle, make it the child of a control with
/// <see cref="CanvasItem.ClipChildren"/>.
/// </summary>
/// <remarks>Set the projection as often as it changes, such as in each frame. That costs little, since nothing is drawn anew.</remarks>
public sealed partial class MapView : Control
{
    private sealed class Shown(MapFloor floor)
    {
        public MapFloor Floor { get; } = floor;

        public ShaderMaterial? Ground { get; set; }

        public ShaderMaterial? Pictures { get; set; }

        public List<MeshInstance2D> Grounds { get; } = [];

        public Dictionary<MapFloor.Picture, MeshInstance2D> Laid { get; } = [];
    }

    private readonly MapGround _ground;
    private readonly Node2D _world = new();
    private readonly Node2D _grounds = new();
    private readonly Node2D _pictures = new();
    private readonly List<Shown> _shown = [];

    // Of the children of _pictures, from below to above.
    private readonly List<MapPicture> _laid = [];

    /// <param name="ground">What it draws, which is in the tree.</param>
    public MapView(MapGround ground)
    {
        ArgumentNullException.ThrowIfNull(ground);
        _ground = ground;
        ClipContents = true;
        MouseFilter = MouseFilterEnum.Ignore;
        ProcessMode = ProcessModeEnum.Always;
        TextureFilter = TextureFilterEnum.LinearWithMipmaps;
        AddChild(_world);
        _world.AddChild(_grounds);
        _world.AddChild(_pictures);
        Resized += Place;
    }

    /// <summary>What the map looks at, how it is turned and its zoom.</summary>
    public MapProjection Projection
    {
        get;
        set
        {
            if (field != value)
            {
                field = value;
                Place();
            }
        }
    } = new(default, MathF.PI, 4);

    /// <summary>The floors that it shows, such as that of whoever is led and those beside it. <see cref="ExploredRegions.TryFindLayer"/> finds the floor of a place.</summary>
    /// <exception cref="ArgumentException">There is no such floor.</exception>
    public IReadOnlyList<ExploredLayer> Layers
    {
        get;
        set
        {
            ArgumentNullException.ThrowIfNull(value);
            if (field.SequenceEqual(value))
            {
                return;
            }
            field = [.. value];
            if (IsInsideTree())
            {
                ShowLayers(field);
            }
        }
    } = [];

    /// <summary>The colours and what is drawn.</summary>
    public MapStyle Style
    {
        get;
        set
        {
            ArgumentNullException.ThrowIfNull(value);
            field = value;
            foreach (Shown shown in _shown)
            {
                Apply(shown);
            }
        }
    } = new();

    public override void _EnterTree() => ShowLayers(Layers);

    public override void _ExitTree() => ShowLayers([]);

    public override void _Process(double delta)
    {
        foreach (Shown shown in _shown)
        {
            // Without it the whole floor would be seen for a moment.
            if (shown.Floor.Degrees is null)
            {
                continue;
            }
            if (shown.Ground is null)
            {
                (shown.Ground, shown.Pictures) = (new(), new());
                Apply(shown);
            }
            while (shown.Grounds.Count < shown.Floor.Meshes.Count)
            {
                MeshInstance2D ground = new() { Mesh = shown.Floor.Meshes[shown.Grounds.Count], Material = shown.Ground, Visible = Style.ShowsGround };
                shown.Grounds.Add(ground);
                _grounds.AddChild(ground);
            }
            foreach (MapFloor.Picture picture in shown.Floor.Pictures)
            {
                if (picture is { Texture: { } texture, Mesh: { } mesh } && !shown.Laid.ContainsKey(picture))
                {
                    MeshInstance2D node = new() { Mesh = mesh, Texture = texture, Material = shown.Pictures };
                    shown.Laid.Add(picture, node);
                    Lay(node, picture.Made);
                }
            }
        }
    }

    private void ShowLayers(IReadOnlyList<ExploredLayer> layers)
    {
        // What stays is used on, so that nothing of it is loaded again.
        List<MapFloor> wanted = [.. layers.Distinct().Select(layer => _ground.Use(layer))];
        for (int index = _shown.Count - 1; index >= 0; index--)
        {
            Shown shown = _shown[index];
            _ground.Release(shown.Floor);
            if (!wanted.Remove(shown.Floor))
            {
                _shown.RemoveAt(index);
                TakeAway(shown);
            }
        }
        foreach (MapFloor floor in wanted)
        {
            _shown.Add(new(floor));
        }
    }

    private void TakeAway(Shown shown)
    {
        foreach (MeshInstance2D ground in shown.Grounds)
        {
            ground.Free();
        }
        foreach (MeshInstance2D picture in shown.Laid.Values)
        {
            _laid.RemoveAt(picture.GetIndex());
            picture.Free();
        }
        shown.Ground?.Dispose();
        shown.Pictures?.Dispose();
    }

    private void Lay(MeshInstance2D node, MapPicture picture)
    {
        int above = _laid.FindIndex(other => other.Order > picture.Order || (other.Order == picture.Order && string.CompareOrdinal(other.Id.Value, picture.Id.Value) > 0));
        int at = above < 0 ? _laid.Count : above;
        _laid.Insert(at, picture);
        _pictures.AddChild(node);
        _pictures.MoveChild(node, at);
    }

    private void Apply(Shown shown)
    {
        foreach (MeshInstance2D ground in shown.Grounds)
        {
            ground.Visible = Style.ShowsGround;
        }
        if (shown.Ground is null || shown.Pictures is null)
        {
            return;
        }
        Rect2 rect = shown.Floor.Rect;
        Shader shader = Style.Shader ?? ResourceFetching.Load<Shader>("res://addons/ore/Maps/map.gdshader")!;
        foreach (ShaderMaterial material in (ReadOnlySpan<ShaderMaterial>)[shown.Ground, shown.Pictures])
        {
            material.Shader = shader;
            material.SetShaderParameter("degrees", shown.Floor.Degrees!);
            material.SetShaderParameter("squares", new Vector4(rect.Position.X, rect.Position.Y, rect.Size.X, rect.Size.Y));
            material.SetShaderParameter("ground_color", Style.Ground);
            material.SetShaderParameter("border_color", Style.Border);
            material.SetShaderParameter("border_pixels", Style.BorderPixels);
            material.SetShaderParameter("unexplored_opacity", Style.UnexploredOpacity);
        }
        GC.KeepAlive(shader);
        shown.Ground.SetShaderParameter("is_ground", true);
    }

    // The same as MapProjection.ToMap for the X and Z of the world.
    private void Place()
    {
        (float sin, float cos) = MathF.SinCos(Projection.Facing);
        float zoom = Projection.PixelsPerMeter;
        Transform2D turned = new(new Vector2(-cos, -sin) * zoom, new Vector2(sin, -cos) * zoom, Vector2.Zero);
        _world.Transform = turned with { Origin = (Size / 2) - (turned * new Vector2(Projection.Middle.X, Projection.Middle.Z)) };
    }
}
