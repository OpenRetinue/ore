// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

#nullable enable

using System;
using Godot;
using Ore.Physics.Ragdolls;
using Ore.Simulation;
using Ore.Simulation.Ragdolls;
using Ore.Simulation.State;

namespace Ore.Godot;

/// <summary>Draws a body that hangs or falls limp where the world has its bones, between two steps, softly out of the clip that it played and softly back into the one that plays afterwards.
/// The bones that the world does not know, such as fingers, keep the pose that the clip gives them. <see cref="BodyModel"/> does this by itself, so it is for a skeleton that a game draws in
/// its own way.</summary>
/// <remarks>Its modifier goes before all others of the skeleton, and is there only while <see cref="IsShown"/>.</remarks>
public sealed class LimpBones
{
    private readonly Skeleton3D _skeleton;
    private readonly RagdollSkin? _skin;
    private readonly BonePose[] _previous = new BonePose[RagdollMotion.MostBones];
    private readonly BonePose[] _current = new BonePose[RagdollMotion.MostBones];
    private readonly BonePose[] _drawn = new BonePose[RagdollMotion.MostBones];
    private LimpLayer? _layer;
    private bool _hasFollowed;
    private bool _isMoving;
    private bool _isStale;

    // Whether the model has had a pose of the ragdoll since it went limp, with no more of the clip in it.
    private bool _isPosed;

    // Since the bones went limp, or since they are no longer.
    private float _seconds;
    private Transform3D _drawnFrom;

    /// <param name="skeleton">The skeleton of the model, which is in the tree.</param>
    /// <param name="definition">The bones that the world has, whose names the skeleton has too, and whose rest pose is that of the model. If the skeleton lacks one, a line in the log says so,
    /// and the body is drawn as its clips have it.</param>
    /// <param name="body">The node at the feet of the body, for which the definition was made.</param>
    public LimpBones(Skeleton3D skeleton, SkeletonDefinition definition, Node3D body)
    {
        ArgumentNullException.ThrowIfNull(skeleton);
        ArgumentNullException.ThrowIfNull(definition);
        ArgumentNullException.ThrowIfNull(body);
        _skeleton = skeleton;
        _skin = RagdollSkin.TryCreate(definition, skeleton, body.GlobalTransform.AffineInverse() * skeleton.GlobalTransform, out string? missing);
        if (_skin is null)
        {
            BodyModel.Warn($"The model has no bone '{missing}' of the skeleton '{definition.Id}', and its body lies as its clip does.");
        }
    }

    /// <summary>In how many seconds the bones go from the pose that was drawn last to where the world has them.</summary>
    public float SecondsIn { get; init; } = 0.12f;

    /// <summary>In how many seconds they go from where they lay to what the clips show then.</summary>
    public float SecondsOut { get; init; } = 0.8f;

    /// <summary>Whether no clip plays while the body is limp. The bones then stay where <see cref="Draw"/> puts them, which costs nothing once they lie still.</summary>
    internal bool StopsClips { get; init; }

    /// <summary>Whether the world has the bones now.</summary>
    public bool IsLimp { get; private set; }

    /// <summary>Whether the bones are drawn otherwise than the clips have them, which they also are for a while after the body is no longer limp.</summary>
    public bool IsShown => IsLimp || _layer is not null;

    /// <summary>Takes the bones from the world. Call it after each step. A body that is limp at the first call is drawn so at once. Another goes from the pose that was drawn last, for which the
    /// modifiers of the skeleton run once more, with no time.</summary>
    /// <param name="world">The world after the step.</param>
    /// <param name="who">The body.</param>
    public void Follow(WorldView world, EntityId who)
    {
        ArgumentNullException.ThrowIfNull(world);
        if (world.TryReadBones(who, _drawn, out int count))
        {
            TryShow(_drawn.AsSpan(0, count), isBlended: _hasFollowed);
        }
        else
        {
            Stop(isBlended: true);
        }
        _hasFollowed = true;
    }

    /// <summary>Finds where a bone is drawn now, also between two steps, such as for a weapon or an effect that hangs on it.</summary>
    /// <param name="bone">The index of the bone in the skeleton.</param>
    /// <returns>Its pose in the skeleton, as <see cref="Skeleton3D.GetBoneGlobalPose"/> gives that of the clips.</returns>
    public Transform3D FindGlobalPose(int bone)
    {
        Transform3D pose = _skeleton.GetBoneGlobalPose(bone);
        if (_layer is null)
        {
            return pose;
        }
        Place(_skeleton.GetGlobalTransformInterpolated().AffineInverse());
        return _skin!.FindMove(bone) * pose;
    }

