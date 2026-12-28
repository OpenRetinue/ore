// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Presentation.Cameras;

namespace Ore.Presentation.Bodies;

/// <summary>Where an arm is and how its bones are turned. Everything is in the space of the body: up is +Y, ahead is +Z and its left side is at +X, in metres.</summary>
/// <param name="Shoulder">Where the upper bone begins.</param>
/// <param name="Elbow">Where the lower bone begins.</param>
/// <param name="Wrist">Where the bone of the hand begins.</param>
/// <param name="Upper">The turn of the upper bone.</param>
/// <param name="Lower">The turn of the lower bone.</param>
/// <param name="Hand">The turn of the hand.</param>
public readonly record struct ArmPose(Vector3 Shoulder, Vector3 Elbow, Vector3 Wrist, Quaternion Upper, Quaternion Lower, Quaternion Hand);

/// <summary>Bends an arm so that its palm is at a place, from the pose that a clip gives, softly in and out.</summary>
public sealed class ReachMotion
{
    // In seconds that it is behind.
    private const float WeightLag = 0.3f;
    private const float PalmLag = 0.25f;
    private const float NewPlaceLag = 0.3f;

    // In metres and metres a second. What moves further than both allow in a frame was put elsewhere, and the arm goes over softly.
    private const float JumpMeters = 0.02f;
    private const float JumpMetersPerSecond = 5;

    // In radians from where an arm reaches with ease. What is further round is let go, and the gap to the second keeps what stays near the edge from calling the arm again and again.
    private const float LetsGoAt = 1.95f;
    private const float TakesUpAt = 1.7f;

    // In radians to the outside.
    private const float EaseYaw = 0.35f;

    // In metres from the shoulder. Nearer than that, a small step would be a large turn.
    private const float Near = 0.15f;

    // As shares of the length of the arm: how near the wrist comes to the shoulder, and over how much the arm gets straight.
    private const float Nearest = 0.35f;
    private const float Softness = 0.06f;

    // In radians.
    private const float MostBendOfWrist = 1.2f;

    private const float ShareOfTwistInLower = 0.5f;
    private const float Nothing = 0.002f;

    // The palm is where it is by how the hand is turned, which follows from where the wrist is. Each round takes most of what is left.
    private const int Rounds = 6;

    // Where the arm reaches with ease, and where its elbow points then. For another way of the arm the elbow is turned along by the shortest turn from there, which jumps only for the
    // opposite way, into the body.
    private readonly Vector3 _ease;
    private readonly Vector3 _easePole;
    private readonly Vector3 _easeSide;

    // In the frame of each bone.
    private readonly Vector3 _upperPole;
    private readonly Vector3 _lowerPole;
    private readonly Quaternion _handOnLower;
    private readonly Quaternion _palmTurn;
    private readonly Vector3 _palm;

    private SmoothedValue _weight;
    private SmoothedValue _palmWeight;
    private Vector3 _goal;
    private Vector3 _goalBefore;
    private float _distance;
    private float _distanceBefore;

    // Where the palm goes, from the shoulder.
    private Vector3 _place;
    private Vector3 _off;
    private Vector3 _offSpeed;
    private Quaternion _upperBefore;
    private Quaternion _lowerBefore;
    private Quaternion _handBefore;
    private bool _isBehind;
    private bool _cuts;

    /// <param name="side">Which arm it is.</param>
    /// <param name="rest">The arm in the rest pose of the model, which hangs or is spread with the palm to the body or to the ground: see <see cref="Fits"/>.</param>
    /// <param name="knuckles">Where the fingers begin in that pose, or null if the hand has no bones for them.</param>
    public ReachMotion(BodySide side, in ArmPose rest, Vector3? knuckles)
    {
        float outside = side == BodySide.Left ? 1 : -1;
        _ease = new Vector3(outside * MathF.Sin(EaseYaw), 0, MathF.Cos(EaseYaw));
        _easePole = Square(new Vector3(outside * 0.35f, -1, 0), _ease);
        _easeSide = Vector3.Cross(_ease, _easePole);

        // The elbow of an arm that hangs or is spread points back.
        Vector3 back = -Vector3.UnitZ;
        _upperPole = Vector3.Transform(back, Quaternion.Conjugate(rest.Upper));
        _lowerPole = Vector3.Transform(back, Quaternion.Conjugate(rest.Lower));
        _handOnLower = Quaternion.Conjugate(rest.Lower) * rest.Hand;
        Vector3 lower = rest.Wrist - rest.Elbow;
        Vector3 fingers = knuckles - rest.Wrist ?? lower * 0.35f;
        Vector3 palm = Square(outside * Vector3.Cross(back, lower), fingers);
        Quaternion hand = Quaternion.Conjugate(rest.Hand);
        _palm = Vector3.Transform((fingers * 0.8f) + (palm * fingers.Length() * 0.25f), hand);
        _palmTurn = Quaternion.Conjugate(FrameOf(Vector3.Transform(palm, hand), Vector3.Transform(fingers, hand)));
    }

