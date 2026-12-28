// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Diagnostics.CodeAnalysis;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using BepuPhysics;
using BepuPhysics.Collidables;
using BepuUtilities.Memory;
using Ore.Physics.Tumbling;

namespace Ore.Physics.Bepu;

/// <summary>Solid ground made of pieces, each a mesh of triangles. It is for one thread at a time. The time to add a large piece goes into making it, so a game that
/// loads a region makes a <see cref="BepuGroundPiece"/> on a worker.</summary>
public sealed class BepuSolidGround : ISolidGround, IDisposable
{
    // A ray through a corner or an edge can miss every triangle there, so a second one goes beside it. Its direction
    // is unlikely to be that of an edge.
    private const float Aside = 0.001f;
    private const float SameHit = 0.01f;

    private static readonly Vector3 Skew = Vector3.Normalize(new(0.537f, 0.311f, 0.784f));

    private readonly BufferPool _pool = new();
    private readonly Simulation _world;
    private readonly BepuTumble _tumble = new();
    private readonly Dictionary<ulong, StaticHandle> _pieces = [];
    private readonly Dictionary<StaticHandle, ulong> _keys = [];
    private readonly List<ulong> _sortedKeys = [];

    private readonly Dictionary<ulong, BepuGroundPiece> _shapes = [];
    private readonly Dictionary<ulong, (BepuGroundPiece Piece, RigidPose Pose)> _away = [];

    // The version with which each piece came or was moved last, and the one with which it came.
    private readonly Dictionary<ulong, int> _changedAt = [];
    private readonly Dictionary<ulong, int> _addedAt = [];

    private bool _isDisposed;

    /// <summary>Grows with each change of the pieces, so that a world that shares them knows when to share them again.</summary>
    internal int Version { get; private set; }

    /// <summary>Makes ground without any piece. Add pieces with <see cref="Add(ulong, BepuGroundPiece, Vector3, Quaternion)"/>.</summary>
    public BepuSolidGround()
    {
        _world = BepuTumble.MakeWorld(_pool, _tumble);
    }

    /// <summary>Makes a piece of ground and adds it.</summary>
    /// <param name="key">A key that no other piece has.</param>
    /// <param name="vertices">In metres, from the position of the piece.</param>
    /// <param name="triangles">
    /// Three indices of vertices for each triangle, counter-clockwise when seen from the side that can be stood on.
    /// </param>
    /// <param name="position">Where the piece is.</param>
    /// <param name="orientation">How the piece is turned.</param>
    public void Add(
        ulong key, ReadOnlySpan<Vector3> vertices, ReadOnlySpan<int> triangles, Vector3 position, Quaternion orientation)
    {
        ObjectDisposedException.ThrowIf(_isDisposed, this);
        BepuGroundPiece piece = new(vertices, triangles);
        try
        {
            Add(key, piece, position, orientation);
        }
        catch
        {
            piece.Free();
            throw;
        }
    }

    /// <summary>Adds a piece of ground that was made ahead. From then on its memory is that of the ground.</summary>
    /// <param name="key">A key that no other piece has.</param>
    /// <param name="piece">One that is part of no ground.</param>
    /// <param name="position">Where the piece is.</param>
    /// <param name="orientation">How the piece is turned.</param>
    public void Add(ulong key, BepuGroundPiece piece, Vector3 position, Quaternion orientation)
    {
        ObjectDisposedException.ThrowIf(_isDisposed, this);
        ArgumentNullException.ThrowIfNull(piece);
        piece.ThrowIfItCannotBeAdded();
        if (_pieces.ContainsKey(key) || _away.ContainsKey(key))
        {
            throw new ArgumentException($"There is a piece with key {key} already.", nameof(key));
        }
        PutThere(key, piece, PoseOf(position, orientation));
        piece.IsAdded = true;
    }

    private void PutThere(ulong key, BepuGroundPiece piece, in RigidPose pose)
    {
        StaticHandle handle = AddTo(_world, piece, pose);
        _pieces.Add(key, handle);
        _keys.Add(handle, key);
        _shapes.Add(key, piece);
        _changedAt.Add(key, ++Version);
        _addedAt.Add(key, Version);
    }

