// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Microsoft.Extensions.Logging;
using Ore.Navigation;
using Ore.Physics;
using Ore.Physics.Ragdolls;
using Ore.Physics.Shapes;
using Ore.Simulation.Actors;
using Ore.Simulation.Movement;
using Ore.Simulation.Ragdolls;
using Ore.Simulation.State;

namespace Ore.Simulation.Rules;

/// <summary>Lets bodies fall as ragdolls, and puts them where the root bone comes down.</summary>
internal sealed partial class FallRunner : IBodyMechanism
{
    // How far above and below the root bone the ground is looked for.
    private const float GroundReach = 2;

    // Where a blow lands, as a share of the height of the body.
    private const float PushHeight = 0.6f;

    // How far from where the body lies somebody who comes back is set down at most.
    private const float MostMetersToRoom = 2;

    // Somebody is down once no bone is higher than this share of the height of the root bone in the rest pose. The root alone says too little, since
    // many sink to their knees first.
    private const float HeightOfFallen = 0.5f;

    private readonly List<Fall> _falls = [];
    private readonly List<(EntityId Actor, bool ComesBack)> _fallConditions = [];
    private readonly Dictionary<EntityId, Vector3> _deathPushes = [];
    private readonly Dictionary<EntityId, LimpThrow> _deathThrows = [];
    private readonly Dictionary<EntityId, Vector3> _deathVelocities = [];

    // The first moment of a step counts, since what lands after it may have ended what they did. Null for somebody who stands.
    private readonly Dictionary<EntityId, ClipMoment?> _deathClips = [];
    private readonly HashSet<string> _unknownClips = new(StringComparer.Ordinal);
    private readonly BonePose[] _fallPose = new BonePose[RagdollMotion.MostBones];
    private readonly RuleRunner _runner;
    private readonly RuleSchema _schema;
    private readonly ILogger _logger;
    private readonly IRagdollWorld? _ragdolls;
    private readonly ISolidGround? _fallGround;

    public FallRunner(RuleRunner runner, RuleSchema schema, ILogger logger, WorldPhysics? physics)
    {
        (_runner, _schema, _logger) = (runner, schema, logger);
        if (schema.Falls is not null && physics?.Ragdolls is { } ragdolls)
        {
            _ragdolls = ragdolls;
            _fallGround = physics.Ground;
            ragdolls.Clear();
        }
        else if (schema.Falls is { IsUsed: true })
        {
            RuleLog.NoRagdolls(logger);
        }
    }

    internal void NoteCondition(EntityId actor, bool comesBack, bool wasDown)
    {
        if (_ragdolls is not null)
        {
            _fallConditions.Add((actor, comesBack));
            // The walk ends with the death, and its velocity with it before the fall starts.
            if (_runner.Store.TryGet(actor, _schema.Velocity, out Vector3 velocity))
            {
                _deathVelocities[actor] = velocity;
            }
            if (comesBack)
            {
                _deathClips.Remove(actor);
            }
            // What it does ends with the death as well.
            else if (_runner.ConditionOf(actor) == LifeCondition.Dead && _schema.Falls!.TryFind(_runner.View, actor, out DeathBody death, out _))
            {
                NoteClip(actor, death, wasDown);
            }
        }
    }

    private void NoteClip(EntityId actor, DeathBody death, bool wasDown)
    {
        if (!_deathClips.TryAdd(actor, null))
        {
            return;
        }
        RagdollFalls falls = _schema.Falls!;
        if (falls.FindClips(death) is not { } clips || (wasDown ? clips.Lies : FindClip(falls, actor, clips)) is not { } moment)
        {
            return;
        }
        if (clips.Has(moment.Clip))
        {
            _deathClips[actor] = moment;
        }
        else if (_unknownClips.Add(moment.Clip))
        {
            RuleLog.NoPoses(_logger, death.Skeleton!.Id.Value, moment.Clip);
        }
    }

    private ClipMoment? FindClip(RagdollFalls falls, EntityId actor, PosedClips clips)
    {
        try
        {
            return falls.ClipOf?.Invoke(_runner.View, actor, clips.Poses);
        }
        catch (Exception error)
        {
            _runner.Report("ore:ragdoll", default, error);
            return null;
        }
    }

    internal void NoteDeathPush(EntityId actor, Vector3 push)
    {
        if (_ragdolls is not null)
        {
            _deathPushes[actor] = push;
        }
    }

    internal void NoteThrow(EntityId actor, LimpThrow away)
    {
        if (_ragdolls is not null)
        {
            NoteMoment(actor);
            _deathThrows[actor] = away;
        }
    }

