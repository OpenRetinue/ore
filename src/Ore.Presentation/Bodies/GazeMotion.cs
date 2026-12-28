// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Presentation.Cameras;

namespace Ore.Presentation.Bodies;

/// <summary>Turns the direction to what a body looks at into turns of its bones, which come, go and change softly. All directions are those of the body: up is +Y and ahead is +Z.</summary>
/// <param name="definition">The bones.</param>
public sealed class GazeMotion(GazeDefinition definition)
{
    // In seconds that each is behind.
    private const float DirectionLag = 0.25f;
    private const float EyeLag = 0.06f;
    private const float WeightLag = 0.3f;

    // In radians from ahead. What is further round is let go, and the gap to the second keeps what stays near the edge from calling the head again and again.
    private const float LetsGoAt = 2.1f;
    private const float TakesUpAt = 1.75f;

    // In radians between where the head looks in the clip and where it should. Beyond the second the shorter way round changes, such as in a clip that spins the body.
    private const float FadesFrom = 2.2f;
    private const float FadesTo = 2.8f;

    // In radians.
    private const float MostPitch = 1.2f;

    // In metres on the level. Nearer than that, a small step would be a large turn.
    private const float Near = 0.4f;

    private const float Nothing = 0.002f;

    private readonly GazeBone? _chest = definition.Chest?.Or(0.2f, 0.35f, 0.15f);
    private readonly GazeBone? _neck = definition.Neck?.Or(0.4f, 0.5f, 0.3f);
    private readonly GazeBone _head = definition.Head.Or(1, 0.9f, 0.6f);
    private readonly GazeBone[] _eyes = [.. definition.Eyes.Select(static eye => eye.Or(1, 0.4f, 0.25f))];
    private SmoothedValue _yaw;
    private SmoothedValue _pitch;
    private SmoothedValue _eyeYaw;
    private SmoothedValue _eyePitch;
    private SmoothedValue _weight;

    // The share that the chest takes. Its limit is part of it, so that it stops there softly too.
    private SmoothedValue _chestSide;
    private SmoothedValue _chestUp;
    private float _chestShare;
    private float _nextChestShare;
    private float? _askedOfChest;
    private float _secondsOfChest;
    private (float Yaw, float Pitch) _goal;
    private bool _isBehind;
    private bool _cuts;

    /// <summary>Whether it has let go and no bone is turned.</summary>
    public bool IsOver { get; private set; } = true;

    /// <summary>Begins anew with no bone turned.</summary>
    /// <param name="cuts">Whether the next step shows it as if it had gone on for long, such as for a body that comes into view.</param>
    public void Reset(bool cuts)
    {
        _weight.Cut(0);
        (_isBehind, _cuts, IsOver) = (false, cuts, true);
    }

    /// <summary>Goes on for a frame.</summary>
    /// <param name="seconds">How long the frame lasts.</param>
    /// <param name="way">The way from the head to what it looks at, or null to let go.</param>
    /// <param name="turnsChest">Whether the chest takes its share, or lets go.</param>
    /// <param name="chest">How much of the turn the chest takes instead, from 0 to 1, whatever <paramref name="turnsChest"/> says, or null. On the way out the last one counts.</param>
    public void Step(float seconds, Vector3? way, bool turnsChest, float? chest = null)
    {
        bool wasOver = IsOver;
        bool isWanted = way is { } to && Take(to, wasOver);
        if (way is not null)
        {
            _askedOfChest = chest;
        }
        _nextChestShare = Math.Clamp(_askedOfChest ?? (turnsChest ? _chest?.Share ?? 0 : 0), 0, 1);
        _secondsOfChest = seconds;
        if (wasOver && isWanted)
        {
            _yaw.Cut(_goal.Yaw);
            _pitch.Cut(_goal.Pitch);
            _eyeYaw.Cut(_goal.Yaw);
            _eyePitch.Cut(_goal.Pitch);
            _weight.Cut(_cuts ? 1 : 0);
            _chestSide.Cut(0);
            _chestUp.Cut(0);
            _chestShare = _nextChestShare;
        }
        _cuts &= !isWanted;
        _yaw.Follow(_goal.Yaw, seconds, DirectionLag);
        _pitch.Follow(_goal.Pitch, seconds, DirectionLag);
        _eyeYaw.Follow(_goal.Yaw, seconds, EyeLag);
        _eyePitch.Follow(_goal.Pitch, seconds, EyeLag);
        _weight.Follow(isWanted ? 1 : 0, seconds, WeightLag);
        IsOver = !isWanted && _weight.Value < Nothing;
    }