    /// <inheritdoc />
    public bool Move(ulong key, Vector3 position, Quaternion orientation)
    {
        ObjectDisposedException.ThrowIf(_isDisposed, this);
        if (_away.TryGetValue(key, out (BepuGroundPiece Piece, RigidPose Pose) away))
        {
            _away[key] = (away.Piece, PoseOf(position, orientation));
            return true;
        }
        if (!_pieces.TryGetValue(key, out StaticHandle piece))
        {
            return false;
        }
        StaticReference reference = _world.Statics[piece];
        RigidPose pose = PoseOf(position, orientation);
        if (reference.Pose.Position == pose.Position && reference.Pose.Orientation == pose.Orientation)
        {
            return true;
        }
        reference.Pose = pose;
        BoundingBox bounds = _shapes[key].GetBounds(reference.Pose);
        _world.BroadPhase.UpdateStaticBounds(reference.Static.BroadPhaseIndex, bounds.Min, bounds.Max);
        _changedAt[key] = ++Version;
        return true;
    }

    /// <inheritdoc />
    /// <remarks>What lies on it wakes. The triangles are kept, so neither way takes longer for a large piece.</remarks>
    public bool SetAway(ulong key, bool isAway)
    {
        ObjectDisposedException.ThrowIf(_isDisposed, this);
        if (_away.TryGetValue(key, out (BepuGroundPiece Piece, RigidPose Pose) away))
        {
            if (!isAway)
            {
                _away.Remove(key);
                PutThere(key, away.Piece, away.Pose);
            }
            return true;
        }
        if (!_pieces.TryGetValue(key, out StaticHandle handle))
        {
            return false;
        }
        if (isAway)
        {
            _away.Add(key, (_shapes[key], _world.Statics[handle].Pose));
            TakeOut(key);
        }
        return true;
    }

    /// <summary>Removes a piece and frees its memory, which takes milliseconds for a large one.</summary>
    /// <returns>Whether there was such a piece.</returns>
    public bool Remove(ulong key)
    {
        if (!Remove(key, out BepuGroundPiece? piece))
        {
            return false;
        }
        piece.Dispose();
        return true;
    }

    /// <summary>Removes a piece and gives it back, to be disposed of on another thread, or to be kept and added again.</summary>
    /// <returns>Whether there was such a piece.</returns>
    public bool Remove(ulong key, [NotNullWhen(true)] out BepuGroundPiece? piece)
    {
        ObjectDisposedException.ThrowIf(_isDisposed, this);
        if (_away.Remove(key, out (BepuGroundPiece Piece, RigidPose Pose) away))
        {
            piece = away.Piece;
        }
        else if (_shapes.TryGetValue(key, out piece))
        {
            TakeOut(key);
        }
        else
        {
            return false;
        }
        piece.IsAdded = false;
        return true;
    }

    private void TakeOut(ulong key)
    {
        _shapes.Remove(key);
        _pieces.Remove(key, out StaticHandle handle);
        _changedAt.Remove(key);
        _addedAt.Remove(key);
        _keys.Remove(handle);
        TypedIndex shape = _world.Statics[handle].Shape;
        _world.Statics.Remove(handle);
        _world.Shapes.Remove(shape);
        Version++;
    }

    /// <inheritdoc />
    public bool TryFindGround(Vector3 point, float reach, out GroundHit ground)
    {
        ObjectDisposedException.ThrowIf(_isDisposed, this);
        ThrowIfNotFinite(point);
        ThrowIfNotFinite(reach);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(reach);
        Vector3 top = point + new Vector3(0, reach, 0);
        Vector3 down = new(0, -2 * reach, 0);
        GroundRay ray = new();
        _world.RayCast(top, down, 1, _pool, ref ray);
        GroundRay beside = new();
        _world.RayCast(top + new Vector3(Skew.X * Aside, 0, Skew.Z * Aside), down, 1, _pool, ref beside);
        if (beside.Distance + (SameHit / (2 * reach)) < ray.Distance)
        {
            ray = beside;
        }
        if (float.IsPositiveInfinity(ray.Distance))
        {
            ground = default;
            return false;
        }
        ground = new(_keys[ray.Piece], top.Y + (down.Y * ray.Fraction), ray.Normal);
        return true;
    }

