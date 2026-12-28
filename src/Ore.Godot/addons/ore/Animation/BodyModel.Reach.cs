// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

#nullable enable

using Godot;
using Ore.Presentation.Bodies;

namespace Ore.Godot;

public sealed partial class BodyModel
{
    private BodyReach? _reach;
    private ReachPoint? _leftPoint;
    private ReachPoint? _rightPoint;
    private bool _lacksReach;

    /// <summary>To what the world says that the left hand reaches, or null.</summary>
    internal ReachTarget? LeftReach { get; private set; }

    /// <summary>The same for the right hand.</summary>
    internal ReachTarget? RightReach { get; private set; }

    // An ability needs the arms for itself, and so does whoever flies, lies, falls or gets up.
    private bool CanReach => !IsRagdoll && Mode is BodyMode.Moving or BodyMode.Lasting or BodyMode.Reacting or BodyMode.Performing;

    /// <summary>Has a hand reach softly for a place, or lets go softly. It stays so until the next call, so ask for it in each frame while the place moves. A body without
    /// <see cref="BodyDefinition.Arms"/> does nothing. <see cref="BodyModels"/> does this for what its reader says.</summary>
    /// <param name="hand">Which hand.</param>
    /// <param name="point">The place in world space, or null.</param>
    /// <param name="distance">How many metres the palm stays away from it.</param>
    /// <param name="turnsPalm">Whether the palm turns to it. Otherwise the hand is bent as in the clip.</param>
    public void ReachFor(BodySide hand, System.Numerics.Vector3? point, float distance = 0, bool turnsPalm = false)
    {
        ReachPoint? target = point is { } at ? new ReachPoint(at.ToGodot(), distance, turnsPalm) : null;
        if (hand == BodySide.Left)
        {
            _leftPoint = target;
        }
        else
        {
            _rightPoint = target;
        }
        if (_layers?.Reach is not null)
        {
            TellReach();
        }
    }

    /// <summary>Whether a bone is one of an arm with which the body can reach, or hangs on it.</summary>
    internal bool IsOnArm(BodySide side, string bone) => IsBuilt && _skeleton!.FindBone(bone) is >= 0 and int index && FindReach()?.IsOnArm(side, index) == true;

    /// <summary>Finds a bone as the clip has it, without what turns after it, or gives null if the model has none with this name.</summary>
    internal System.Numerics.Vector3? FindBoneOfClip(string bone) =>
        _skeleton is { } skeleton && skeleton.FindBone(bone) is >= 0 and int index ? (skeleton.GetGlobalTransformInterpolated() * PoseBeforeGaze(index).Origin).ToNumerics() : null;

    private void TellReach()
    {
        _reach!.Tell(BodySide.Left, CanReach ? _leftPoint : null);
        _reach.Tell(BodySide.Right, CanReach ? _rightPoint : null);
    }

    private void FollowReach()
    {
        if (_layers?.Reach is not null)
        {
            TellReach();
            if (_reach!.IsOver)
            {
                EndReach();
            }
        }
        else if ((_leftPoint ?? _rightPoint) is not null && CanReach && IsBuilt && FindReach() is { } reach)
        {
            reach.Reset(cuts: _wasUnseen);
            TakeLayers().Reach = reach;
            TellReach();
        }
    }

    private void EndReach()
    {
        if (_layers?.Reach is not null)
        {
            _layers.Reach = null;
        }
    }

    private BodyReach? FindReach()
    {
        if (_reach is null && !_lacksReach && _body.Arms is { } definition)
        {
            _reach = BodyReach.TryCreate(definition, _skeleton!, GlobalTransform.AffineInverse() * _skeleton!.GlobalTransform, out string? fault);
            if (fault is not null)
            {
                _lacksReach = true;
                Warn($"The model of the body '{_body.Id}' {fault}, and does not reach for anything.");
            }
        }
        return _reach;
    }
}
