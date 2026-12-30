// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using BepuPhysics;
using BepuPhysics.Collidables;
using BepuPhysics.Constraints;
using BepuUtilities.Memory;
using Ore.Physics.Ragdolls;

namespace Ore.Physics.Bepu;

/// <summary>Falling bodies on the ground of one level, each bone a capsule held to its parent by a ball joint with limits of swing and
/// twist, or of its bend. It is for one thread at a time.</summary>
/// <remarks>Only the side of the ground that can be stood on is solid, so a body that starts behind a wall falls through it.</remarks>
internal sealed partial class BepuRagdollWorld : IRagdollWorld
{
    private const int Substeps = 4;
    private const float SleepSpeed = 0.01f;
    private const int StepsBeforeSleep = 32;
    private const int NoBone = -1;

    private static readonly SpringSettings Stiff = new(30, 1);

    // With one iteration, Bepu wants about 6 x frequency x seconds of a step as substeps. Limits that are stiffer than that drive the limbs, and the body rolls on for ever.
    private static readonly SpringSettings Limits = new(15, 1);

    // Keeps limbs from swinging freely.
    private static readonly MotorSettings Friction = new(40, 1e-3f);

    private static readonly Quaternion TwistOnY = Quaternion.CreateFromAxisAngle(Vector3.UnitX, -MathF.PI / 2);

    private readonly BepuSolidGround _ground;
    private readonly BufferPool _pool = new();
    private readonly Dictionary<ulong, (StaticHandle Handle, int Version)> _statics = [];
    private readonly List<Fall?> _falls = [];
    private readonly Stack<Fall> _spare = new();
    private Simulation _world;
    private int _groundVersion = -1;
    private int _generation;
    private bool _isDisposed;

    public BepuRagdollWorld(BepuSolidGround ground)
    {
        _ground = ground;
        _world = CreateWorld();
    }

    public RagdollHandle Start(RagdollSkeleton skeleton, in RagdollStart start)
    {
        ArgumentNullException.ThrowIfNull(skeleton);
        if (!BepuSolidGround.IsFinite(start.Position) || !BepuSolidGround.IsFinite(start.Velocity) || !BepuSolidGround.IsFinite(start.AngularVelocity) || !IsTurn(start.Orientation))
        {
            throw new ArgumentException("A start is made of finite numbers.", nameof(start));
        }
        Span<BoneMotion> bones = stackalloc BoneMotion[skeleton.Bones.Length];
        Quaternion turn = Quaternion.Normalize(start.Orientation);
        for (int index = 0; index < bones.Length; index++)
        {
            RagdollBone bone = skeleton.Bones[index];
            (Vector3 position, Quaternion orientation) = bone.Parent < 0
                ? (start.Position + Vector3.Transform(bone.RestPosition, turn), Quaternion.Normalize(turn * bone.RestOrientation))
                : (bones[bone.Parent].Position + Vector3.Transform(bone.RestPosition, bones[bone.Parent].Orientation),
                    Quaternion.Normalize(bones[bone.Parent].Orientation * bone.RestOrientation));
            Vector3 fromRoot = index == 0 ? Vector3.Zero : position - bones[0].Position;
            bones[index] = new(position, orientation, start.Velocity + Vector3.Cross(start.AngularVelocity, fromRoot), start.AngularVelocity);
        }
        return Add(skeleton, bones);
    }

    public RagdollHandle Restart(RagdollSkeleton skeleton, in RagdollMotion motion)
    {
        ArgumentNullException.ThrowIfNull(skeleton);
        ReadOnlySpan<BoneMotion> bones = motion.AsSpan();
        if (bones.Length != skeleton.Bones.Length)
        {
            throw new ArgumentException($"The skeleton has {skeleton.Bones.Length} bones, and the motion {bones.Length}.", nameof(motion));
        }
        foreach (BoneMotion bone in bones)
        {
            if (!BepuSolidGround.IsFinite(bone.Position) || !BepuSolidGround.IsFinite(bone.Velocity) || !BepuSolidGround.IsFinite(bone.AngularVelocity) || !IsTurn(bone.Orientation))
            {
                throw new ArgumentException("A motion is made of finite numbers.", nameof(motion));
            }
        }
        return Add(skeleton, bones);
    }

    public void Push(RagdollHandle handle, Vector3 impulse, Vector3 at)
    {
        Fall fall = FallOf(handle);
        if (!BepuSolidGround.IsFinite(impulse) || !BepuSolidGround.IsFinite(at))
        {
            throw new ArgumentException("A push is made of finite numbers.", nameof(impulse));
        }
        int nearest = 0;
        float least = float.PositiveInfinity;
        for (int index = 0; index < fall.Skeleton.Bones.Length; index++)
        {
            float distance = Vector3.DistanceSquared(_world.Bodies[fall.Bodies[index]].Pose.Position, at);
            (nearest, least) = distance < least ? (index, distance) : (nearest, least);
        }
        BodyReference body = _world.Bodies[fall.Bodies[nearest]];
        body.Awake = true;
        body.ApplyImpulse(impulse, at - body.Pose.Position);
    }