    /// <summary>Lets those fall who have died or gone limp since the last time, and stops the fall of those who came back or stand up.</summary>
    [NoAllocation]
    public void AfterLanding()
    {
        if (_ragdolls is null || _fallConditions.Count + _begun.Count + _ended.Count + _deathClips.Count + _deathVelocities.Count + _deathThrows.Count == 0)
        {
            return;
        }
        RagdollFalls falls = _schema.Falls!;
        // Before the dead, who take no room from them.
        BeginLimp();
        foreach ((EntityId actor, bool comesBack) in _fallConditions)
        {
            if (!_runner.Exists(actor))
            {
                continue;
            }
            if (_runner.ConditionOf(actor) != LifeCondition.Dead)
            {
                // Also one that lies without a pose, whose fall had led it anywhere too.
                if (comesBack && falls.TryFind(_runner.View, actor, out _, out _))
                {
                    StopFall(actor);
                    _runner.Store.Clear(actor, falls.Fallen);
                    SetDownWhereThereIsRoom(actor);
                }
                continue;
            }
            if (FindFall(actor) is >= 0 and int limp && _falls[limp].IsLiving)
            {
                GoOnDead(limp);
                continue;
            }
            // Who is away lies where it died, as in a world without ragdolls.
            if (_runner.IsAway(actor) || _runner.Store.Has(actor, falls.Falling) || _runner.Store.Has(actor, falls.Fallen)
                || !falls.TryFind(_runner.View, actor, out DeathBody death, out RagdollSkeleton skeleton)
                || !_runner.Store.TryGet(actor, _schema.Place, out NavigationPlace place))
            {
                continue;
            }
            if (!TryMakeRoom())
            {
                continue;
            }
            Vector3 push = _deathPushes.GetValueOrDefault(actor);
            Vector3 velocity = _deathVelocities.GetValueOrDefault(actor);
            Vector3 angularVelocity = default;
            float seconds = death.SettleSeconds;
            if (_deathThrows.TryGetValue(actor, out LimpThrow? away))
            {
                (velocity, angularVelocity) = FindThrow(away, skeleton);
                push = default;
                // Or they would be held in the air.
                seconds += away.Seconds;
            }
            else if (_runner.TryGetSpeedForBones(actor, out Vector3 ofFlight, out bool hasJustBegun))
            {
                velocity = ofFlight;
                // The blow that killed threw the body too, and counts once.
                push = hasJustBegun ? default : push;
            }
            RagdollHandle handle = Start(actor, death, skeleton, place, velocity, angularVelocity);
            Push(actor, handle, push);
            AddFall(new Fall(actor, handle, skeleton.Bones.Length));
            _runner.Store.Set(actor, falls.Falling, new Falling(TickAfter(seconds)));
        }
        EndLimp();
        _fallConditions.Clear();
        _deathPushes.Clear();
        _deathThrows.Clear();
        _deathVelocities.Clear();
        _deathClips.Clear();
    }

    [NoAllocation]
    private bool TryMakeRoom()
    {
        if (_falls.Count < _schema.Falls!.MostFalling)
        {
            return true;
        }
        int held = FindToHold();
        if (held < 0)
        {
            return false;
        }
        SettleFall(held);
        return true;
    }

    [NoAllocation]
    private RagdollHandle Start(EntityId actor, DeathBody death, RagdollSkeleton skeleton, in NavigationPlace place, Vector3 velocity, Vector3 angularVelocity = default)
    {
        RagdollStart start = new(place.Position, Quaternion.CreateFromAxisAngle(Vector3.UnitY, _runner.Store.Get(actor, _schema.Facing)), velocity) { AngularVelocity = angularVelocity };
        return _schema.Falls!.FindClips(death) is { } clips ? StartInPose(actor, clips, skeleton, start) : _ragdolls!.Start(skeleton, start);
    }

    [NoAllocation]
    private void Push(EntityId actor, RagdollHandle handle, Vector3 push)
    {
        if (push != Vector3.Zero)
        {
            float height = _runner.Store.TryGet(actor, _schema.Body, out CylinderShape body) ? body.Height : 0;
            _ragdolls!.Push(handle, push, _runner.Store.Get(actor, _schema.Place).Position + (Vector3.UnitY * height * PushHeight));
        }
    }

    [NoAllocation]
    private long TickAfter(float seconds) => _runner.Tick + (long)Math.Ceiling(seconds * _runner.TicksPerSecond);

