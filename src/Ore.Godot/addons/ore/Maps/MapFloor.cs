// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

#nullable enable

using System;
using System.Collections.Generic;
using Godot;
using Ore.Presentation.Maps;
using Ore.Simulation;
using Ore.Simulation.Exploration;
using N = System.Numerics;

namespace Ore.Godot;

/// <summary>What <see cref="MapGround"/> holds of a floor: meshes and pictures in the X and Z of the world, and the image of what is explored.</summary>
internal sealed class MapFloor
{
    /// <summary>A picture made beforehand.</summary>
    public sealed class Picture(MapPicture made)
    {
        public MapPicture Made { get; } = made;

        /// <summary>A rectangle on the ground, once the image is there.</summary>
        public ArrayMesh? Mesh { get; private set; }

        public Texture2D? Texture { get; private set; }

        public bool HasFailed { get; set; }

        public void Take(Texture2D texture)
        {
            Texture = texture;
            // The image goes over the ground as a map does that has its direction up.
            MapProjection upright = new(Made.At, Made.Facing, 1);
            (float x, float y) = (Made.Width / 2, Made.Height / 2);
            Mesh ??= MakeMesh([OnGround(-x, -y), OnGround(x, -y), OnGround(x, y), OnGround(-x, y)], [new(0, 0), new(1, 0), new(1, 1), new(0, 1)], [0, 1, 2, 0, 2, 3]);

            Vector2 OnGround(float right, float down)
            {
                N.Vector3 place = upright.ToWorld(new(right, down), 0);
                return new(place.X, place.Z);
            }
        }

        public void Drop() => Texture = null;
    }

    // The image has a square more on each side, so that the filter finds something beyond the last one.
    private readonly SquareArea _squares;
    private readonly bool[] _hasGround;
    private readonly byte[] _degrees;
    private readonly byte[] _shown;
    private byte[] _read = [];
    private int[] _rim;
    private Image? _image;
    private SquareArea? _new;

    public MapFloor(ExploredRegions explored, ExploredLayer layer)
    {
        Layer = layer;
        SquareArea bounds = explored.GetBounds(layer);
        _squares = new(bounds.MinX - 1, bounds.MinZ - 1, bounds.MaxX + 1, bounds.MaxZ + 1);
        int count = _squares.Width * _squares.Depth;
        (_hasGround, _degrees, _shown) = (new bool[count], new byte[count], new byte[count]);
        // As long as no ground is known, there is some everywhere, so that a picture ends where the squares do.
        for (int row = 1; row < _squares.Depth - 1; row++)
        {
            _hasGround.AsSpan((row * _squares.Width) + 1, bounds.Width).Fill(true);
        }
        _rim = FindRim();
        Rect = new(new Vector2(_squares.MinX, _squares.MinZ) * explored.SquareMeters, new Vector2(_squares.Width, _squares.Depth) * explored.SquareMeters);
        _new = bounds;
    }

    public ExploredLayer Layer { get; }

    /// <summary>The ground that <see cref="Degrees"/> covers, in metres.</summary>
    public Rect2 Rect { get; }

    /// <summary>The ground, one mesh for each region that has some on this floor.</summary>
    public List<ArrayMesh> Meshes { get; } = [];

    public List<Picture> Pictures { get; } = [];

    /// <summary>To which degree each square is explored, or null as long as that was not read.</summary>
    public ImageTexture? Degrees { get; private set; }

    /// <summary>How many views show it.</summary>
    public int Uses { get; set; }

    public void Add(FloorShape shape)
    {
        if (Meshes.Count == 0)
        {
            Array.Clear(_hasGround);
        }
        Meshes.Add(MakeMesh(shape.Points, shape.Offsets, shape.Indices));
        foreach ((int x, int z) in shape.Squares)
        {
            // At the seam of two floors a sliver can reach over the last square, where nothing is ever explored.
            if (x > _squares.MinX && x < _squares.MaxX && z > _squares.MinZ && z < _squares.MaxZ)
            {
                _hasGround[((z - _squares.MinZ) * _squares.Width) + x - _squares.MinX] = true;
            }
        }
        _rim = FindRim();
        _new ??= new(_squares.MinX + 1, _squares.MinZ + 1, _squares.MinX + 1, _squares.MinZ + 1);
    }

