// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Navigation;
using Ore.Physics;
using Ore.Physics.Ragdolls;
using Ore.Simulation.Actors;
using Ore.Simulation.Ragdolls;
using Ore.Simulation.State;

namespace Ore.Simulation.Rules;

/// <content>The living who are limp: while something moves the body the bones hang from its place, and then the place follows them.</content>
internal sealed partial class FallRunner
{
    // How fast the held bone comes to its height above the place, such as of somebody who is lifted from where they lie, in metres per second.
    private const float SpeedToRest = 2;

    // In metres per second. Whoever is thrown farther than this allows is in the air for longer, since one who comes down faster tumbles.
    private const float MostSpeedAlong = 7;

    // The most with which a blow throws the hips down or up if nobody says how high, in metres per second. More up looks like a leap.
    private const float MostSpeedDown = 1;
    private const float MostSpeedUp = 3;

    // How much farther a body goes for each metre per second once it is on the ground.
    private const float SecondsOfSlide = 0.1f;

    // Whoever has their hips near the ground already, such as a snake, would be there at once, and nothing would limit how fast they turn and slide.
    private const float LeastSecondsOfThrow = 0.2f;

    // In radians.
    private const float TurnToLie = 1.25f;

    private readonly StepRules _limps = new();

    // Since the last landing.
    private readonly List<EntityId> _begun = [];
    private readonly List<EntityId> _ended = [];

    internal void NoteLimp(EntityId body, EntityId use, bool isListed)
    {
        if (!isListed)
        {
            _limps.Remove(body, use);
            return;
        }
        _limps.Add(body, use);
        if (_ragdolls is not null)
        {
            _begun.Add(body);
        }
    }

    // It is listed until the end of the step.
    [NoAllocation]
    internal void NoteEnd(EntityId use)
    {
        if (_ragdolls is not null && _limps.Uses.Count > 0 && _runner.Store.Get(use, _schema.Rule).Declaration.Rule is LimpRule)
        {
            _ended.Add(_runner.OwnerOf(use));
        }
    }

    /// <summary>Notes what somebody living does who is about to go limp, before that ends.</summary>
    internal void NoteMoment(EntityId actor)
    {
        if (_ragdolls is null || _deathClips.ContainsKey(actor) || !_schema.Falls!.TryFindSkeleton(_runner.View, actor, out DeathBody death, out _))
        {
            return;
        }
        _deathVelocities[actor] = _runner.GetVelocity(actor);
        NoteClip(actor, death, wasDown: _runner.ConditionOf(actor) == LifeCondition.Down);
    }

    [NoAllocation]
    internal bool TryGetRagdoll(EntityId body, out CurrentRagdoll ragdoll)
    {
        ragdoll = default;
        if (!TryFindLimp(body, out EntityId use))
        {
            return false;
        }
        ragdoll = new(use, IsHeld(body), FindFall(body) >= 0);
        return true;
    }

    [NoAllocation]
    private bool TryFindLimp(EntityId body, out EntityId use)
    {
        List<(EntityId Owner, EntityId Use)> uses = _limps.Uses;
        for (int index = _limps.FindFirst(body); index < uses.Count && uses[index].Owner == body; index++)
        {
            use = uses[index].Use;
            if (_runner.Exists(use))
            {
                return true;
            }
        }
        use = default;
        return false;
    }

    /// <summary>Whether the bones take over what throws the body at the end of this step, so that nothing moves it before.</summary>
    [NoAllocation]
    internal bool IsAboutToBeThrownByBones(EntityId body)
    {
        if (FindFall(body) >= 0)
        {
            return false;
        }
        return _runner.ConditionOf(body) == LifeCondition.Dead
            ? _deathThrows.ContainsKey(body) && !_runner.Store.Has(body, _schema.Falls!.Fallen) && _schema.Falls.TryFind(_runner.View, body, out _, out _)
            : _begun.Contains(body) && TryFindLimp(body, out EntityId use) && LimpOf(use).Away is not null && _schema.Falls!.TryFindSkeleton(_runner.View, body, out _, out _);
    }

