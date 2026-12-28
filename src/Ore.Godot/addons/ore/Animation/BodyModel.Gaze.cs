// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

#nullable enable

using Godot;
using Ore.Presentation.Bodies;

namespace Ore.Godot;

public sealed partial class BodyModel
{
    private BodyGaze? _gaze;
    private Vector3? _gazePoint;
    private float? _gazeChest;
    private bool _lacksGaze;

    /// <summary>What the world says that the body looks at, or null.</summary>
    internal GazeTarget? GazeTarget { get; private set; }

    // Whoever lies, falls or gets up does not look at anything.
    private bool CanGaze => !IsRagdoll && Mode is not (BodyMode.Lying or BodyMode.GettingUp or BodyMode.Thrown);

    /// <summary>Turns the head, and with it the neck and the chest, softly to a place, or lets go softly. It stays so until the next call, so ask for it in each frame while the place
    /// moves. A body without <see cref="BodyDefinition.Gaze"/> does nothing. <see cref="BodyModels"/> does this for what its reader says.</summary>
    /// <param name="point">The place in world space, or null.</param>
    /// <param name="chest">How much of the turn the chest takes, as <see cref="GazeTarget.Chest"/>.</param>
    public void GazeAt(System.Numerics.Vector3? point, float? chest = null)
    {
        _gazeChest = chest;
        _gazePoint = point?.ToGodot();
        if (_layers?.Gaze is not null)
        {
            TellGaze();
        }
    }

    /// <summary>Finds the head as it is drawn, for others to look at, or null if the body does not say which bone it is.</summary>
    internal System.Numerics.Vector3? FindHead() => _body.Gaze is { } gaze ? FindBone(gaze.Head.Bone) : null;

    private void TellGaze()
    {
        _gaze!.Target = CanGaze ? _gazePoint : null;
        // It carries the weapon, whose blow lands where the clip leads it.
        _gaze.TurnsChest = Mode is BodyMode.Moving or BodyMode.Lasting or BodyMode.Reacting;
        _gaze.Chest = _gazeChest;
    }

    private void FollowGaze()
    {
        if (_layers?.Gaze is not null)
        {
            TellGaze();
            if (_gaze!.IsOver && _gaze.Target is null)
            {
                EndGaze();
            }
        }
        else if (_gazePoint is not null && CanGaze && IsBuilt && FindGaze() is { } gaze)
        {
            gaze.Reset(cuts: _wasUnseen);
            TakeLayers().Gaze = gaze;
            TellGaze();
        }
    }

    private void EndGaze()
    {
        if (_layers?.Gaze is not null)
        {
            _layers.Gaze = null;
        }
    }

    private BodyGaze? FindGaze()
    {
        if (_gaze is null && !_lacksGaze && _body.Gaze is { } definition)
        {
            _gaze = BodyGaze.TryCreate(definition, _skeleton!, GlobalTransform.AffineInverse() * _skeleton!.GlobalTransform, out string? fault);
            if (fault is not null)
            {
                _lacksGaze = true;
                Warn($"The model of the body '{_body.Id}' {fault}, and does not look at anything.");
            }
        }
        return _gaze;
    }
}