    /// <summary>Whether it has let go and the arm is as in the clip.</summary>
    public bool IsOver { get; private set; } = true;

    /// <summary>Whether an arm in the rest pose of a model hangs or is spread, from which it can tell how the bones are turned.</summary>
    public static bool Fits(in ArmPose rest) => IsAcross(rest.Elbow - rest.Shoulder) && IsAcross(rest.Wrist - rest.Elbow);

    /// <summary>Begins anew with the arm as in the clip.</summary>
    /// <param name="cuts">Whether the next step shows it as if it had gone on for long, such as for a body that comes into view.</param>
    public void Reset(bool cuts)
    {
        _weight.Cut(0);
        (_isBehind, _cuts, IsOver) = (false, cuts, true);
    }

    /// <summary>Goes on for a frame and gives the turns of the bones.</summary>
    /// <param name="seconds">How long the frame lasts.</param>
    /// <param name="clip">The arm as the clip has it in this frame.</param>
    /// <param name="goal">To what it reaches, or null to let go.</param>
    /// <param name="distance">How many metres the palm stays away from it.</param>
    /// <param name="turnsPalm">Whether the palm turns to it.</param>
    public (Quaternion Upper, Quaternion Lower, Quaternion Hand) Step(float seconds, in ArmPose clip, Vector3? goal, float distance, bool turnsPalm)
    {
        bool wasOver = IsOver;
        bool isWanted = goal is { } to && Take(to, clip.Shoulder, wasOver);
        if (isWanted)
        {
            _distance = distance;
        }
        if (isWanted || !wasOver)
        {
            GoOver(clip.Shoulder, seconds, wasOver);
        }
        if (wasOver && isWanted)
        {
            _weight.Cut(_cuts ? 1 : 0);
            _palmWeight.Cut(turnsPalm ? 1 : 0);
            (_upperBefore, _lowerBefore, _handBefore) = (Quaternion.Identity, Quaternion.Identity, Quaternion.Identity);
        }
        _cuts &= !isWanted;
        _weight.Follow(isWanted ? 1 : 0, seconds, WeightLag);
        if (isWanted)
        {
            _palmWeight.Follow(turnsPalm ? 1 : 0, seconds, PalmLag);
        }
        IsOver = !isWanted && _weight.Value < Nothing;
        if (IsOver)
        {
            return (clip.Upper, clip.Lower, clip.Hand);
        }
        (Quaternion upper, Quaternion lower, Quaternion hand) = Bend(clip);
        float weight = _weight.Value > 1 - Nothing ? 1 : MathF.Max(_weight.Value, 0);
        return (Blend(clip.Upper, upper, weight, ref _upperBefore), Blend(clip.Lower, lower, weight, ref _lowerBefore), Blend(clip.Hand, hand, weight, ref _handBefore));
    }

    // Returns whether the arm goes there. What is too near keeps the place from before.
    private bool Take(Vector3 goal, Vector3 shoulder, bool isFirst)
    {
        Vector3 way = goal - shoulder;
        float far = way.Length();
        if (far < Near)
        {
            return !isFirst && !_isBehind;
        }
        _isBehind = MathF.Acos(Math.Clamp(Vector3.Dot(way, _ease) / far, -1, 1)) > (_isBehind || isFirst ? TakesUpAt : LetsGoAt);
        if (!_isBehind)
        {
            _goal = goal;
        }
        return !_isBehind;
    }