    /// <summary>Finds the turn of the chest, and turns the direction in which the head looks along with it.</summary>
    /// <param name="ahead">Where the head looks, at first in the pose that the clip gives in this frame.</param>
    public Quaternion TurnChest(ref Vector3 ahead) => Turn(_chest, _yaw.Value, _pitch.Value, isChest: true, ref ahead);

    /// <summary>The same for the neck, after the chest.</summary>
    public Quaternion TurnNeck(ref Vector3 ahead) => Turn(_neck, _yaw.Value, _pitch.Value, isChest: false, ref ahead);

    /// <summary>The same for the head, after the neck.</summary>
    public Quaternion TurnHead(ref Vector3 ahead) => Turn(_head, _yaw.Value, _pitch.Value, isChest: false, ref ahead);

    /// <summary>The same for an eye, after the head.</summary>
    /// <param name="eye">Which of the eyes of the definition.</param>
    /// <param name="ahead">Where that eye looks.</param>
    public Quaternion TurnEye(int eye, ref Vector3 ahead) => Turn(_eyes[eye], _eyeYaw.Value, _eyePitch.Value, isChest: false, ref ahead);

    // Returns whether the body looks there. What is too near keeps the direction from before.
    private bool Take(Vector3 way, bool isFirst)
    {
        float level = MathF.Sqrt((way.X * way.X) + (way.Z * way.Z));
        if (level < Near)
        {
            return !isFirst && !_isBehind;
        }
        float yaw = MathF.Atan2(way.X, way.Z);
        _isBehind = MathF.Abs(yaw) > (_isBehind || isFirst ? TakesUpAt : LetsGoAt);
        if (_isBehind)
        {
            return false;
        }
        _goal = (yaw, Math.Clamp(MathF.Atan2(way.Y, level), -MostPitch, MostPitch));
        return true;
    }

    private Quaternion Turn(GazeBone? bone, float yaw, float pitch, bool isChest, ref Vector3 ahead)
    {
        float weight = Math.Clamp(_weight.Value, 0, 1);
        if (bone is null || weight <= 0)
        {
            return Quaternion.Identity;
        }
        float level = MathF.Sqrt((ahead.X * ahead.X) + (ahead.Z * ahead.Z));
        float yawNow = MathF.Atan2(ahead.X, ahead.Z);
        float pitchNow = MathF.Atan2(ahead.Y, level);
        float toSide = MathF.IEEERemainder(yaw - yawNow, MathF.Tau);
        // Whoever looks straight up or down in the clip has no side to turn to.
        weight *= Rise(0.1f, 0.4f, level) * (1 - Rise(FadesFrom, FadesTo, MathF.Abs(toSide)));
        float toUp = pitch - pitchNow;
        (float sideShare, float upShare) = isChest ? FollowChest(bone, toSide, toUp) : (bone.Share!.Value, bone.Share.Value);
        float side = Math.Clamp(toSide * sideShare, -bone.YawRadians!.Value, bone.YawRadians.Value) * weight;
        float up = Math.Clamp(toUp * upShare, -bone.PitchRadians!.Value, bone.PitchRadians.Value) * weight;
        Quaternion turn = Quaternion.Normalize(Look(yawNow + side, pitchNow + up) * Quaternion.Conjugate(Look(yawNow, pitchNow)));
        ahead = Vector3.Transform(ahead, turn);
        return turn;
    }

    private (float Side, float Up) FollowChest(GazeBone chest, float toSide, float toUp)
    {
        Follow(ref _chestSide, chest.YawRadians!.Value, toSide);
        Follow(ref _chestUp, chest.PitchRadians!.Value, toUp);
        if (_secondsOfChest > 0)
        {
            (_chestShare, _secondsOfChest) = (_nextChestShare, 0);
        }
        return (Math.Clamp(_chestSide.Value, 0, 1), Math.Clamp(_chestUp.Value, 0, 1));

        // What moves only because the target or the clip does is gone along with at once.
        void Follow(ref SmoothedValue share, float limit, float away)
        {
            float most = limit / MathF.Max(MathF.Abs(away), 1e-6f);
            share.Shift(MathF.Min(_chestShare, most) - share.Goal);
            share.Follow(MathF.Min(_nextChestShare, most), _secondsOfChest, WeightLag);
        }
    }

    private static Quaternion Look(float yaw, float pitch) =>
        Quaternion.CreateFromAxisAngle(Vector3.UnitY, yaw) * Quaternion.CreateFromAxisAngle(Vector3.UnitX, -pitch);

    private static float Rise(float from, float to, float value)
    {
        float share = Math.Clamp((value - from) / (to - from), 0, 1);
        return share * share * (3 - (2 * share));
    }
}