    [NoAllocation]
    private Limp LimpOf(EntityId use) => (Limp)_runner.Store.Get(use, _schema.Rule).Parameters;

    [NoAllocation]
    private bool IsHeld(EntityId body) => _schema.Movement is not null && _runner.IsInTheAir(body);

    [NoAllocation]
    private void BeginLimp()
    {
        RagdollFalls falls = _schema.Falls!;
        foreach (EntityId body in _begun)
        {
            if (!_runner.Exists(body) || !TryFindLimp(body, out EntityId use) || FindFall(body) >= 0
                || _runner.ConditionOf(body) == LifeCondition.Dead || _runner.IsAway(body)
                || !falls.TryFindSkeleton(_runner.View, body, out DeathBody death, out RagdollSkeleton skeleton)
                || !_runner.Store.TryGet(body, _schema.Place, out NavigationPlace place)
                || !TryMakeRoom())
            {
                continue;
            }
            Limp limp = LimpOf(use);
            Vector3 velocity = _deathVelocities.GetValueOrDefault(body);
            Vector3 angularVelocity = default;
            if (limp.Away is { } away)
            {
                (velocity, angularVelocity) = FindThrow(away, skeleton);
            }
            else if (!_runner.TryFindAloft(body, out _) && _runner.TryGetSpeedForBones(body, out Vector3 ofFlight, out _))
            {
                velocity = ofFlight;
            }
            AddFall(MakeLimpFall(body, Start(body, death, skeleton, place, velocity, angularVelocity), limp, death, skeleton));
            _runner.Store.Set(body, falls.Falling, new Falling(limp.Away is null && IsHeld(body) ? Falling.NotYet : TickAfter(limp.SettleSeconds)));
        }
        _begun.Clear();
    }

    // The hips fly in an arc that ends on the ground on time, while the body turns about them until it lies, so that the feet leave the ground at once.
    [NoAllocation]
    private static (Vector3 Velocity, Vector3 AngularVelocity) FindThrow(LimpThrow away, RagdollSkeleton skeleton)
    {
        const float Pull = Gravity.MetersPerSecondSquared;
        float height = MathF.Max(0, skeleton.Bones[0].RestPosition.Y - skeleton.Bones[0].RadiusMeters);
        float wanted = MathF.Max(away.Seconds, (away.Meters / MostSpeedAlong) - SecondsOfSlide);
        float rise = away.Height is { } up ? MathF.Sqrt(2 * Pull * up) : Math.Clamp((Pull * wanted / 2) - (height / wanted), -MostSpeedDown, MostSpeedUp);
        float seconds = MathF.Max(LeastSecondsOfThrow, (rise + MathF.Sqrt((rise * rise) + (2 * Pull * height))) / Pull);
        Vector3 way = new(MathF.Sin(away.Direction), 0, MathF.Cos(away.Direction));
        return ((way * (away.Meters / (seconds + SecondsOfSlide))) + (Vector3.UnitY * rise), Vector3.Cross(Vector3.UnitY, way) * (TurnToLie / seconds));
    }

    [NoAllocation]
    private Fall MakeLimpFall(EntityId body, RagdollHandle handle, Limp limp, DeathBody death, RagdollSkeleton skeleton)
    {
        int held = 0;
        IReadOnlyList<SkeletonBone> bones = death.Skeleton!.Definition.Bones;
        for (int index = 0; index < bones.Count; index++)
        {
            held = bones[index].Name == limp.Bone ? index : held;
        }
        Vector3 atRest = Vector3.Zero;
        for (int bone = held; bone >= 0; bone = skeleton.Bones[bone].Parent)
        {
            atRest = skeleton.Bones[bone].RestPosition + Vector3.Transform(atRest, skeleton.Bones[bone].RestOrientation);
        }
        return new(body, handle, skeleton.Bones.Length)
        {
            IsLiving = true,
            IsThrown = limp.Away is not null,
            HeldBone = held,
            AtRest = atRest,
            Stood = _runner.Store.Get(body, _schema.Place).Position,
            Struggle = limp.Struggles is null ? null : _schema.Falls!.FindStruggle(skeleton),
        };
    }