    [NoAllocation]
    private RagdollHandle StartInPose(EntityId actor, PosedClips clips, RagdollSkeleton skeleton, in RagdollStart start)
    {
        Span<BoneMotion> bones = stackalloc BoneMotion[RagdollMotion.MostBones];
        bones = bones[..skeleton.Bones.Length];
        clips.Read(_deathClips.GetValueOrDefault(actor), 1f / _runner.TicksPerSecond, bones);
        Vector3 root = bones[0].Position;
        foreach (ref BoneMotion bone in bones)
        {
            Vector3 fromRoot = Vector3.Transform(bone.Position - root, start.Orientation);
            bone = new(
                start.Position + Vector3.Transform(bone.Position, start.Orientation),
                Quaternion.Normalize(start.Orientation * bone.Orientation),
                start.Velocity + Vector3.Cross(start.AngularVelocity, fromRoot) + Vector3.Transform(bone.Velocity, start.Orientation),
                start.AngularVelocity + Vector3.Transform(bone.AngularVelocity, start.Orientation));
        }
        return _ragdolls!.Restart(skeleton, new RagdollMotion(bones));
    }

    /// <summary>Moves the falling bodies by one step, and holds those where they are that have come to rest.</summary>
    [NoAllocation]
    public void Advance(StepPhase phase)
    {
        if (phase != StepPhase.Movement)
        {
            return;
        }
        if (_limps.Uses.Count > 0)
        {
            PullLimp();
            EndStiff();
        }
        if (_ragdolls is null || _falls.Count == 0)
        {
            return;
        }
        _ragdolls.Advance(1f / _runner.TicksPerSecond);
        RagdollFalls falls = _schema.Falls!;
        for (int index = 0; index < _falls.Count; index++)
        {
            (EntityId body, RagdollHandle handle, _) = _falls[index];
            if (!_runner.Store.Exists(body))
            {
                _ragdolls.Remove(handle);
                _falls.RemoveAt(index--);
                continue;
            }
            if (_falls[index] is { IsLiving: true, IsThrown: false } && IsHeld(body))
            {
                continue;
            }
            _ragdolls.ReadPose(handle, _fallPose);
            FollowRoot(body, _fallPose[0].Position);
            if (_falls[index].IsLiving)
            {
                SettleLimp(index);
            }
            else if (_ragdolls.IsSettled(handle) || _runner.Tick >= _runner.Store.Get(body, falls.Falling).SettleTick)
            {
                SettleFall(index--);
            }
        }
        if (_limps.Uses.Count > 0)
        {
            _runner.LandAll();
        }
    }

    /// <summary>Writes the motion of each falling body into its state for a save, and starts them again from exactly that, as a loaded
    /// world does.</summary>
    public void Cut()
    {
        // Also with nothing falling, so that the ragdoll world starts as fresh as that of a loaded world.
        if (_ragdolls is null)
        {
            return;
        }
        RagdollFalls falls = _schema.Falls!;
        foreach ((EntityId body, RagdollHandle handle, _) in _falls)
        {
            _ragdolls.ReadMotion(handle, out RagdollMotion motion);
            _runner.Store.Set(body, falls.Falling, _runner.Store.Get(body, falls.Falling) with { Motion = motion });
        }
        _ragdolls.Clear();
        RestartFalls();
    }

    /// <summary>Lets the bodies of a loaded world fall on, in the order of the entities. One that cannot lies where it is.</summary>
    public void Load()
    {
        if (_schema.Falls is not { } falls)
        {
            return;
        }
        _begun.Clear();
        _falls.Clear();
        foreach (EntityId body in _runner.Store.With(falls.Falling))
        {
            _falls.Add(new Fall(body, default, 0));
        }
        _falls.Sort(static (left, right) => left.Body.Serial.CompareTo(right.Body.Serial));
        if (_ragdolls is null)
        {
            foreach ((EntityId body, _, _) in _falls)
            {
                _runner.Store.Clear(body, falls.Falling);
            }
            _falls.Clear();
            return;
        }
        RestartFalls();
    }