    /// <summary>Takes the poses after a step.</summary>
    /// <param name="poses">The pose of each bone, in world space.</param>
    /// <param name="isBlended">Whether the first poses blend from what is shown.</param>
    /// <returns>Whether it shows them, which it does not if they are not those of the definition.</returns>
    internal bool TryShow(ReadOnlySpan<BonePose> poses, bool isBlended)
    {
        if (_skin is null || _skin.Count != poses.Length || poses.Length > _current.Length)
        {
            return false;
        }
        if (IsLimp)
        {
            _current.CopyTo(_previous, 0);
            poses.CopyTo(_current);
            bool isMoving = !_previous.AsSpan(0, _skin.Count).SequenceEqual(_current.AsSpan(0, _skin.Count));
            // The node may still move under bones that lie still, and nobody looks at that in each frame while the body is unseen.
            _isStale |= isMoving != _isMoving || (StopsClips && !isMoving && !_skeleton.GlobalTransform.AffineInverse().IsEqualApprox(_drawnFrom));
            _isMoving = isMoving;
            return true;
        }
        Transform3D skeletonFromWorld = _skeleton.GlobalTransform.AffineInverse();
        // First, since the poses may lie where the drawn ones go.
        poses.CopyTo(_previous);
        _skin.Keep();
        if (isBlended)
        {
            KeepDrawn();
        }
        _previous.CopyTo(_current, 0);
        _skin.Capture(_current, skeletonFromWorld, isKept: true);
        IsLimp = true;
        _seconds = isBlended ? 0 : SecondsIn;
        (_isMoving, _isStale, _isPosed) = (false, true, false);
        if (StopsClips)
        {
            RemoveLayer();
        }
        else
        {
            _layer ??= LimpLayer.AddTo(_skeleton, this);
        }
        return true;
    }

    /// <summary>Gives the skeleton back to the clips.</summary>
    /// <param name="isBlended">Whether the clips blend from where the bones are in the world.</param>
    internal void Stop(bool isBlended)
    {
        if (!IsLimp)
        {
            return;
        }
        IsLimp = false;
        _seconds = 0;
        if (StopsClips)
        {
            _skin!.Reset();
        }
        if (isBlended)
        {
            _layer ??= LimpLayer.AddTo(_skeleton, this);
        }
        else
        {
            RemoveLayer();
        }
    }

    /// <summary>Puts the bones of a body whose clips stand still for one frame, unless nothing changed. While nobody sees them they are put only once the blend is over and once they lie
    /// still.</summary>
    internal void Draw(float seconds, bool isSeen)
    {
        if (!IsLimp)
        {
            return;
        }
        _seconds += seconds;
        bool isIn = _seconds >= SecondsIn;
        if (!isSeen && (!isIn || (_isPosed && (_isMoving || !_isStale))))
        {
            return;
        }
        // Unseen it is not drawn again as the node goes on between two steps, so it is put where that ends.
        Transform3D skeletonFromWorld = (isSeen ? _skeleton.GetGlobalTransformInterpolated() : _skeleton.GlobalTransform).AffineInverse();
        if (isSeen && isIn && !_isMoving && !_isStale && skeletonFromWorld.IsEqualApprox(_drawnFrom))
        {
            return;
        }
        Place(skeletonFromWorld);
        _skin!.Draw();
        (_drawnFrom, _isStale, _isPosed) = (skeletonFromWorld, !isIn, isIn);
    }

    internal bool IsLayer(LimpLayer layer) => _layer == layer;

    /// <summary>Puts the bones for one frame over what the clips gave.</summary>
    internal void DrawOver(float seconds)
    {
        if (_layer is null)
        {
            return;
        }
        _seconds += seconds;
        Place(_skeleton.GetGlobalTransformInterpolated().AffineInverse());
        _skin!.Draw();
        // Only once the pose of the clip is drawn, since a clip that stands still draws nothing.
        if (!IsLimp && _seconds >= SecondsOut)
        {
            RemoveLayer();
        }
    }

    // Godot takes back what the modifiers did once a picture is drawn, so they run once more, over the same pose of the clip.
    private void KeepDrawn()
    {
        _skeleton.SkeletonUpdated += _skin!.Keep;
        _skeleton.Advance(0);
        _skeleton.Notification((int)Skeleton3D.NotificationUpdateSkeleton);
        _skeleton.SkeletonUpdated -= _skin.Keep;
    }

    private void Place(in Transform3D skeletonFromWorld)
    {
        float fraction = IsLimp && _isMoving ? (float)Engine.GetPhysicsInterpolationFraction() : 1;
        for (int index = 0; index < _skin!.Count; index++)
        {
            (BonePose before, BonePose after) = (_previous[index], _current[index]);
            _drawn[index] = new(System.Numerics.Vector3.Lerp(before.Position, after.Position, fraction), System.Numerics.Quaternion.Slerp(before.Orientation, after.Orientation, fraction));
        }
        if (!IsLimp)
        {
            // The clip goes on meanwhile.
            _skin.Capture(_drawn, skeletonFromWorld);
        }
        float way = IsLimp ? SecondsIn : SecondsOut;
        float share = _seconds < way ? _seconds / way : 1;
        _skin.Place(_drawn, skeletonFromWorld, IsLimp ? share : 1 - share);
    }

    private void RemoveLayer()
    {
        _layer?.QueueFree();
        _layer = null;
    }
}