    // The palm follows what moves without a lag, also if a clip moves the shoulder at once. Only what jumps leaves an offset that fades. That is one of angles and of the length, so the way over goes round the body.
    private void GoOver(Vector3 shoulder, float seconds, bool isFirst)
    {
        Vector3 way = _goal - shoulder;
        float far = way.Length();
        way = far > 1e-4f ? way * (MathF.Max(far - _distance, Near) / far) : _ease * Near;
        if (isFirst)
        {
            (_off, _offSpeed) = (Vector3.Zero, Vector3.Zero);
        }
        else if (Vector3.Distance(_goal, _goalBefore) + MathF.Abs(_distance - _distanceBefore) > JumpMeters + (JumpMetersPerSecond * seconds))
        {
            _off += ToAngles(_place) - ToAngles(way);
        }
        (_place, _goalBefore, _distanceBefore) = (way, _goal, _distance);
        // The exact solution of x'' = -2 k x' - k^2 x.
        const float Rate = 2 / NewPlaceLag;
        Vector3 change = (_offSpeed + (Rate * _off)) * seconds;
        float decay = MathF.Exp(-Rate * seconds);
        (_off, _offSpeed) = ((_off + change) * decay, (_offSpeed - (Rate * change)) * decay);
    }

    private (Quaternion Upper, Quaternion Lower, Quaternion Hand) Bend(in ArmPose clip)
    {
        Vector3 upperWay = Vector3.Transform(clip.Elbow - clip.Shoulder, Quaternion.Conjugate(clip.Upper));
        Vector3 lowerWay = Vector3.Transform(clip.Wrist - clip.Elbow, Quaternion.Conjugate(clip.Lower));
        Quaternion upperTurn = Quaternion.Conjugate(FrameOf(upperWay, _upperPole));
        Quaternion lowerTurn = Quaternion.Conjugate(FrameOf(lowerWay, _lowerPole));
        Quaternion handInClip = Quaternion.Conjugate(clip.Lower) * clip.Hand;
        float a = upperWay.Length();
        float b = lowerWay.Length();
        float turned = Math.Clamp(_palmWeight.Value, 0, 1);
        Vector3 palmAt = FromAngles(ToAngles(_place) + _off, out _);
        Vector3 wrist = palmAt;
        Quaternion upper = clip.Upper;
        Quaternion lower = clip.Lower;
        Quaternion hand = clip.Hand;
        for (int round = 0; round < Rounds; round++)
        {
            Vector3 way = Vector3.Normalize(FromAngles(ToAngles(wrist), out Vector3 pole));
            float far = Soften(wrist.Length(), a, b);
            float along = ((a * a) - (b * b) + (far * far)) / (2 * far);
            Vector3 elbow = (way * along) + (pole * MathF.Sqrt(MathF.Max((a * a) - (along * along), 0)));
            Vector3 fore = (way * far) - elbow;
            upper = FrameOf(elbow, pole) * upperTurn;
            // The bend is in one plane, so what is square to the lower bone in it is the same for both.
            lower = FrameOf(fore, pole) * lowerTurn;
            hand = lower * handInClip;
            if (turned > 0)
            {
                TurnPalm(Vector3.Normalize(palmAt), pole, Vector3.Normalize(fore), turned, ref lower, ref hand);
            }
            wrist = palmAt - Vector3.Transform(_palm, hand);
        }
        return (Quaternion.Normalize(upper), Quaternion.Normalize(lower), Quaternion.Normalize(hand));
    }

    // The fingers point away from the elbow: up if the arm goes ahead, back if it goes up. The forearm takes a part of the twist, and the wrist bends only so far.
    private void TurnPalm(Vector3 to, Vector3 pole, Vector3 fore, float turned, ref Quaternion lower, ref Quaternion hand)
    {
        Quaternion straight = lower * _handOnLower;
        Quaternion turn = FrameOf(to, -pole) * _palmTurn * Quaternion.Conjugate(straight);
        float twist = 2 * MathF.Atan2(Vector3.Dot(new Vector3(turn.X, turn.Y, turn.Z), fore), turn.W);
        twist = MathF.IEEERemainder(twist, MathF.Tau);
        Quaternion twisted = Quaternion.CreateFromAxisAngle(fore, twist);
        Quaternion bend = turn * Quaternion.Conjugate(twisted);
        bend = bend.W < 0 ? -bend : bend;
        float angle = 2 * MathF.Acos(Math.Clamp(bend.W, -1, 1));
        if (angle > MostBendOfWrist)
        {
            bend = Power(bend, MostBendOfWrist / angle);
        }
        hand = Quaternion.Slerp(hand, bend * twisted * straight, turned);
        lower = Quaternion.CreateFromAxisAngle(fore, twist * ShareOfTwistInLower * turned) * lower;
    }

