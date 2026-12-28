// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using BepuPhysics;
using BepuPhysics.Collidables;
using BepuUtilities.Memory;

namespace Ore.Physics.Bepu;

/// <summary>A piece of solid ground, which any thread can make while a ground is in use, to be added by
/// <see cref="BepuSolidGround.Add(ulong, BepuGroundPiece, Vector3, Quaternion)"/>. Its memory is outside the managed heap. While it is part of a ground, that
/// frees it. At any other time whoever has it disposes of it, on any thread.</summary>
public sealed class BepuGroundPiece : IDisposable
{
    // Of its own, since a pool is for one thread at a time, and with small blocks, since a level can have hundreds of small pieces.
    private readonly BufferPool _pool = NewPool();
    private readonly BoundingBox _bounds;
    private int _isDisposed;

    /// <param name="vertices">In metres, from the position of the piece.</param>
    /// <param name="triangles">Three indices of vertices for each triangle, counter-clockwise when seen from the side that can be stood on.</param>
    public BepuGroundPiece(ReadOnlySpan<Vector3> vertices, ReadOnlySpan<int> triangles)
    {
        if (triangles.IsEmpty || triangles.Length % 3 != 0)
        {
            throw new ArgumentException("A piece of ground needs triangles with three corners each.", nameof(triangles));
        }
        foreach (int index in triangles)
        {
            if ((uint)index >= (uint)vertices.Length || !BepuSolidGround.IsFinite(vertices[index]))
            {
                throw new ArgumentException($"Corner {index} is missing or not finite.", nameof(triangles));
            }
        }
        // Building a mesh takes about as much memory again, which goes with this pool. What it made is copied as it is.
        BufferPool scratch = NewPool();
        try
        {
            // Bepu loses the tree of a mesh with a single triangle when it is copied, so that one is there twice.
            int count = triangles.Length / 3;
            scratch.Take(Math.Max(count, 2), out Buffer<Triangle> corners);
            Vector3 min = vertices[triangles[0]];
            Vector3 max = min;
            for (int i = 0; i < count; i++)
            {
                Vector3 a = vertices[triangles[i * 3]];
                Vector3 b = vertices[triangles[(i * 3) + 1]];
                Vector3 c = vertices[triangles[(i * 3) + 2]];
                // Bepu sees the front of a triangle that is wound clockwise.
                corners[i] = new(a, c, b);
                min = Vector3.Min(min, Vector3.Min(a, Vector3.Min(b, c)));
                max = Vector3.Max(max, Vector3.Max(a, Vector3.Max(b, c)));
            }
            if (count == 1)
            {
                corners[1] = corners[0];
            }
            _bounds = new(min, max);
            Mesh built = new(corners, Vector3.One, scratch);
            scratch.Take(built.GetSerializedByteCount(), out Buffer<byte> bytes);
            built.Serialize(bytes);
            Mesh = new Mesh(bytes, _pool);
        }
        finally
        {
            scratch.Clear();
        }
    }

    /// <summary>The triangles, with their front to the side that can be stood on.</summary>
    internal Mesh Mesh { get; }

    internal bool IsAdded { get; set; }

    /// <summary>Frees its memory. A second call does nothing.</summary>
    /// <exception cref="InvalidOperationException">It is part of a ground, which frees it when it is removed.</exception>
    public void Dispose()
    {
        if (IsAdded)
        {
            throw new InvalidOperationException("The piece is part of a ground. Remove it there.");
        }
        Free();
    }

    /// <summary>A box in world coordinates that holds the piece. For one that is turned it can be larger than needed: to go through all triangles again takes
    /// milliseconds.</summary>
    internal BoundingBox GetBounds(in RigidPose pose)
    {
        Vector3 half = (_bounds.Max - _bounds.Min) / 2;
        Vector3 center = pose.Position + Vector3.Transform(_bounds.Min + half, pose.Orientation);
        half = Turn(half, pose.Orientation);
        // What rounding can take away.
        half += (Vector3.Abs(center) + half + Vector3.One) * 1e-5f;
        return new(center - half, center + half);
    }

    /// <summary>Half the size of the box along the axes that holds a turned one.</summary>
    internal static Vector3 Turn(Vector3 half, Quaternion orientation) =>
        Vector3.Abs(Vector3.Transform(new Vector3(half.X, 0, 0), orientation)) + Vector3.Abs(Vector3.Transform(new Vector3(0, half.Y, 0), orientation))
        + Vector3.Abs(Vector3.Transform(new Vector3(0, 0, half.Z), orientation));

    internal void Free()
    {
        IsAdded = false;
        // The part of a region may do so on a worker and the loader on the main thread.
        if (Interlocked.Exchange(ref _isDisposed, 1) == 0)
        {
            _pool.Clear();
        }
    }

    internal void ThrowIfItCannotBeAdded()
    {
        ObjectDisposedException.ThrowIf(_isDisposed != 0, this);
        if (IsAdded)
        {
            throw new ArgumentException("The piece is part of a ground already.");
        }
    }

    private static BufferPool NewPool() => new(minimumBlockAllocationSize: 1024, expectedPooledResourceCount: 1);
}