    private void RestartFalls()
    {
        RagdollFalls falls = _schema.Falls!;
        for (int index = 0; index < _falls.Count; index++)
        {
            EntityId body = _falls[index].Body;
            Falling falling = _runner.Store.Get(body, falls.Falling);
            bool isLiving = _runner.ConditionOf(body) != LifeCondition.Dead;
            Limp? limp = isLiving && TryFindLimp(body, out EntityId use) ? LimpOf(use) : null;
            if (falls.TryFindSkeleton(_runner.View, body, out DeathBody death, out RagdollSkeleton skeleton) && falling.Motion.Count == skeleton.Bones.Length
                && (isLiving ? limp is not null : death.Kind == DeathBodyKind.Ragdoll))
            {
                RagdollHandle handle = _ragdolls!.Restart(skeleton, falling.Motion);
                _falls[index] = limp is null ? new Fall(body, handle, skeleton.Bones.Length) : MakeLimpFall(body, handle, limp, death, skeleton);
                continue;
            }
            _runner.Store.Clear(body, falls.Falling);
            _falls.RemoveAt(index--);
        }
    }

    /// <inheritdoc cref="WorldView.TryReadBones"/>
    [NoAllocation]
    internal bool TryReadBones(EntityId body, Span<BonePose> poses, out int count)
    {
        if (poses.Length < RagdollMotion.MostBones)
        {
            throw TooFewBones(nameof(poses));
        }
        count = 0;
        if (_schema.Falls is not { } falls)
        {
            return false;
        }
        if (FindFall(body) is >= 0 and int at)
        {
            _ragdolls!.ReadPose(_falls[at].Handle, poses);
            count = _falls[at].Bones;
            return true;
        }
        if (!_runner.Store.TryGet(body, falls.Fallen, out FallenPose fallen))
        {
            return false;
        }
        count = fallen.Count;
        (Vector3 place, Quaternion facing) = LiesAt(body);
        for (int index = 0; index < count; index++)
        {
            BonePose bone = fallen.AsSpan()[index];
            poses[index] = new(place + Vector3.Transform(bone.Position, facing), facing * bone.Orientation);
        }
        return true;
    }

    // Text only for the exception that it throws.
    [IgnoreAllocation]
    private static ArgumentException TooFewBones(string name) => new($"There is room for {RagdollMotion.MostBones} bones.", name);

    /// <summary>Whether the bones have taken over what threw the body.</summary>
    [NoAllocation]
    internal bool IsThrownByBones(EntityId body) => FindFall(body) is >= 0 and int index && _falls[index] is { IsLiving: false } or { IsThrown: true };

    [NoAllocation]
    internal bool IsRagdoll(EntityId body) => _schema.Falls is { } falls && (FindFall(body) >= 0 || _runner.Store.Has(body, falls.Fallen));

    // The dead can lie where nobody stands: close to a wall, or in the way of others.
    [IgnoreAllocation]
    private void SetDownWhereThereIsRoom(EntityId body)
    {
        // Who is away finds room when it returns.
        if (_runner.IsAway(body) || !_runner.Store.TryGet(body, _schema.Place, out NavigationPlace place) || !_runner.Store.Has(body, _schema.Body))
        {
            return;
        }
        if (_runner.OnGround.TryFindRoom(body, place, MostMetersToRoom, out NavigationPlace room) && room != place)
        {
            _runner.OnGround.SetDown(body, room, facing: null);
        }
    }

    // The bones know nothing of doors and of where one can walk, so the place goes along the ground as that of a fling does. Whoever died off the
    // ground, such as in the air, lies below the root.
    private void FollowRoot(EntityId body, Vector3 root)
    {
        NavigationPlace before = _runner.Store.Get(body, _schema.Place);
        NavigationPlace place;
        if (_runner.Platforms.TryGetPlatform(body, out EntityId platform))
        {
            place = _runner.Platforms.MoveAlong(body, platform, before, new(root.X - before.Position.X, 0, root.Z - before.Position.Z));
        }
        else if (!_runner.OnGround.TryMoveAlong(body, root, out place))
        {
            float height = _fallGround is not null && _fallGround.TryFindGround(root, GroundReach, out GroundHit ground) ? ground.Height : before.Position.Y;
            place = new(new Vector3(root.X, height, root.Z));
        }
        if (place.Position != before.Position)
        {
            _runner.AddCause(body, BodyChangeCauses.Falling);
            _runner.OnGround.SetPlace(body, place, _runner.Store.Get(body, _schema.Facing));
        }
    }

    private void SettleFall(int index)
    {
        RagdollFalls falls = _schema.Falls!;
        (EntityId body, RagdollHandle handle, int count) = _falls[index];
        _ragdolls!.ReadPose(handle, _fallPose);
        (Vector3 place, Quaternion facing) = LiesAt(body);
        Quaternion back = Quaternion.Conjugate(facing);
        foreach (ref BonePose bone in _fallPose.AsSpan(0, count))
        {
            bone = Shorten(new(Vector3.Transform(bone.Position - place, back), back * bone.Orientation));
        }
        _runner.Store.Set(body, falls.Fallen, new FallenPose(_fallPose.AsSpan(0, count)));
        _runner.Store.Clear(body, falls.Falling);
        _ragdolls.Remove(handle);
        _falls.RemoveAt(index);
    }