    // Beyond what the arm can do it gets straight ever more slowly. With an elbow that opens at once, the arm would jerk.
    private static float Soften(float far, float a, float b)
    {
        float length = a + b;
        float soft = length * Softness;
        far = far > length - soft ? length - (soft * MathF.Exp((length - soft - far) / soft)) : far;
        return Math.Clamp(far, MathF.Max(length * Nearest, MathF.Abs(a - b) * 1.05f), length * 0.9995f);
    }

    // Two turns by nearly half a turn can lie on both sides of the body. The one near that of the frame before is taken until the arm has arrived.
    private static Quaternion Blend(Quaternion clip, Quaternion reached, float weight, ref Quaternion before)
    {
        Quaternion turn = Quaternion.Normalize(reached * Quaternion.Conjugate(clip));
        if (weight >= 1 ? turn.W < 0 : Quaternion.Dot(turn, before) < 0)
        {
            turn = -turn;
        }
        before = turn;
        return Quaternion.Normalize(Power(turn, weight) * clip);
    }

    // Also for a turn by more than half a turn, which Slerp would take the other way.
    private static Quaternion Power(Quaternion turn, float share)
    {
        Vector3 axis = new(turn.X, turn.Y, turn.Z);
        float sine = axis.Length();
        return sine < 1e-6f ? Quaternion.Identity : Quaternion.CreateFromAxisAngle(axis / sine, 2 * MathF.Atan2(sine, turn.W) * share);
    }

    // How far a way is turned from that of ease, downwards and to the side, and its length.
    private Vector3 ToAngles(Vector3 way)
    {
        float far = way.Length();
        float down = Vector3.Dot(way, _easePole);
        float side = Vector3.Dot(way, _easeSide);
        float across = MathF.Sqrt((down * down) + (side * side));
        float angle = MathF.Atan2(across, Vector3.Dot(way, _ease));
        return across < 1e-6f ? new Vector3(0, 0, far) : new Vector3(down / across * angle, side / across * angle, far);
    }

    private Vector3 FromAngles(Vector3 angles, out Vector3 pole)
    {
        float angle = MathF.Sqrt((angles.X * angles.X) + (angles.Y * angles.Y));
        if (angle < 1e-6f)
        {
            pole = _easePole;
            return _ease * angles.Z;
        }
        Vector3 across = ((_easePole * angles.X) + (_easeSide * angles.Y)) / angle;
        pole = Vector3.Transform(_easePole, Quaternion.CreateFromAxisAngle(Vector3.Cross(_ease, across), angle));
        return ((_ease * MathF.Cos(angle)) + (across * MathF.Sin(angle))) * angles.Z;
    }

    // Turns +X to the first and +Y to the second as far as that is square to the first.
    private static Quaternion FrameOf(Vector3 along, Vector3 towards)
    {
        Vector3 x = Vector3.Normalize(along);
        Vector3 y = Square(towards, x);
        Vector3 z = Vector3.Cross(x, y);
        return Quaternion.CreateFromRotationMatrix(new Matrix4x4(x.X, x.Y, x.Z, 0, y.X, y.Y, y.Z, 0, z.X, z.Y, z.Z, 0, 0, 0, 0, 1));
    }

    private static Vector3 Square(Vector3 vector, Vector3 to) => Vector3.Normalize(vector - (to * (Vector3.Dot(vector, to) / to.LengthSquared())));

    private static bool IsAcross(Vector3 way) => way.LengthSquared() > 1e-8f && MathF.Abs(way.Z) < 0.7f * way.Length();
}