    // The bone hangs from a body without mass or shape that moves evenly to the point, so that it has the speed of its way when it is let go.
    public void Hold(RagdollHandle handle, int bone, Vector3 at)
    {
        Fall fall = FallOf(handle);
        ArgumentOutOfRangeException.ThrowIfNegative(bone);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(bone, fall.Skeleton.Bones.Length);
        if (!BepuSolidGround.IsFinite(at))
        {
            throw new ArgumentException("A point is made of finite numbers.", nameof(at));
        }
        BodyReference body = _world.Bodies[fall.Bodies[bone]];
        body.Awake = true;
        if (fall.HeldBone != bone)
        {
            LetGo(fall);
            RagdollBone held = fall.Skeleton.Bones[bone];
            RigidPose pose = new(OriginOf(body.Pose, held), Quaternion.Identity);
            fall.Holder = _world.Bodies.Add(BodyDescription.CreateKinematic(pose, default(CollidableDescription), new BodyActivityDescription(-1)));
            fall.Hold = _world.Solver.Add(
                fall.Holder,
                fall.Bodies[bone],
                new BallSocket { LocalOffsetA = Vector3.Zero, LocalOffsetB = new(0, -held.LengthMeters / 2, 0), SpringSettings = Stiff });
            fall.HeldBone = bone;
            if (fall.IsDriven)
            {
                Support(fall);
            }
        }
        fall.HeldAt = at;
    }

    public void LetGo(RagdollHandle handle) => LetGo(FallOf(handle));

    public void Advance(float seconds)
    {
        ObjectDisposedException.ThrowIf(_isDisposed, this);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(seconds);
        ShareGround();
        foreach (Fall? fall in _falls)
        {
            if (fall is { HeldBone: not NoBone })
            {
                BodyReference holder = _world.Bodies[fall.Holder];
                holder.Velocity.Linear = (fall.HeldAt - holder.Pose.Position) / seconds;
            }
        }
        _world.Timestep(seconds);
    }

    public bool IsSettled(RagdollHandle handle)
    {
        Fall fall = FallOf(handle);
        for (int index = 0; index < fall.Skeleton.Bones.Length; index++)
        {
            if (_world.Bodies[fall.Bodies[index]].Awake)
            {
                return false;
            }
        }
        return true;
    }

    public void ReadPose(RagdollHandle handle, Span<BonePose> poses)
    {
        Fall fall = FallOf(handle);
        int count = fall.Skeleton.Bones.Length;
        if (poses.Length < count)
        {
            throw new ArgumentException($"The body has {count} bones.", nameof(poses));
        }
        for (int index = 0; index < count; index++)
        {
            RigidPose pose = _world.Bodies[fall.Bodies[index]].Pose;
            poses[index] = new(OriginOf(pose, fall.Skeleton.Bones[index]), pose.Orientation);
        }
    }

    public void ReadMotion(RagdollHandle handle, out RagdollMotion motion)
    {
        Fall fall = FallOf(handle);
        Span<BoneMotion> bones = stackalloc BoneMotion[fall.Skeleton.Bones.Length];
        for (int index = 0; index < bones.Length; index++)
        {
            BodyReference body = _world.Bodies[fall.Bodies[index]];
            RigidPose pose = body.Pose;
            BodyVelocity velocity = body.Velocity;
            Vector3 origin = OriginOf(pose, fall.Skeleton.Bones[index]);
            bones[index] = new(origin, pose.Orientation, velocity.Linear + Vector3.Cross(velocity.Angular, origin - pose.Position), velocity.Angular);
        }
        motion = new RagdollMotion(bones);
    }

    public void Carry(RagdollHandle handle, Vector3 around, Quaternion turn, Vector3 shift)
    {
        Fall fall = FallOf(handle);
        for (int index = 0; index < fall.Skeleton.Bones.Length; index++)
        {
            BodyReference body = _world.Bodies[fall.Bodies[index]];
            ref RigidPose pose = ref body.Pose;
            pose.Position = around + shift + Vector3.Transform(pose.Position - around, turn);
            pose.Orientation = Quaternion.Normalize(turn * pose.Orientation);
            ref BodyVelocity velocity = ref body.Velocity;
            velocity.Linear = Vector3.Transform(velocity.Linear, turn);
            velocity.Angular = Vector3.Transform(velocity.Angular, turn);
            body.UpdateBounds();
        }
        if (fall.HeldBone != NoBone)
        {
            ref RigidPose holder = ref _world.Bodies[fall.Holder].Pose;
            holder.Position = around + shift + Vector3.Transform(holder.Position - around, turn);
            fall.HeldAt = around + shift + Vector3.Transform(fall.HeldAt - around, turn);
        }
    }

