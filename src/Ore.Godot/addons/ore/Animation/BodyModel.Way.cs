// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

#nullable enable

using System;
using Godot;
using Ore.Presentation.Bodies;

namespace Ore.Godot;

public sealed partial class BodyModel
{
    // In seconds, in which the clip of one side takes the place of another.
    private const float SecondsToChangeWay = 0.2f;

    // In seconds. The world says that somebody has stopped before the last of their way is drawn, and until then they go on as they did.
    private const float SecondsToKeepWay = 0.15f;

    private readonly float[] _wayAmounts = new float[Enum.GetValues<GaitSide>().Length];
    private float? _wayAngle;
    private GaitWay? _way;
    private float _wayGoneSeconds;
    private BodyStrafe? _strafe;
    private bool _lacksStrafe;

    // Chooses how somebody is shown who goes elsewhere than they face. The gait can turn round at any moment, since its pose stays the same and only goes the other way from there.
    private void FollowWay(float drawn, float seconds)
    {
        if (_clips is null)
        {
            return;
        }
        GaitWay? before = _way;
        if (_wayAngle is { } angle)
        {
            _way = _clips.GaitWays.Find(angle, _way);
            _wayGoneSeconds = 0;
        }
        else if (_way is not null && (drawn > StandsBelow ? (_wayGoneSeconds += seconds) > SecondsToKeepWay : Walking == 0))
        {
            _way = null;
        }
        if (before?.IsReversed != _way?.IsReversed)
        {
            _cycle = null;
        }
        for (GaitSide side = GaitSide.Back; side <= GaitSide.Right; side++)
        {
            if (_tree!.HasWay(side))
            {
                ref float amount = ref _wayAmounts[(int)side];
                amount = Mathf.MoveToward(amount, _way?.Side == side ? 1 : 0, seconds / SecondsToChangeWay);
                _tree.SetWay(side, amount);
            }
        }
    }

    // Turns the legs to what the clip leaves of the angle to the way.
    private void FollowStrafe()
    {
        float goal = _way is { } way && Mode is BodyMode.Moving or BodyMode.Reacting && !IsRagdoll ? way.RestRadians * Walking : 0;
        if (_layers?.Strafe is not null)
        {
            _strafe!.Goal = goal;
            if (_strafe.IsOver)
            {
                EndStrafe();
            }
        }
        else if (goal != 0 && IsBuilt && FindStrafe() is { } strafe)
        {
            strafe.Goal = goal;
            strafe.Reset(cuts: _wasUnseen);
            TakeLayers().Strafe = strafe;
        }
    }

    private void EndStrafe()
    {
        if (_layers?.Strafe is not null)
        {
            _layers.Strafe = null;
        }
    }

    private BodyStrafe? FindStrafe()
    {
        if (_strafe is null && !_lacksStrafe && _body.Strafe is { } definition)
        {
            Vector3 up = (GlobalTransform.AffineInverse() * _skeleton!.GlobalTransform).Basis.GetRotationQuaternion().Inverse() * Vector3.Up;
            _strafe = BodyStrafe.TryCreate(definition, _skeleton, up, out string? fault);
            if (fault is not null)
            {
                _lacksStrafe = true;
                Warn($"The model of the body '{_body.Id}' {fault}, and does not turn its legs.");
            }
        }
        return _strafe;
    }
}