    // To a millimetre, since a record of a region has a pose for each of its dead.
    private static BonePose Shorten(in BonePose bone)
    {
        (Vector3 at, Quaternion turn) = bone;
        return new(
            new(MathF.Round(at.X, 3), MathF.Round(at.Y, 3), MathF.Round(at.Z, 3)),
            new(MathF.Round(turn.X, 3), MathF.Round(turn.Y, 3), MathF.Round(turn.Z, 3), MathF.Round(turn.W, 3)));
    }

    private (Vector3 Place, Quaternion Facing) LiesAt(EntityId body) =>
        (_runner.Store.Get(body, _schema.Place).Position, Quaternion.CreateFromAxisAngle(Vector3.UnitY, _runner.Store.Get(body, _schema.Facing)));

    /// <summary>Takes a body that still falls along with the platform that it is on, or to where it is put, so that it falls on there.</summary>
    public void Carry(EntityId body, in PlatformRunner.Shift shift)
    {
        if (FindFall(body) is >= 0 and int index)
        {
            _ragdolls!.Carry(_falls[index].Handle, shift.From, Quaternion.CreateFromAxisAngle(Vector3.UnitY, shift.Turn), shift.To - shift.From);
            _falls[index] = _falls[index] with { Stood = _runner.Store.Get(body, _schema.Place).Position };
        }
    }

    [NoAllocation]
    public void NoteRemoved(EntityId entity) => StopFall(entity);

    // Who goes away in the middle of a fall has no pose to lie in, and may be all but standing. The host shows the end of its clip.
    public void NoteAway(EntityId entity, bool isAway)
    {
        if (isAway)
        {
            StopFall(entity);
        }
    }

    [NoAllocation]
    private void StopFall(EntityId body)
    {
        int index = FindFall(body);
        if (index >= 0)
        {
            _ragdolls!.Remove(_falls[index].Handle);
            _falls.RemoveAt(index);
            _runner.Store.Clear(body, _schema.Falls!.Falling);
        }
    }

    [NoAllocation]
    private int FindFall(EntityId body)
    {
        for (int index = 0; index < _falls.Count; index++)
        {
            if (_falls[index].Body == body)
            {
                return index;
            }
        }
        return -1;
    }

    // The fall nearest to its end of those who are down already, or -1.
    private int FindToHold()
    {
        RagdollFalls falls = _schema.Falls!;
        int nearest = -1;
        long nearestEnd = long.MaxValue;
        for (int index = 0; index < _falls.Count; index++)
        {
            (EntityId body, RagdollHandle handle, int count) = _falls[index];
            long end = _runner.Store.Get(body, falls.Falling).SettleTick;
            if (_falls[index].IsLiving || end >= nearestEnd || !falls.TryFind(_runner.View, body, out _, out RagdollSkeleton skeleton))
            {
                continue;
            }
            _ragdolls!.ReadPose(handle, _fallPose);
            float highest = float.MinValue;
            foreach (ref readonly BonePose bone in _fallPose.AsSpan(0, count))
            {
                highest = MathF.Max(highest, bone.Position.Y);
            }
            if (highest - _runner.Store.Get(body, _schema.Place).Position.Y <= skeleton.Bones[0].RestPosition.Y * HeightOfFallen)
            {
                (nearest, nearestEnd) = (index, end);
            }
        }
        return nearest;
    }

    private void AddFall(in Fall fall)
    {
        int index = 0;
        while (index < _falls.Count && _falls[index].Body.Serial < fall.Body.Serial)
        {
            index++;
        }
        _falls.Insert(index, fall);
    }

    private readonly record struct Fall(EntityId Body, RagdollHandle Handle, int Bones)
    {
        public bool IsLiving { get; init; }

        // Of somebody living: nothing holds the bones, and the place follows them from the start.
        public bool IsThrown { get; init; }

        // Of somebody living: the bone that follows the place while something moves the body, where that has its origin in the rest pose, in the frame of the body, and where the body
        // stood when the bones moved last.
        public int HeldBone { get; init; }

        public Vector3 AtRest { get; init; }

        public Vector3 Stood { get; init; }

        // Of somebody living who fights whatever holds them, or null.
        public Struggle? Struggle { get; init; }
    }
}
