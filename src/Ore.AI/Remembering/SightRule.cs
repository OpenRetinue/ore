// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.AI.Threats;
using Ore.Navigation;
using Ore.Physics;
using Ore.Simulation;
using Ore.Simulation.Actors;
using Ore.Simulation.Combat;
using Ore.Simulation.Projectiles;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.AI.Remembering;

internal enum SightTimer
{
    /// <summary>The regular looks begin.</summary>
    First,
    Look,

    /// <summary>Friends are alarmed about those who were noticed.</summary>
    Alarm,

    /// <summary>They look as soon as it is their turn.</summary>
    Turn,
}

internal sealed class SightRule(AwarenessOptions options, TellOperation<Looked> look, Awareness awareness, GroupMemory memory, TurnKind looks, TurnKind alarms)
    : Rule<Sight>, IReactTo<Attached>, IReactTo<Awoke>, IReactTo<Woke>, IReactTo<Harmed>, IReactTo<Attacked>, IReactTo<Noticed>,
        IReactTo<Ended>, IReactTo<ProjectileHit>, IReactTo<ProjectileExpired>, IReactTo<ProjectilePassed>, IReactToTimer<SightTimer>
{
    internal static readonly StackId Stack = new("ai:sight");

    private static readonly Refusal SeesLikeThat = new("they see like that already") { Kind = new("ore:same-as-present") };

    // Whoever is in sight stays so a little farther away, or somebody at the edge would come and go.
    internal const float ShareToLose = 1.1f;

    private readonly AwarenessOptions _options = options;
    private readonly TellOperation<Looked> _look = look;
    private readonly Awareness _awareness = awareness;
    private readonly GroupMemory _memory = memory;
    private readonly TurnKind _looks = looks;
    private readonly TurnKind _alarms = alarms;

    protected override StackId? GetStack(Sight parameters) => Stack;

    protected override StackAnswer Meet(PresentRule present, in ArrivingRule<Sight> arriving) =>
        present.Parameters == arriving.Parameters ? StackAnswer.KeepPresent(SeesLikeThat) : StackAnswer.Replace;

    protected override string? FindFault(Sight parameters) =>
        parameters.Range > 0 && float.IsFinite(parameters.Range) && parameters.Angle > 0 && parameters.Period > 0
            && float.IsFinite(parameters.Period) && parameters.Most > 0 && parameters.Near >= 0
            && parameters.NearMiss is null or (>= 0 and < float.PositiveInfinity)
            && parameters.FirstAfter is null or (>= 0 and < float.PositiveInfinity)
            ? null
            : Fault(parameters);

    // Text only for a fault in what the game asks for.
    [IgnoreAllocation]
    private static string Fault(Sight parameters) => $"nobody sees like {parameters}";

    protected override Refusal? Check(Sight parameters, EntityId owner, WorldView world) =>
        parameters.Period * world.TicksPerSecond >= 1 ? null : Mistakes.Mistake("nobody sees like {Subject}", subject: parameters);

    // Those who come into the world together look one after the other.
    public void React(RuleContext rule, in Attached happened)
    {
        Sight sight = Parameters(rule);
        float untilRegular = (float)(rule.Random.NextDouble() * sight.Period);
        if (sight.FirstAfter is { } seconds)
        {
            rule.StartTimer(SightTimer.Turn, seconds);
            untilRegular += seconds;
        }
        rule.StartTimer(SightTimer.First, untilRegular);
    }

    public void React(RuleContext rule, in Awoke happened) => LookInTurn(rule);

    public void React(RuleContext rule, in Woke happened) => LookInTurn(rule);

    // Many wake in the same step, such as those of a region or after an area of stun.
    private void LookInTurn(RuleContext rule)
    {
        if (rule.TryTakeTurn(_looks))
        {
            rule.StopTimer(SightTimer.Turn);
            Look(rule);
            return;
        }
        rule.StartTimer(SightTimer.Turn, 1f / rule.World.TicksPerSecond);
    }

    public void ReactToTimer(RuleContext rule, SightTimer timer, int times)
    {
        if (timer == SightTimer.Alarm)
        {
            // Whom they notice until then is in the same alarm.
            if (!rule.TryTakeTurn(_alarms))
            {
                StartAlarm(rule);
                return;
            }
            _awareness.Alarm(rule, this, static (rule, given, sight) => sight.GiveAlarm(rule));
            return;
        }
        if (timer == SightTimer.Turn)
        {
            LookInTurn(rule);
            return;
        }
        if (timer == SightTimer.First)
        {
            // Another sight may have ended before its alarm.
            if (_awareness.IsAlarmDue(rule.World, rule.Owner))
            {
                StartAlarm(rule);
            }
            rule.StartTimer(SightTimer.Look, Parameters(rule).Period, repeat: true);
        }
        // This is the look that they wait for.
        rule.StopTimer(SightTimer.Turn);
        Look(rule);
    }

    public void React(RuleContext rule, in Harmed happened) => NoticeHarm(rule, happened.Outcome);

    public void React(RuleContext rule, in Attacked happened) => NoticeHarm(rule, happened.Outcome);

    private void NoticeHarm(RuleContext rule, in HarmOutcome outcome)
    {
        EntityId source = outcome.Context.Source;
        if (source != rule.Owner && rule.World.Exists(source) && rule.World.TryGetPlace(source, out _))
        {
            _awareness.Notice(rule, new MemoryChange(MemoryChangeKind.Notice, rule.Owner, default)
            {
                Other = source,
                How = _options.GetHarmKind(rule.World, outcome),
                Amount = outcome.LifeLost,
                Harm = outcome.Context,
            });
        }
    }

    public void React(RuleContext rule, in ProjectileHit happened) => NoticeEnd(rule, happened.Shooter, happened.Target, happened.Point, happened.IsPastTarget);

    public void React(RuleContext rule, in ProjectileExpired happened) => NoticeEnd(rule, happened.Shooter, happened.Target, happened.Point, happened.IsPastTarget);

    public void React(RuleContext rule, in ProjectilePassed happened)
    {
        if (happened.Distance <= NearMissOf(rule) && CanNoticeShooter(rule, happened.Shooter))
        {
            _awareness.Notice(rule, rule.Owner, happened.Shooter, NoticedBy.Shot);
        }
    }

    // All who are noticed in a step share one alarm in the next one, and with it one search for friends.
    public void React(RuleContext rule, in Noticed happened)
    {
        if (_options.Alarms is not null && happened.How != NoticedBy.Friend && rule.World.GetSecondsOfTimer(rule.Id, SightTimer.Alarm) is null)
        {
            StartAlarm(rule);
        }
    }

    private static void StartAlarm(RuleContext rule) => rule.StartTimer(SightTimer.Alarm, 1f / rule.World.TicksPerSecond);

    private void GiveAlarm(RuleContext rule)
    {
        WorldView world = rule.World;
        EntityId owner = rule.Owner;
        if (!world.TryGetPlace(owner, out NavigationPlace place) || _options.Life.CheckThatItCanAct(world, owner) is not null)
        {
            return;
        }
        using RentedList<KnownRow> known = new();
        _awareness.ReadKnown(world, owner, known.List);
        using RentedList<EntityId> near = new();
        world.FindNear(place.Position, Parameters(rule).Range, near.List);
        using RentedList<EntityId> friends = new();
        using RentedList<EntityId> members = new();
        using RentedList<(EntityId Friend, EntityId Other, NavigationPlace Place)> tellings = new();
        bool areFriendsFound = false;
        bool areMembersFound = false;
        foreach (KnownRow row in known.List)
        {
            EntityId other = default;
            if (row.Alarm != AlarmState.Given || (row.Other != default && !(world.TryResolve(row.Other, out other) && RememberOperation.IsThere(world, other, _options.Life))))
            {
                continue;
            }
            // The group tells its own members, unless it is about one of them.
            bool isMember = AreTogether(world, owner, other);
            List<EntityId> told = isMember ? members.List : friends.List;
            if (!(isMember ? areMembersFound : areFriendsFound))
            {
                FindAlarmed(world, rule, near.List, told, leavesOutGroup: !isMember);
                (areFriendsFound, areMembersFound) = (areFriendsFound || !isMember, areMembersFound || isMember);
            }
            foreach (EntityId friend in told)
            {
                if (friend != other && !KnowsAsMuch(world, friend, other, row.Place))
                {
                    tellings.List.Add((friend, other, row.Place));
                }
            }
        }
        // Once one of them is asked for, what that friend knows cannot be read any more in this call.
        foreach ((EntityId friend, EntityId other, NavigationPlace at) in tellings.List)
        {
            _awareness.Notice(rule, new MemoryChange(MemoryChangeKind.Notice, friend, default) { Other = other, How = NoticedBy.Friend, Place = at, HeardFrom = place.Position });
        }
    }

    // Whoever sees them needs no word of it. Many who come to see the same ones together tell the same friends, and after the first of them in a step the others would change nothing.
    private bool KnowsAsMuch(WorldView world, EntityId friend, EntityId other, in NavigationPlace place)
    {
        if (!_awareness.TryFindKnown(world, friend, other, out _, out KnownRow known))
        {
            return false;
        }
        if (known.IsSeen)
        {
            return true;
        }
        if (known.How != NoticedBy.Friend || known.LastTick != world.Tick || known.ThreatTick != world.Tick || known.Place != place)
        {
            return false;
        }
        // What the group has told counts from when it was seen, and an alarm from now.
        float seconds = _memory.MemorySecondsOf(world, friend, NoticedBy.Friend, out Exception? error);
        if (error is not null || known.ForgetTick < RememberOperation.TickAfter(world, seconds))
        {
            return false;
        }
        try
        {
            return _awareness.Threats.Of(world, new ThreatMade(friend, other, NoticedBy.Friend, 0)) == 0;
        }
        catch (Exception)
        {
            // The telling asks again, and reports it.
            return false;
        }
    }

    // The nearest of those who hear the alarm, and who do not hear of it from their own group anyway.
    private void FindAlarmed(WorldView world, RuleContext rule, List<EntityId> near, List<EntityId> found, bool leavesOutGroup)
    {
        EntityId owner = rule.Owner;
        EntityId group = default;
        SharedAwareness? shared = leavesOutGroup && world.TryGetGroup(owner, out group) && GroupMemory.TryFind(world, owner, out _, out SharedAwareness? present) ? present : null;
        foreach (EntityId friend in near)
        {
            if (found.Count == _options.MostAlarmed)
            {
                return;
            }
            if (friend != owner
                && !(shared is not null && world.TryGetGroup(friend, out EntityId same) && same == group && SharedAwarenessRule.Hears(world, _options, shared, owner, friend))
                && Alarms(rule, friend) && world.IsClear(owner, friend, SolidFor.Sight))
            {
                found.Add(friend);
            }
        }
    }

    private static bool AreTogether(WorldView world, EntityId one, EntityId other) =>
        other != default && world.Exists(other) && world.TryGetGroup(one, out EntityId group) && world.TryGetGroup(other, out EntityId same) && group == same;

    public void React(RuleContext rule, in Ended happened)
    {
        if (happened.Reason is EndReason.Finished or EndReason.Failed or EndReason.Cancelled or EndReason.BondEnded)
        {
            rule.Request(_look, new Looked(rule.Owner, 0, 0));
        }
    }

    // As many as there is room for, since the group may know of more than one actor does, and to forget one for another would never end.
    private void LearnFromGroup(RuleContext rule, List<KnownRow> known, List<EntityId> noticed)
    {
        WorldView world = rule.World;
        EntityId owner = rule.Owner;
        if (!GroupMemory.TryFind(world, owner, out EntityId use, out SharedAwareness? shared))
        {
            return;
        }
        using RentedList<GroupSighting> heard = new();
        _memory.Read(world, use, owner, shared.Range, heard.List, out Exception? error);
        if (error is not null)
        {
            rule.ReportFailure(GroupMemory.MemoryQuestion, owner, error);
        }
        int room = _options.MostKnown - known.Count - noticed.Count;
        foreach (GroupSighting one in heard.List)
        {
            if (room > 0 && RememberOperation.IndexOf(known, one.Other) < 0 && world.TryResolve(one.Other, out EntityId other) && !noticed.Contains(other)
                && RememberOperation.IsThere(world, other, _options.Life) && world.CanTarget(owner, other) && !AreTogether(world, owner, other))
            {
                room--;
                _awareness.Notice(rule, new MemoryChange(MemoryChangeKind.Notice, owner, default) { Other = other, How = NoticedBy.Friend, Place = one.Place, Since = one.Tick, HeardFrom = one.From });
            }
        }
    }

    private float NearMissOf(RuleContext rule) => Parameters(rule).NearMiss ?? _options.NearMissMeters;

    private bool CanNotice(RuleContext rule, EntityId other)
    {
        try
        {
            return _options.CanNotice(rule.World, rule.Owner, other);
        }
        catch (Exception error)
        {
            rule.ReportFailure("Whether an observer can notice somebody", other, error);
            return false;
        }
    }

    private bool Alarms(RuleContext rule, EntityId friend)
    {
        try
        {
            return _options.Alarms!(rule.World, rule.Owner, friend);
        }
        catch (Exception error)
        {
            rule.ReportFailure("Whether an observer alarms somebody", friend, error);
            return false;
        }
    }

    private bool CanNoticeShooter(RuleContext rule, EntityId shooter) =>
        NearMissOf(rule) > 0 && shooter != rule.Owner && rule.World.Exists(shooter) && rule.World.TryGetPlace(shooter, out _);

    // Whom it was aimed at has noticed it already as it struck them or flew past, and one shot is one blow.
    private void NoticeEnd(RuleContext rule, EntityId shooter, EntityId target, Vector3 point, bool isPastTarget)
    {
        if ((isPastTarget && target == rule.Owner) || !CanNoticeShooter(rule, shooter))
        {
            return;
        }
        using RentedList<EntityId> near = new();
        rule.World.FindNear(point, NearMissOf(rule), near.List);
        if (near.List.Contains(rule.Owner))
        {
            _awareness.Notice(rule, rule.Owner, shooter, NoticedBy.Shot);
        }
    }

    // The nearest first, and of two as near the one that was created first. In a crowd most are friends, so only those who are left are sorted.
    private void FindNoticeable(RuleContext rule, Sight sight, List<KnownRow> known, List<(float Distance, EntityId Body)> found)
    {
        WorldView world = rule.World;
        EntityId owner = rule.Owner;
        world.FindNear(world.GetPlace(owner).Position, sight.Range, found);
        int count = 0;
        for (int index = 0; index < found.Count; index++)
        {
            EntityId other = found[index].Body;
            if (other != owner && RememberOperation.IndexOf(known, new WeakId(other)) < 0
                // Whoever was found is in the world and has a place.
                && !world.IsDead(other)
                && Awareness.IsInView(world, owner, other, sight.Angle)
                && world.CanTarget(owner, other)
                && CanNotice(rule, other))
            {
                found[count++] = found[index];
            }
        }
        found.RemoveRange(count, found.Count - count);
        found.Sort(static (one, other) => one.Distance != other.Distance ? one.Distance.CompareTo(other.Distance)
            : one.Body == other.Body ? 0 : one.Body.WasCreatedBefore(other.Body) ? -1 : 1);
    }

    private void Look(RuleContext rule)
    {
        Sight sight = Parameters(rule);
        WorldView world = rule.World;
        EntityId owner = rule.Owner;
        bool isBlind = !world.TryGetPlace(owner, out _) || _options.Life.CheckThatItCanAct(world, owner) is not null;
        Looked looked = new(owner, isBlind ? 0 : sight.Range * ShareToLose, sight.Near);
        rule.Request(_look, looked);
        if (isBlind)
        {
            return;
        }
        using RentedList<KnownRow> known = new();
        _awareness.ReadKnown(world, owner, known.List);
        int room = Math.Min(sight.Most, _options.MostKnown);
        foreach (KnownRow row in known.List)
        {
            room -= row.IsSeen ? 1 : 0;
        }
        using RentedList<(float Distance, EntityId Body)> near = new();
        if (room > 0)
        {
            FindNoticeable(rule, sight, known.List, near.List);
        }
        bool isNew = false;
        using RentedList<EntityId> noticed = new();
        foreach ((_, EntityId other) in near.List)
        {
            if (room > 0 && world.IsClear(owner, other, SolidFor.Sight))
            {
                room--;
                isNew = true;
                noticed.List.Add(other);
                _awareness.Notice(rule, owner, other, NoticedBy.Sight);
            }
        }
        LearnFromGroup(rule, known.List, noticed.List);
        // The new ones have to learn whether they are near.
        if (isNew && sight.Near > 0)
        {
            rule.Request(_look, looked);
        }
    }
}