    // The held bone goes the way of the place, so that a throw gives its speed to the bones.
    [NoAllocation]
    private void PullLimp()
    {
        RagdollFalls falls = _schema.Falls!;
        for (int index = 0; index < _falls.Count; index++)
        {
            Fall fall = _falls[index];
            if (!fall.IsLiving || !_runner.Store.Exists(fall.Body))
            {
                continue;
            }
            Falling falling = _runner.Store.Get(fall.Body, falls.Falling);
            if (fall.IsThrown || !IsHeld(fall.Body))
            {
                _ragdolls!.LetGo(fall.Handle);
                Relax(fall);
                if (falling.SettleTick == Falling.NotYet && TryFindLimp(fall.Body, out EntityId use))
                {
                    _runner.Store.Set(fall.Body, falls.Falling, new Falling(TickAfter(LimpOf(use).SettleSeconds)));
                }
                continue;
            }
            if (falling.SettleTick != Falling.NotYet)
            {
                _runner.Store.Set(fall.Body, falls.Falling, new Falling(Falling.NotYet));
            }
            (Vector3 place, Quaternion facing) = LiesAt(fall.Body);
            _ragdolls!.ReadPose(fall.Handle, _fallPose);
            Vector3 at = _fallPose[fall.HeldBone].Position + place - fall.Stood;
            Vector3 toRest = place + Vector3.Transform(fall.AtRest, facing) - at;
            float most = SpeedToRest / _runner.TicksPerSecond;
            at += toRest.Length() > most ? toRest * (most / toRest.Length()) : toRest;
            _ragdolls.Hold(fall.Handle, fall.HeldBone, at);
            if (fall.Struggle is not null)
            {
                fall = AdvanceStruggle(fall);
            }
            _falls[index] = fall with { Stood = place };
        }
    }

    // Whoever is limp without bones was moved stiff, and there is nothing to wait for once they are let go.
    [NoAllocation]
    private void EndStiff()
    {
        foreach ((EntityId body, EntityId use) in _limps.Uses)
        {
            if (_runner.Exists(use) && LimpOf(use).EndsAfterSeconds is null && FindFall(body) < 0 && !_begun.Contains(body) && !IsHeld(body))
            {
                AskToEnd(use);
            }
        }
        _runner.LandAll();
    }

    private void SettleLimp(int index)
    {
        Fall fall = _falls[index];
        _falls[index] = fall with { Stood = _runner.Store.Get(fall.Body, _schema.Place).Position };
        if ((_ragdolls!.IsSettled(fall.Handle) || _runner.Tick >= _runner.Store.Get(fall.Body, _schema.Falls!.Falling).SettleTick)
            && TryFindLimp(fall.Body, out EntityId use) && LimpOf(use).EndsAfterSeconds is null)
        {
            AskToEnd(use);
        }
    }

    private void AskToEnd(EntityId use) => _runner.Ask(new RuleRequest(RuleRequestKind.End, use, use) { Reason = EndReason.Finished });

    // The same bones fall on, now as those of the dead. A body whose kind does not fall lies as that says.
    [NoAllocation]
    private void GoOnDead(int index)
    {
        Fall fall = _falls[index];
        if (!_schema.Falls!.TryFind(_runner.View, fall.Body, out DeathBody death, out _))
        {
            StopFall(fall.Body);
            return;
        }
        _ragdolls!.LetGo(fall.Handle);
        Relax(fall);
        Push(fall.Body, fall.Handle, _deathPushes.GetValueOrDefault(fall.Body));
        _falls[index] = new(fall.Body, fall.Handle, fall.Bones);
        _runner.Store.Set(fall.Body, _schema.Falls.Falling, new Falling(TickAfter(death.SettleSeconds)));
    }

    [NoAllocation]
    private void EndLimp()
    {
        foreach (EntityId body in _ended)
        {
            if (!_runner.Exists(body) || FindFall(body) is not (>= 0 and int index) || !_falls[index].IsLiving || TryFindLimp(body, out _))
            {
                continue;
            }
            StopFall(body);
            if (!IsHeld(body))
            {
                SetDownWhereThereIsRoom(body);
            }
        }
        _ended.Clear();
    }
}