    /// <inheritdoc />
    public bool IsClear(Vector3 start, Vector3 target)
    {
        ObjectDisposedException.ThrowIf(_isDisposed, this);
        ThrowIfNotFinite(start);
        ThrowIfNotFinite(target);
        Vector3 displacement = target - start;
        ThrowIfNotFinite(displacement);
        if (displacement.Length() == 0)
        {
            return true;
        }
        TwoSidedRay first = new(_world, start, displacement, takesAny: true);
        first.Run();
        return !first.IsHit && !TryCastBeside(start, displacement, out _);
    }

    /// <inheritdoc />
    public bool SweepSphere(Vector3 start, Vector3 displacement, float radius, out SolidHit hit)
    {
        ObjectDisposedException.ThrowIf(_isDisposed, this);
        ThrowIfNotFinite(start);
        ThrowIfNotFinite(displacement);
        ThrowIfNotFinite(radius);
        ArgumentOutOfRangeException.ThrowIfNegative(radius);
        if (radius > 0)
        {
            SphereSweep sweep = new(_world, start, displacement, radius);
            sweep.Run();
            hit = sweep.IsHit ? new(_keys[sweep.Piece], sweep.Fraction, sweep.Normal) : default;
            return sweep.IsHit;
        }
        TwoSidedRay first = CastRays(start, displacement);
        hit = first.IsHit ? new(_keys[first.Piece], first.Fraction, first.Normal) : default;
        return first.IsHit;
    }

    /// <inheritdoc />
    /// <exception cref="ArgumentException">The box is not finite, or a minimum is above its maximum.</exception>
    public void FindTriangles(in BoundingBox box, List<GroundTriangle> found)
    {
        ObjectDisposedException.ThrowIf(_isDisposed, this);
        ArgumentNullException.ThrowIfNull(found);
        ThrowIfNotFinite(box.Min, nameof(box));
        ThrowIfNotFinite(box.Max, nameof(box));
        if (!Vector3.LessThanOrEqualAll(box.Min, box.Max))
        {
            throw new ArgumentException($"A minimum is above its maximum: {box}.", nameof(box));
        }
        TrianglesInBox triangles = new(_world, _keys, box, found);
        triangles.Run();
    }

    /// <inheritdoc />
    /// <exception cref="ArgumentException">A value is not finite, or a side of the box is not above 0.</exception>
    public bool Tumble(in TumblingBox box, ReadOnlySpan<SolidBox> others, float seconds, ref TumbleMotion motion, out TumbleStrike strike)
    {
        ObjectDisposedException.ThrowIf(_isDisposed, this);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(seconds);
        ThrowIfNotFinite(motion.Position);
        ThrowIfNotFinite(motion.Velocity);
        ThrowIfNotFinite(motion.AngularVelocity);
        ThrowIfNotFinite(box.Size);
        if (!Vector3.GreaterThanAll(box.Size, Vector3.Zero) || !(MathF.Abs(motion.Orientation.LengthSquared() - 1) < 0.01f))
        {
            throw new ArgumentException("A box has sides above 0 and a turn of length 1.", nameof(box));
        }
        _tumble.Run(_world, box, others, seconds, ref motion, out strike);
        return true;
    }

    /// <summary>Frees the memory that Bepu holds outside the managed heap. A second call does nothing.</summary>
    public void Dispose()
    {
        if (!_isDisposed)
        {
            _isDisposed = true;
            Version++;
            _world.Dispose();
            _pool.Clear();
            foreach (BepuGroundPiece piece in _shapes.Values)
            {
                piece.Free();
            }
            foreach ((BepuGroundPiece piece, _) in _away.Values)
            {
                piece.Free();
            }
        }
    }