    /// <summary>Notes that squares may have changed.</summary>
    public void Note(in SquareArea squares) => _new = _new is not { } before ? squares
        : new(Math.Min(before.MinX, squares.MinX), Math.Min(before.MinZ, squares.MinZ), Math.Max(before.MaxX, squares.MaxX), Math.Max(before.MaxZ, squares.MaxZ));

    public void NoteAll() => Note(new(_squares.MinX + 1, _squares.MinZ + 1, _squares.MaxX - 1, _squares.MaxZ - 1));

    /// <summary>Reads what is new and sends the image again.</summary>
    public void Update(ExploredRegions explored, World world)
    {
        if (_new is not { } squares)
        {
            return;
        }
        _new = null;
        int count = squares.Width * squares.Depth;
        if (_read.Length < count)
        {
            _read = new byte[count];
        }
        explored.CopyDegrees(world.View, Layer, squares, _read);
        for (int row = 0; row < squares.Depth; row++)
        {
            _read.AsSpan(row * squares.Width, squares.Width).CopyTo(_degrees.AsSpan(((squares.MinZ - _squares.MinZ + row) * _squares.Width) + squares.MinX - _squares.MinX));
        }
        FillRim();
        if (_image is null)
        {
            _image = Image.CreateFromData(_squares.Width, _squares.Depth, useMipmaps: false, Image.Format.R8, _shown);
            Degrees = ImageTexture.CreateFromImage(_image);
        }
        else
        {
            _image.SetData(_squares.Width, _squares.Depth, useMipmaps: false, Image.Format.R8, _shown);
            Degrees!.Update(_image);
        }
    }

    /// <summary>What the image has for a square, from 0 to 255.</summary>
    public byte ShownAt(int x, int z) => _shown[((z - _squares.MinZ) * _squares.Width) + x - _squares.MinX];

    public static ArrayMesh MakeMesh(Vector2[] points, Vector2[] offsets, int[] indices)
    {
        // The bindings of Godot hold no argument during a call, so the collector can free one of which that is the last use while the engine reads it (godotengine/godot issue 125198).
        // Those that are left out are made in the binding, where nobody can hold them.
        using global::Godot.Collections.Array arrays = [];
        global::Godot.Collections.Array<global::Godot.Collections.Array> blendShapes = [];
        using global::Godot.Collections.Dictionary levelsOfDetail = [];
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = points;
        arrays[(int)Mesh.ArrayType.TexUV] = offsets;
        arrays[(int)Mesh.ArrayType.Index] = indices;
        ArrayMesh mesh = new();
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays, blendShapes, levelsOfDetail, Mesh.ArrayFormat.FlagUse2DVertices);
        GC.KeepAlive(blendShapes);
        return mesh;
    }

    // Nobody ever sees a square without ground, such as beyond the last piece, and the filter would darken the ground beside it.
    private int[] FindRim()
    {
        List<int> rim = [];
        for (int index = 0; index < _hasGround.Length; index++)
        {
            if (!_hasGround[index] && HasNeighbour(index))
            {
                rim.Add(index);
            }
        }
        return [.. rim];

        bool HasNeighbour(int index)
        {
            (int column, int row) = (index % _squares.Width, index / _squares.Width);
            for (int z = Math.Max(row - 1, 0); z <= Math.Min(row + 1, _squares.Depth - 1); z++)
            {
                for (int x = Math.Max(column - 1, 0); x <= Math.Min(column + 1, _squares.Width - 1); x++)
                {
                    if (_hasGround[(z * _squares.Width) + x])
                    {
                        return true;
                    }
                }
            }
            return false;
        }
    }

    private void FillRim()
    {
        _degrees.CopyTo(_shown, 0);
        foreach (int index in _rim)
        {
            (int column, int row) = (index % _squares.Width, index / _squares.Width);
            byte most = _degrees[index];
            for (int z = Math.Max(row - 1, 0); z <= Math.Min(row + 1, _squares.Depth - 1); z++)
            {
                for (int x = Math.Max(column - 1, 0); x <= Math.Min(column + 1, _squares.Width - 1); x++)
                {
                    int beside = (z * _squares.Width) + x;
                    most = _hasGround[beside] ? Math.Max(most, _degrees[beside]) : most;
                }
            }
            _shown[index] = most;
        }
    }
}