    public void Remove(RagdollHandle handle)
    {
        Fall fall = FallOf(handle);
        LetGo(fall);
        StopDriving(fall);
        for (int index = 0; index < fall.JointCount; index++)
        {
            _world.Solver.Remove(fall.Joints[index]);
        }
        for (int index = 0; index < fall.Skeleton.Bones.Length; index++)
        {
            TypedIndex shape = _world.Bodies[fall.Bodies[index]].Collidable.Shape;
            _world.Bodies.Remove(fall.Bodies[index]);
            _world.Shapes.Remove(shape);
        }
        _falls[handle.Value] = null;
        _spare.Push(fall);
    }

    public void Clear()
    {
        ObjectDisposedException.ThrowIf(_isDisposed, this);
        foreach (Fall? fall in _falls)
        {
            if (fall is not null)
            {
                _spare.Push(fall);
            }
        }
        _falls.Clear();
        _world.Dispose();
        _pool.Clear();
        _statics.Clear();
        _groundVersion = -1;
        _world = CreateWorld();
    }

    public void Dispose()
    {
        if (!_isDisposed)
        {
            _isDisposed = true;
            _world.Dispose();
            _pool.Clear();
        }
    }

    private static Vector3 HalfAlong(in RagdollBone bone, Quaternion orientation) => Vector3.Transform(new Vector3(0, bone.LengthMeters / 2, 0), orientation);

    private static Vector3 OriginOf(in RigidPose pose, in RagdollBone bone) => pose.Position - HalfAlong(bone, pose.Orientation);

    // Near enough to a length of one to be normalised, and not so large that its length overflows.
    private static bool IsTurn(Quaternion value) =>
        float.IsFinite(value.X) && float.IsFinite(value.Y) && float.IsFinite(value.Z) && float.IsFinite(value.W)
        && value.LengthSquared() is >= 0.5f and <= 2;

    private Simulation CreateWorld()
    {
        Simulation world = Simulation.Create(_pool, new RagdollContacts(), new RagdollMotionCallbacks(), new SolveDescription(1, Substeps));
        world.Deterministic = true;
        return world;
    }

    private void ShareGround()
    {
        if (_ground.Version != _groundVersion)
        {
            _ground.SharePieces(_world, _statics);
            _groundVersion = _ground.Version;
        }
    }

    private RagdollHandle Add(RagdollSkeleton skeleton, ReadOnlySpan<BoneMotion> bones)
    {
        ObjectDisposedException.ThrowIf(_isDisposed, this);
        ShareGround();
        Fall fall = _spare.TryPop(out Fall? spare) ? spare : new Fall();
        fall.Skeleton = skeleton;
        fall.JointCount = 0;
        fall.HeldBone = NoBone;
        (fall.IsDriven, fall.IsSupported) = (false, false);
        float shares = 0;
        foreach (RagdollBone bone in skeleton.Bones)
        {
            shares += bone.MassShare;
        }
        for (int index = 0; index < bones.Length; index++)
        {
            RagdollBone bone = skeleton.Bones[index];
            BoneMotion motion = bones[index];
            Capsule capsule = new(bone.RadiusMeters, bone.LengthMeters);
            Quaternion orientation = Quaternion.Normalize(motion.Orientation);
            Vector3 centre = motion.Position + HalfAlong(bone, orientation);
            BodyVelocity velocity = new(motion.Velocity + Vector3.Cross(motion.AngularVelocity, centre - motion.Position), motion.AngularVelocity);
            fall.Bodies[index] = _world.Bodies.Add(BodyDescription.CreateDynamic(
                new RigidPose(centre, orientation),
                velocity,
                capsule.ComputeInertia(skeleton.MassKilograms * bone.MassShare / shares),
                _world.Shapes.Add(capsule),
                new BodyActivityDescription(SleepSpeed, StepsBeforeSleep)));
            if (bone.Parent >= 0)
            {
                Join(fall, skeleton, index, Quaternion.Conjugate(Quaternion.Normalize(bones[bone.Parent].Orientation)) * orientation);
            }
        }
        fall.Generation = ++_generation;
        int slot = _falls.IndexOf(null);
        if (slot < 0)
        {
            slot = _falls.Count;
            _falls.Add(fall);
        }
        else
        {
            _falls[slot] = fall;
        }
        return new RagdollHandle(slot, fall.Generation);
    }