    /// <summary>Brings the statics of another world up to date. Only what has changed since is touched, and what was only moved is moved there too, since a body that
    /// touches a static which is added again begins its contact anew. The memory of the shapes stays that of this ground: they are removed without being disposed of, and the world takes no step
    /// once <see cref="Version"/> has changed before it has shared the pieces again.</summary>
    /// <param name="world">The world.</param>
    /// <param name="shared">What it has of this ground by key, with the version of each piece.</param>
    internal void SharePieces(Simulation world, Dictionary<ulong, (StaticHandle Handle, int Version)> shared)
    {
        ObjectDisposedException.ThrowIf(_isDisposed, this);
        foreach ((ulong key, (StaticHandle handle, int version)) in shared)
        {
            if (_changedAt.TryGetValue(key, out int changed) && changed == version)
            {
                continue;
            }
            if (_addedAt.TryGetValue(key, out int added) && added <= version)
            {
                RigidPose pose = _world.Statics[_pieces[key]].Pose;
                TypedIndex mesh = world.Statics[handle].Shape;
                StaticDescription around = BoxAround(world, _shapes[key], pose);
                // Bodies that sleep where it was or where it comes wake.
                world.Statics.ApplyDescription(handle, around);
                PutInBox(world, handle, around.Shape, mesh, pose);
                CollectionsMarshal.GetValueRefOrNullRef(shared, key).Version = changed;
            }
            else
            {
                TypedIndex shape = world.Statics[handle].Shape;
                world.Statics.Remove(handle);
                world.Shapes.Remove(shape);
                shared.Remove(key);
            }
        }
        _sortedKeys.Clear();
        foreach (ulong key in _pieces.Keys)
        {
            if (!shared.ContainsKey(key))
            {
                _sortedKeys.Add(key);
            }
        }
        _sortedKeys.Sort();
        foreach (ulong key in _sortedKeys)
        {
            shared.Add(key, (AddTo(world, _shapes[key], _world.Statics[_pieces[key]].Pose), _changedAt[key]));
        }
    }

    internal static bool IsFinite(Vector3 vertex) =>
        float.IsFinite(vertex.X) && float.IsFinite(vertex.Y) && float.IsFinite(vertex.Z);

    private static void ThrowIfNotFinite(Vector3 value, [CallerArgumentExpression(nameof(value))] string? name = null)
    {
        if (!IsFinite(value))
        {
            throw new ArgumentException("A place or a way is made of finite numbers.", name);
        }
    }

    private static void ThrowIfNotFinite(float value, [CallerArgumentExpression(nameof(value))] string? name = null)
    {
        if (!float.IsFinite(value))
        {
            throw new ArgumentOutOfRangeException(name, value, "A length is a finite number.");
        }
    }

    private static RigidPose PoseOf(Vector3 position, Quaternion orientation)
    {
        ThrowIfNotFinite(position);
        float length = orientation.Length();
        return float.IsFinite(length) && length > 0
            ? new(position, Quaternion.Normalize(orientation))
            : throw new ArgumentException("An orientation is a finite quaternion that is not zero.", nameof(orientation));
    }

    private static StaticHandle AddTo(Simulation world, BepuGroundPiece piece, in RigidPose pose)
    {
        StaticDescription around = BoxAround(world, piece, pose);
        StaticHandle handle = world.Statics.Add(around);
        PutInBox(world, handle, around.Shape, world.Shapes.Add(piece.Mesh), pose);
        return handle;
    }

    // Bepu works out the bounds of a mesh from all its triangles when it is added or moved, so the piece comes there as the box around it and gets its shape after
    // that. Bodies that sleep there wake as they would for the mesh.
    private static StaticDescription BoxAround(Simulation world, BepuGroundPiece piece, in RigidPose pose)
    {
        BoundingBox bounds = piece.GetBounds(pose);
        Vector3 size = bounds.Max - bounds.Min;
        return new StaticDescription((bounds.Min + bounds.Max) / 2, world.Shapes.Add(new Box(size.X, size.Y, size.Z)));
    }

    private static void PutInBox(Simulation world, StaticHandle handle, TypedIndex box, TypedIndex mesh, in RigidPose pose)
    {
        world.Shapes.Remove(box);
        ref Static piece = ref world.Statics.GetDirectReference(handle);
        (piece.Pose, piece.Shape) = (pose, mesh);
    }

    private TwoSidedRay CastRays(Vector3 start, Vector3 displacement)
    {
        TwoSidedRay first = new(_world, start, displacement);
        float length = displacement.Length();
        if (length == 0)
        {
            return first;
        }
        first.Run();
        return TryCastBeside(start, displacement, out TwoSidedRay beside) && beside.Fraction + (SameHit / length) < first.Fraction ? beside : first;
    }

    private bool TryCastBeside(Vector3 start, Vector3 displacement, out TwoSidedRay beside)
    {
        Vector3 aside = Vector3.Normalize(Vector3.Cross(displacement, Skew)) * Aside;
        beside = new(_world, start + aside, displacement);
        beside.Run();
        // Right at a surface that the ray leaves, the second one can begin behind it.
        return beside.IsHit && Vector3.Dot(aside + (displacement * beside.Fraction), beside.Normal) < 0;
    }
}