    // The joint is at the origin of the child, which is where its rest pose puts it in the frame of the parent. A clip can turn it beyond its limits, and
    // the solver would throw it back.
    private void Join(Fall fall, RagdollSkeleton skeleton, int child, Quaternion turn)
    {
        RagdollBone bone = skeleton.Bones[child];
        RagdollBone parent = skeleton.Bones[bone.Parent];
        BodyHandle a = fall.Bodies[bone.Parent];
        BodyHandle b = fall.Bodies[child];
        Vector3 inParent = bone.RestPosition - new Vector3(0, parent.LengthMeters / 2, 0);
        Vector3 inChild = new(0, -bone.LengthMeters / 2, 0);
        Quaternion fromRest = Quaternion.Normalize(Quaternion.Conjugate(Quaternion.Normalize(bone.RestOrientation)) * turn);
        // A joint that bends one way is limited about the axis of its bend as others are about the bone.
        (Vector3 axis, Quaternion toAxis, float least, float most) = bone.BendAxis is { } bend
            ? (Vector3.Normalize(bend), BasisAbout(Vector3.Normalize(bend)), bone.BendLeastRadians, bone.BendMostRadians)
            : (Vector3.UnitY, TwistOnY, bone.TwistLeastRadians, bone.TwistMostRadians);
        float swing = MathF.Acos(Math.Clamp(Vector3.Dot(Vector3.Transform(axis, fromRest), axis), -1, 1));
        float twist = MathF.IEEERemainder(2 * MathF.Atan2(Vector3.Dot(new(fromRest.X, fromRest.Y, fromRest.Z), axis), fromRest.W), MathF.Tau);
        Add(fall, a, b, new BallSocket { LocalOffsetA = inParent, LocalOffsetB = inChild, SpringSettings = Stiff });
        Add(fall, a, b, new SwingLimit
        {
            AxisLocalA = Vector3.Transform(axis, Quaternion.Normalize(bone.RestOrientation)),
            AxisLocalB = axis,
            MaximumSwingAngle = MathF.Max(bone.SwingRadians, swing),
            SpringSettings = Limits,
        });
        Add(fall, a, b, new TwistLimit
        {
            LocalBasisA = Quaternion.Normalize(bone.RestOrientation * toAxis),
            LocalBasisB = toAxis,
            MinimumAngle = MathF.Min(least, twist),
            MaximumAngle = MathF.Max(most, twist),
            SpringSettings = Limits,
        });
        Add(fall, a, b, new AngularMotor { TargetVelocityLocalA = Vector3.Zero, Settings = Friction });
    }

    // Bepu measures a twist about the Z axis of a basis.
    private static Quaternion BasisAbout(Vector3 axis)
    {
        Vector3 across = Vector3.Normalize(Vector3.Cross(MathF.Abs(axis.Y) < 0.9f ? Vector3.UnitY : Vector3.UnitX, axis));
        Vector3 up = Vector3.Cross(axis, across);
        return Quaternion.CreateFromRotationMatrix(new(across.X, across.Y, across.Z, 0, up.X, up.Y, up.Z, 0, axis.X, axis.Y, axis.Z, 0, 0, 0, 0, 1));
    }

    private void Add<TConstraint>(Fall fall, BodyHandle a, BodyHandle b, in TConstraint joint)
        where TConstraint : unmanaged, ITwoBodyConstraintDescription<TConstraint>
    {
        fall.Joints[fall.JointCount++] = _world.Solver.Add(a, b, joint);
    }

    private void LetGo(Fall fall)
    {
        if (fall.HeldBone == NoBone)
        {
            return;
        }
        BodyReference body = _world.Bodies[fall.Bodies[fall.HeldBone]];
        body.Awake = true;
        _world.Solver.Remove(fall.Hold);
        StopSupporting(fall);
        _world.Bodies.Remove(fall.Holder);
        fall.HeldBone = NoBone;
    }

    private Fall FallOf(RagdollHandle handle)
    {
        ObjectDisposedException.ThrowIf(_isDisposed, this);
        return (uint)handle.Value < (uint)_falls.Count && _falls[handle.Value] is { } fall && fall.Generation == handle.Generation
            ? fall
            : throw new ArgumentException("There is no such body.", nameof(handle));
    }

    private sealed partial class Fall
    {
        public RagdollSkeleton Skeleton { get; set; } = null!;

        public BodyHandle[] Bodies { get; } = new BodyHandle[RagdollMotion.MostBones];

        public ConstraintHandle[] Joints { get; } = new ConstraintHandle[RagdollMotion.MostBones * 4];

        public int JointCount { get; set; }

        public int HeldBone { get; set; }

        public Vector3 HeldAt { get; set; }

        public BodyHandle Holder { get; set; }

        public ConstraintHandle Hold { get; set; }

        public int Generation { get; set; }
    }
}
