// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Diagnostics.CodeAnalysis;
using System.Numerics;
using System.Runtime.ExceptionServices;
using Ore.Navigation;
using Ore.Physics;
using Ore.Physics.Shapes;
using Ore.Simulation.Actors;
using Ore.Simulation.Profiling;
using Ore.Simulation.State;
using Ore.Simulation.Volumes;

namespace Ore.Simulation.Rules;

/// <summary>Keeps who is inside which volume. What takes somebody or a volume away ends that at once, and all else is compared once in
/// each step.</summary>
internal sealed class VolumeRunner(RuleRunner runner, RuleSchema schema) : IBodyMechanism
{
    private readonly RuleRunner _runner = runner;
    private readonly RuleSchema _schema = schema;

    private const uint VolumeLayers = (1u << GroundRunner.VolumeLayer) | (1u << GroundRunner.LifelessVolumeLayer);

    // In metres. Whether a point is in a shape is only as exact as its numbers.
    private const float BesideWay = 0.01f;

    // The other way round from what is saved.
    private readonly Dictionary<EntityId, HashSet<EntityId>> _inside = [];
    private readonly Stack<HashSet<EntityId>> _freeInside = new();

    private readonly List<Crossing> _crossings = [];

    // Bodies that came to stand somewhere else and may have to leave volumes for it.
    private readonly List<EntityId> _putDown = [];

    // Those of them that did so after the bodies moved in this step, so nothing that moved has passed them.
    private readonly HashSet<EntityId> _arrived = [];
    internal bool HoldsLeaving { get; set; }

    // How the volumes have moved that did so since the bodies were last compared with them.
    private readonly Dictionary<EntityId, PlatformRunner.Shift> _movedVolumes = [];

    internal bool IsLoading { get; set; }

    // The volumes that came or were turned on after that, and those whose shape has changed since the crossings were found.
    private readonly HashSet<EntityId> _arrivedVolumes = [];
    private readonly HashSet<EntityId> _reshaped = [];

    // The volumes and the sleepers that are where they were not when the others were last compared.
    private readonly HashSet<EntityId> _newVolumes = [];
    private readonly HashSet<EntityId> _newSleepers = [];
    private readonly List<EntityId> _sleepingVolumes = [];
    private readonly List<EntityId> _turnedOnAsleep = [];
    private readonly HashSet<EntityId> _turnedOnAwake = [];

    // Those who are back and have not heard yet who entered while they were away.
    private readonly List<EntityId> _haveMissed = [];

    // The bodies and volumes for which the rest of their ways in this step does not count. It is only kept while crossings land.
    private readonly HashSet<EntityId> _interrupted = [];

    // Those who have left and of whom nobody was told yet.
    private readonly List<LeftVolume> _left = [];
    private readonly HashSet<EntityId> _compared = [];
    private readonly List<(float Distance, EntityId Volume)> _nearVolumes = [];

    internal bool HasLeft => _left.Count > 0;

    internal bool TryGetInside(EntityId volume, [NotNullWhen(true)] out HashSet<EntityId>? inside) => _inside.TryGetValue(volume, out inside);

    public StateKind<VolumeState> VolumeKind => _schema.Volume;

    [NoAllocation]
    public Volume VolumeOf(EntityId volume)
    {
        VolumeState state = _runner.Store.Get(volume, _schema.Volume);
        bool isOff = _runner.Store.Has(volume, _schema.VolumeOff);
        return _runner.Store.TryGetTarget(volume, _schema.CarriedBy, out EntityId carrier)
            ? new Volume(state.Shape, carrier) { Position = _runner.Store.Get(carrier, _schema.Place).Position, IsOff = isOff, IsOnGround = state.IsOnGround }
            : new Volume(state.Shape, state.Position) { IsOff = isOff, IsOnGround = state.IsOnGround };
    }

    /// <summary>Whether something is a volume that can be harmed. One that somebody carries cannot.</summary>
    [NoAllocation]
    public bool IsTarget(EntityId entity) =>
        _schema.Life is { } life && _runner.Store.Has(entity, _schema.Volume) && _runner.Store.Has(entity, life.State)
            && !_runner.Store.TryGetTarget(entity, _schema.CarriedBy, out _);

    [NoAllocation]
    public bool TryGetTarget(EntityId entity, out TargetShape target)
    {
        bool isTarget = IsTarget(entity);
        target = isTarget && _runner.Store.Get(entity, _schema.Volume) is var state ? new(state.Shape.BoxAround, state.Position) : default;
        return isTarget;
    }

    /// <summary>Gives where a volume is that nobody carries, and returns false for all else.</summary>
    public bool TryGetBounds(EntityId entity, out BoundingBox bounds)
    {
        bounds = default;
        if (!_runner.Store.TryGet(entity, _schema.Volume, out VolumeState state) || _runner.Store.TryGetTarget(entity, _schema.CarriedBy, out _))
        {
            return false;
        }
        bounds = state.Shape.GetBounds(state.Position);
        return true;
    }

    public Request<VolumeChanged> AskToChangeVolume(in ChangeVolume request, EntityId asker) =>
        _runner.AskFor(_schema.ChangeVolume, request, asker);

    /// <summary>Takes up the volumes that a body is in, after a load.</summary>
    public void RegisterInside(EntityId who)
    {
        foreach (ListEntry<WeakId> entry in _runner.Store.Entries(who, _schema.Inside))
        {
            ListInside(entry.Value.Target).Add(who);
        }
    }

    public void FindInside(EntityId volume, List<EntityId> found)
    {
        ThrowIfCrossingsWereAsked();
        ListWhoIsInside(volume, found);
    }

    private void ListWhoIsInside(EntityId volume, List<EntityId> found)
    {
        found.Clear();
        if (_inside.TryGetValue(volume, out HashSet<EntityId>? inside))
        {
            found.AddRange(inside);
            RuleRunner.SortBySerial(found);
        }
    }

    public void FindVolumesOf(EntityId who, List<EntityId> found)
    {
        ThrowIfCrossingsWereAsked();
        ListVolumesOf(who, found);
    }

    public void FindCarried(EntityId carrier, List<EntityId> found)
    {
        ThrowIfCrossingsWereAsked();
        found.Clear();
        List<EntityId> carried = _runner.ListSources(carrier, _schema.CarriedBy);
        found.AddRange(carried);
        _runner.ReturnList(carried);
    }

    public void FindVolumes(Vector3 point, float radius, List<EntityId> found)
    {
        ThrowIfCrossingsWereAsked();
        _nearVolumes.Clear();
        foreach (EntityId volume in _runner.Store.With(_schema.Volume))
        {
            if (_runner.Exists(volume) && !_runner.IsAway(volume))
            {
                Volume state = VolumeOf(volume);
                float distance = state.Shape.GetDistance(state.Position, point);
                if (distance <= radius)
                {
                    _nearVolumes.Add((distance, volume));
                }
            }
        }
        _nearVolumes.Sort(static (left, right) =>
        {
            int order = left.Distance.CompareTo(right.Distance);
            return order != 0 ? order : left.Volume.Serial.CompareTo(right.Volume.Serial);
        });
        found.Clear();
        foreach ((_, EntityId volume) in _nearVolumes)
        {
            found.Add(volume);
        }
    }

    /// <summary>Adds the volumes that somebody is in to a list that stays in order.</summary>
    public void AddVolumesOf(EntityId who, List<EntityId> volumes)
    {
        if (_inside.Count == 0)
        {
            return;
        }
        foreach (ListEntry<WeakId> entry in _runner.Store.Entries(who, _schema.Inside))
        {
            EntityId volume = entry.Value.Target;
            int index = volumes.Count;
            while (index > 0 && volumes[index - 1].Serial > volume.Serial)
            {
                index--;
            }
            if (index == 0 || volumes[index - 1] != volume)
            {
                volumes.Insert(index, volume);
            }
        }
    }

    private void ThrowIfCrossingsWereAsked()
    {
        foreach ((EntityId entity, StateKind kind) in _runner.AskedChanges)
        {
            if (kind == _schema.Place || kind == _schema.Volume)
            {
                _runner.ThrowIfAskedToChange(entity, kind);
            }
        }
    }

    private void ListVolumesOf(EntityId who, List<EntityId> found)
    {
        found.Clear();
        foreach (ListEntry<WeakId> entry in _runner.Store.Entries(who, _schema.Inside))
        {
            found.Add(entry.Value.Target);
        }
        RuleRunner.SortBySerial(found);
    }

    private HashSet<EntityId> ListInside(EntityId volume)
    {
        if (!_inside.TryGetValue(volume, out HashSet<EntityId>? inside))
        {
            inside = _freeInside.TryPop(out HashSet<EntityId>? free) ? free : [];
            _inside.Add(volume, inside);
        }
        return inside;
    }

    internal bool IsInside(EntityId who, EntityId volume) =>
        _inside.TryGetValue(volume, out HashSet<EntityId>? inside) && inside.Contains(who);

    private void Enter(EntityId who, EntityId volume)
    {
        ListInside(volume).Add(who);
        _runner.Store.Add(who, _schema.Inside, new WeakId(volume));
        _runner.Platforms.NoteEntered(who, volume);
        NoteCrossing(who, volume);
    }

    private void Leave(EntityId who, EntityId volume)
    {
        _runner.Platforms.LetGoIfOff(who);
        HashSet<EntityId> inside = _inside[volume];
        inside.Remove(who);
        if (inside.Count == 0)
        {
            _inside.Remove(volume);
            _freeInside.Push(inside);
        }
        foreach (ListEntry<WeakId> entry in _runner.Store.Entries(who, _schema.Inside))
        {
            if (entry.Value.Target == volume)
            {
                _runner.Store.Remove(who, _schema.Inside, entry.Key);
            }
        }
        if (_runner.Store.With(_schema.EnteredAsleep).Count > 0)
        {
            ForgetMissed(who, volume);
            ForgetMissed(volume, who);
        }
        NoteCrossing(who, volume);
    }

    private void TellEntered(EntityId who, EntityId volume)
    {
        NoteMissed(who, volume);
        NoteMissed(volume, who);
        TellCrossing(who, volume, new EnteredVolume(volume, who));
    }

    // Everybody else hears of it now, but a rule whose owner is away does not.
    private void NoteMissed(EntityId owner, EntityId other)
    {
        if (_runner.IsAway(owner) && (Listens(owner) || _runner.ItemsInUse(owner).Exists(Listens)))
        {
            _runner.Store.Add(owner, _schema.EnteredAsleep, new WeakId(other));
        }

        bool Listens(EntityId one) => _runner.OwnerRules.Of(one, typeof(IReactTo<EnteredVolume>)) is not null;
    }

    private void ForgetMissed(EntityId owner, EntityId other)
    {
        foreach (ListEntry<WeakId> entry in _runner.Store.Entries(owner, _schema.EnteredAsleep))
        {
            if (entry.Value.Target == other)
            {
                _runner.Store.Remove(owner, _schema.EnteredAsleep, entry.Key);
            }
        }
    }

    // The rules of those who are back alone. What one does about it may end the stay of the next, or put its owner to sleep again.
    private void TellWhatWasMissed()
    {
        for (int index = 0; index < _haveMissed.Count; index++)
        {
            EntityId owner = _haveMissed[index];
            while (_runner.Exists(owner) && !_runner.IsAway(owner) && TryTakeMissed(owner, out EntityId other))
            {
                (EntityId who, EntityId volume) = _runner.Store.Has(owner, _schema.Volume) ? (other, owner) : (owner, other);
                _runner.Landing.Begin("ore:cross-volume");
                _runner.Landing.AddTarget(who);
                _runner.Landing.AddTarget(volume);
                _runner.TellWhatWasMissed(owner, new EventCall<EnteredVolume>(new(volume, who)));
                _runner.LandAll();
            }
        }
        _haveMissed.Clear();
    }

    private bool TryTakeMissed(EntityId owner, out EntityId other)
    {
        foreach (ListEntry<WeakId> entry in _runner.Store.Entries(owner, _schema.EnteredAsleep))
        {
            other = entry.Value.Target;
            _runner.Store.Remove(owner, _schema.EnteredAsleep, entry.Key);
            return true;
        }
        other = default;
        return false;
    }

    private void NoteCrossing(EntityId who, EntityId volume)
    {
        if (_runner.OwnerRules.Of(volume) is { } uses)
        {
            foreach (EntityId use in uses)
            {
                if (_runner.Store.Get(use, _schema.Rule).Declaration.Contributes)
                {
                    _runner.NoteChange(who);
                    return;
                }
            }
        }
    }

    private void LeaveNow(EntityId who, EntityId volume, LeftVolumeReason reason)
    {
        Leave(who, volume);
        _left.Add(new(volume, who, reason));
    }

    /// <summary>Lets everybody leave a volume, or somebody every volume.</summary>
    public void LeaveAll(EntityId entity, LeftVolumeReason reason)
    {
        Interrupt(entity);
        List<EntityId> others = _runner.RentList();
        ListVolumesOf(entity, others);
        foreach (EntityId volume in others)
        {
            LeaveNow(entity, volume, reason);
        }
        ListWhoIsInside(entity, others);
        foreach (EntityId who in others)
        {
            LeaveNow(who, entity, reason);
        }
        _runner.ReturnList(others);
    }

    /// <summary>Lets an actor leave the volumes that do not count it any more, such as because it has died.</summary>
    public void LeaveWhereNotCounted(EntityId actor)
    {
        bool isDead = _runner.ConditionOf(actor) == LifeCondition.Dead;
        if (isDead)
        {
            Interrupt(actor);
        }
        else if (_runner.IsAway(actor))
        {
            _newSleepers.Add(actor);
        }
        List<EntityId> volumes = _runner.RentList();
        ListVolumesOf(actor, volumes);
        foreach (EntityId volume in volumes)
        {
            if (!IsCounted(actor, volume))
            {
                LeaveNow(actor, volume, isDead ? LeftVolumeReason.Died : LeftVolumeReason.NotCounted);
            }
        }
        _runner.ReturnList(volumes);
    }

    /// <summary>Lets those who are awake leave the volumes that fell asleep, and those who sleep enter the ones that were turned on while asleep, and tells whoever is
    /// back who entered meanwhile. Not at once, since those in it may fall asleep in the same step, and never later than the end of the step, since a save does not have
    /// which ones they are.</summary>
    private void SettleSleepingVolumes()
    {
        while (_sleepingVolumes.Count > 0 || _turnedOnAsleep.Count > 0 || _haveMissed.Count > 0)
        {
            LetGoOnce();
            TakeInSleepersOnce();
            TellWhatWasMissed();
        }
        _turnedOnAwake.Clear();
    }

    // Nothing else compares a volume that sleeps, and it would seem empty until it wakes.
    private void TakeInSleepersOnce()
    {
        if (_turnedOnAsleep.Count == 0)
        {
            return;
        }
        RuleRunner.SortBySerial(_turnedOnAsleep);
        List<EntityId> volumes = _runner.RentList();
        List<EntityId> sleepers = _runner.RentList();
        volumes.AddRange(_turnedOnAsleep);
        _turnedOnAsleep.Clear();
        foreach (EntityId volume in volumes)
        {
            if (!SleepsAndIsOn(volume, out Volume state))
            {
                continue;
            }
            sleepers.Clear();
            foreach (BroadPhaseHit near in _runner.OnGround.Bodies.SweepBox(state.Shape.GetBounds(state.Position), Vector3.Zero, 1u << GroundRunner.SleeperLayer, BroadPhaseOrder.None).Timed(_runner.OnGround.Queries.FindCrossings))
            {
                sleepers.Add(new(near.Key));
            }
            RuleRunner.SortBySerial(sleepers);
            foreach (EntityId who in sleepers)
            {
                // Somebody who entered before may have led to anything.
                if (SleepsAndIsOn(volume, out state) && _runner.Exists(who) && _runner.Store.Has(who, _schema.StaysInVolumes)
                    && !IsInside(who, volume) && StandsInside(who, volume) && IsCounted(who, volume))
                {
                    Enter(who, volume);
                    TellEntered(who, volume);
                    _runner.LandAll();
                }
            }
        }
        _runner.ReturnList(sleepers);
        _runner.ReturnList(volumes);
    }

    // One that somebody carries takes in nobody who sleeps.
    private bool SleepsAndIsOn(EntityId volume, out Volume state)
    {
        state = default;
        if (!_runner.Exists(volume) || !_runner.Store.Has(volume, _schema.StaysInVolumes))
        {
            return false;
        }
        state = VolumeOf(volume);
        return !state.IsOff && state.Carrier == default;
    }

    public void NoteCreated(EntityId entity)
    {
        if (_runner.Store.Has(entity, _schema.Volume) && !_runner.Store.Has(entity, _schema.VolumeOff))
        {
            NoteTurnedOn(entity);
        }
        else
        {
            NoteNewVolume(entity);
        }
    }

    /// <summary>Notes a volume that watches from now on.</summary>
    public void NoteTurnedOn(EntityId volume)
    {
        NoteNewVolume(volume);
        if (_runner.Store.Has(volume, _schema.StaysInVolumes))
        {
            _turnedOnAsleep.Add(volume);
        }
        else
        {
            _turnedOnAwake.Add(volume);
        }
    }

    private void LetGoOnce()
    {
        if (_sleepingVolumes.Count == 0)
        {
            return;
        }
        RuleRunner.SortBySerial(_sleepingVolumes);
        List<EntityId> inside = _runner.RentList();
        foreach (EntityId volume in _sleepingVolumes)
        {
            if (!_runner.Exists(volume) || !_runner.Store.Has(volume, _schema.StaysInVolumes))
            {
                continue;
            }
            Interrupt(volume);
            ListWhoIsInside(volume, inside);
            foreach (EntityId who in inside)
            {
                if (!_runner.IsAway(who))
                {
                    LeaveNow(who, volume, LeftVolumeReason.Away);
                }
            }
        }
        _sleepingVolumes.Clear();
        _runner.ReturnList(inside);
        if (HasLeft)
        {
            _runner.SettleAll();
            _runner.LandAll();
        }
    }

    /// <summary>Notes a volume that was not there before, or was off or away.</summary>
    public void NoteNewVolume(EntityId volume)
    {
        _newVolumes.Add(volume);
        if (_runner.BodiesHaveMoved && _runner.Store.Has(volume, _schema.Volume))
        {
            _arrivedVolumes.Add(volume);
        }
        if (_runner.Store.Has(volume, _schema.Volume))
        {
            _runner.Platforms.NotePut(volume);
        }
    }

    /// <summary>Moves a volume that nobody carries, so that everybody is compared with its way.</summary>
    public void MoveVolume(EntityId volume, Vector3 position, float turn)
    {
        VolumeState before = _runner.Store.Get(volume, _schema.Volume);
        VolumeShape shape = turn == 0 ? before.Shape : PlatformRunner.Turned(before.Shape, before.Shape.Facing + turn);
        _runner.Store.Set(volume, _schema.Volume, new(shape, position, before.IsOnGround));
        _movedVolumes[volume] = _movedVolumes.TryGetValue(volume, out PlatformRunner.Shift moved)
            ? new(moved.From, position, moved.Turn + turn)
            : new(before.Position, position, turn);
        _runner.OnGround.UpdateIndex(volume);
    }

    /// <summary>Lets those who sleep where a volume has come to be enter it.</summary>
    public void NoteAtRest(EntityId volume) => _newVolumes.Add(volume);

    public void NoteReshaped(EntityId volume)
    {
        _newVolumes.Add(volume);
        if (_crossings.Count > 0)
        {
            _reshaped.Add(volume);
        }
    }

    internal void NotePutForVolumes(EntityId body)
    {
        _runner.MovedFrom.Remove(body);
        if (_schema.VolumeOptions is null || IsLoading)
        {
            return;
        }
        if (_runner.IsAway(body))
        {
            _newSleepers.Add(body);
        }
        if (_runner.BodiesHaveMoved)
        {
            _arrived.Add(body);
        }
        _runner.Platforms.NotePut(body);
        _putDown.Add(body);
        if (!HoldsLeaving)
        {
            LeaveWhereNotPut();
        }
    }

    internal void LeaveWhereNotPut()
    {
        foreach (EntityId body in _putDown)
        {
            Interrupt(body);
            List<EntityId> others = _runner.RentList();
            ListVolumesOf(body, others);
            foreach (EntityId volume in others)
            {
                LeaveIfOutside(body, volume);
            }
            List<EntityId> carried = _runner.ListSources(body, _schema.CarriedBy);
            foreach (EntityId volume in carried)
            {
                Interrupt(volume);
                ListWhoIsInside(volume, others);
                foreach (EntityId who in others)
                {
                    LeaveIfOutside(who, volume);
                }
            }
            _runner.ReturnList(carried);
            _runner.ReturnList(others);
        }
        _putDown.Clear();
    }

    private bool StandsInside(EntityId who, EntityId volume)
    {
        Volume state = VolumeOf(volume);
        return state.Shape.Contains(state.Position, _runner.Store.Get(who, _schema.Place).Position);
    }

    private void LeaveIfOutside(EntityId who, EntityId volume)
    {
        if (!StandsInside(who, volume))
        {
            LeaveNow(who, volume, LeftVolumeReason.Outside);
        }
    }

    private void LeaveWhatIsRemoved(EntityId owner)
    {
        // All have left before the first one is told.
        List<EntityId> group = _runner.RentList();
        _runner.ListWithHeld(owner, group);
        foreach (EntityId entity in group)
        {
            LeaveAll(entity, LeftVolumeReason.Removed);
        }
        TellWhoLeft();
        _runner.ReturnList(group);
        // What it holds is removed after it, and told then.
        if (_runner.Store.Has(owner, _schema.Volume))
        {
            TellWorld(new VolumeRemoved(owner));
        }
    }

    /// <summary>Tells the rules of the world alone, since a volume that comes or goes concerns nobody else.</summary>
    internal void TellWorld<TEvent>(in TEvent happened)
        where TEvent : struct
    {
        _runner.Landing.Begin("ore:volume");
        _runner.TellOwner(_runner.World, new RoleCall<TEvent, AsPlace>(happened));
    }

    internal void TellWhoLeft()
    {
        // A jump can be one of the rules that end, and then its body is put down and may leave others.
        for (int index = 0; index < _left.Count; index++)
        {
            EndWhatWasForTheStay(_left[index]);
        }
        foreach (LeftVolume left in _left)
        {
            TellCrossing(left.Who, left.Volume, left);
        }
        _left.Clear();
    }

    private void EndWhatWasForTheStay(in LeftVolume left)
    {
        // Whoever is removed loses all rules for that reason.
        if (!_runner.Exists(left.Who) || _runner.OwnerRules.Of(left.Who) is not { } uses)
        {
            return;
        }
        foreach (EntityId use in uses)
        {
            if (_runner.Exists(use) && _runner.Store.TryGetTarget(use, _schema.WhileInside, out EntityId volume) && volume == left.Volume)
            {
                _runner.EndRule(use, left.Reason == LeftVolumeReason.Died ? EndReason.OwnerDied
                    : _runner.IsAway(left.Who) ? EndReason.OwnerLeft
                    : EndReason.BondEnded);
            }
        }
    }

    private void TellCrossing<TEvent>(EntityId who, EntityId volume, in TEvent happened)
        where TEvent : struct
    {
        long until = _runner.NextOrder;
        _runner.Landing.Begin("ore:cross-volume");
        _runner.Landing.AddTarget(who);
        _runner.Landing.AddTarget(volume);
        _runner.Events.Note(who, rule: default, happened);
        _runner.TellOwner(who, new EventCall<TEvent>(happened));
        _runner.TellOwner(volume, new EventCall<TEvent>(happened));
        _runner.TellOthers(who, happened);
        _runner.TellWatchers(who, new WatchedCall<TEvent>(who, happened), until);
        _runner.TellWatchers(volume, new WatchedCall<TEvent>(volume, happened), until);
        _runner.TellWatchersInRoles(who, happened, until);
    }

    private bool IsCounted(EntityId who, EntityId volume)
    {
        if (_runner.Store.Get(volume, _schema.Volume).IsOnGround && (_runner.OnGround.GetHoverHeight(who) > 0 || _runner.TryFindAloft(who, out _)))
        {
            return false;
        }
        if (_schema.VolumeOptions?.Counts is not { } counts)
        {
            return _schema.Life is not { } life || (_runner.Store.Has(who, life.State) && _runner.ConditionOf(who) != LifeCondition.Dead);
        }
        try
        {
            return counts(_runner.View, volume, who);
        }
        catch (Exception error)
        {
            _runner.ReportFailure("ore:volume", default, error);
            if (_runner.ThrowsOnError)
            {
                ExceptionDispatchInfo.Throw(error);
            }
            return IsInside(who, volume);
        }
    }

    public void Advance(StepPhase phase)
    {
        if (phase == StepPhase.Volumes)
        {
            SettleSleepingVolumes();
            CompareVolumes();
        }
    }

    public void AfterLanding() => SettleSleepingVolumes();

    public void NoteRemoved(EntityId entity) => LeaveWhatIsRemoved(entity);

    public void NoteAway(EntityId entity, bool isAway)
    {
        if (!isAway)
        {
            NoteNewVolume(entity);
            if (_runner.Store.Has(entity, _schema.EnteredAsleep))
            {
                _haveMissed.Add(entity);
            }
        }
        else if (_runner.Store.Has(entity, _schema.StaysInVolumes))
        {
            _newSleepers.Add(entity);
            if (_runner.Store.Has(entity, _schema.Volume))
            {
                _sleepingVolumes.Add(entity);
                // It came or was turned on and fell asleep before it was compared with those who sleep there.
                if (_turnedOnAwake.Contains(entity))
                {
                    _turnedOnAsleep.Add(entity);
                }
            }
        }
        else
        {
            LeaveAll(entity, LeftVolumeReason.Away);
            _runner.Platforms.LetGo(entity);
        }
    }

    public void Cut()
    {
    }

    public void Load()
    {
        foreach (EntityId body in _runner.Store.With(_schema.Inside))
        {
            RegisterInside(body);
        }
        // Which of them were still to be compared is not saved.
        foreach (EntityId volume in _runner.Store.With(_schema.Volume))
        {
            _newVolumes.Add(volume);
        }
    }

    // Compares everybody with every volume near them. Which of them may have changed costs more to know than to look.
    private void CompareVolumes()
    {
        // Whoever are fewer look for the others.
        if (_runner.Store.With(_schema.Volume).Count < _runner.Store.With(_schema.Place).Count)
        {
            FindCrossingsOf(_schema.Volume);
        }
        else
        {
            // They move with their carriers, so they are in no index.
            FindCrossingsOf(_schema.CarriedBy);
            FindCrossingsOfMoved();
            FindCrossingsOfThoseInside();
            FindCrossingsOfBodies();
        }
        FindCrossingsOfSleepers();
        _runner.MovedFrom.Clear();
        _movedVolumes.Clear();
        _arrived.Clear();
        _arrivedVolumes.Clear();
        _runner.BodiesHaveMoved = false;
        _crossings.Sort(Crossing.Compare);
        try
        {
            foreach (Crossing crossing in _crossings)
            {
                Land(crossing);
                _runner.LandAll();
            }
        }
        finally
        {
            _crossings.Clear();
            _interrupted.Clear();
            _reshaped.Clear();
        }
    }

    private void Interrupt(EntityId entity)
    {
        if (_crossings.Count > 0)
        {
            _interrupted.Add(entity);
        }
    }

    private bool TryGetWorking(EntityId volume, out Volume state)
    {
        state = VolumeOf(volume);
        return _runner.Exists(volume) && !_runner.IsAway(volume) && !state.IsOff;
    }

    // How it has moved in this step.
    private PlatformRunner.Shift GetShift(EntityId volume, in Volume state) =>
        _arrivedVolumes.Contains(volume) ? default
            : _movedVolumes.TryGetValue(volume, out PlatformRunner.Shift shift) ? shift
            : _runner.MovedFrom.TryGetValue(state.Carrier, out Vector3 from) ? new(from, state.Position, Turn: 0) : default;

    /// <summary>Finds a volume that is on, and how far its middle has moved in this step.</summary>
    internal bool TryGetWorking(EntityId volume, out Volume state, out Vector3 moved)
    {
        moved = default;
        if (!TryGetWorking(volume, out state))
        {
            return false;
        }
        PlatformRunner.Shift shift = GetShift(volume, state);
        moved = shift.To - shift.From;
        return true;
    }

    private void FindCrossingsOf(StateKind volumes)
    {
        float farthest = -1;
        foreach (EntityId volume in _runner.Store.With(volumes))
        {
            if (TryGetWorking(volume, out Volume state))
            {
                farthest = farthest < 0 ? _runner.GetFarthestMove() : farthest;
                FindCrossings(volume, state, farthest);
            }
        }
    }

    private void FindCrossingsOfMoved()
    {
        float farthest = -1;
        foreach ((EntityId volume, _) in _movedVolumes)
        {
            if (_runner.Exists(volume) && TryGetWorking(volume, out Volume state))
            {
                farthest = farthest < 0 ? _runner.GetFarthestMove() : farthest;
                FindCrossings(volume, state, farthest);
            }
        }
    }

    // The volume may have become smaller, so that they are not found near it.
    private void FindCrossingsOfThoseInside()
    {
        foreach ((EntityId volume, HashSet<EntityId> inside) in _inside)
        {
            if (TryGetWorking(volume, out Volume state) && state.Carrier == default && !_movedVolumes.ContainsKey(volume))
            {
                foreach (EntityId who in inside)
                {
                    FindCrossings(who, volume, state, moved: default, isNew: _arrivedVolumes.Contains(volume));
                }
            }
        }
    }

    private void FindCrossingsOfBodies()
    {
        BroadPhase index = _runner.OnGround.Bodies;
        foreach (EntityId who in _runner.Store.With(_schema.Place))
        {
            if (!_runner.Exists(who) || _runner.IsAway(who))
            {
                continue;
            }
            Vector3 end = _runner.Store.Get(who, _schema.Place).Position;
            Vector3 start = _runner.MovedFrom.GetValueOrDefault(who, end);
            BoundingBox way = new(Vector3.Min(start, end) - new Vector3(BesideWay), Vector3.Max(start, end) + new Vector3(BesideWay));
            foreach (BroadPhaseHit near in index.SweepBox(way, Vector3.Zero, VolumeLayers, BroadPhaseOrder.None).Timed(_runner.OnGround.Queries.FindCrossings))
            {
                EntityId volume = new(near.Key);
                if (!IsInside(who, volume) && !_movedVolumes.ContainsKey(volume) && TryGetWorking(volume, out Volume state))
                {
                    FindCrossings(who, volume, state, moved: default, isNew: _arrivedVolumes.Contains(volume));
                }
            }
        }
    }

    // Nothing moves a sleeper, so they are compared only once with each volume that comes to be where they sleep. One that somebody carries passes them by.
    private void FindCrossingsOfSleepers()
    {
        BroadPhase index = _runner.OnGround.Bodies;
        foreach (EntityId volume in _newVolumes)
        {
            if (_runner.Store.Has(volume, _schema.Volume) && TryGetWorking(volume, out Volume state) && state.Carrier == default)
            {
                foreach (BroadPhaseHit near in index.SweepBox(state.Shape.GetBounds(state.Position), Vector3.Zero, 1u << GroundRunner.SleeperLayer, BroadPhaseOrder.None).Timed(_runner.OnGround.Queries.FindCrossings))
                {
                    FindCrossings(new(near.Key), volume, state, moved: default, isNew: true);
                }
            }
        }
        _newVolumes.Clear();
        foreach (EntityId who in _newSleepers)
        {
            if (_runner.Store.Has(who, _schema.StaysInVolumes) && _runner.Store.TryGet(who, _schema.Place, out NavigationPlace place))
            {
                foreach (BroadPhaseHit near in index.SweepBox(new(place.Position - new Vector3(BesideWay), place.Position + new Vector3(BesideWay)), Vector3.Zero, VolumeLayers, BroadPhaseOrder.None).Timed(_runner.OnGround.Queries.FindCrossings))
                {
                    EntityId volume = new(near.Key);
                    if (TryGetWorking(volume, out Volume state))
                    {
                        FindCrossings(who, volume, state, moved: default, isNew: true);
                    }
                }
            }
        }
        _newSleepers.Clear();
    }

    private void FindCrossings(EntityId volume, in Volume state, float farthest)
    {
        _compared.Clear();
        // Nothing has passed one that was not there yet.
        bool isNew = _arrivedVolumes.Contains(volume);
        PlatformRunner.Shift moved = GetShift(volume, state);
        farthest += Vector3.Distance(moved.From, moved.To) + (Math.Abs(moved.Turn) * state.Shape.Size.Length());
        // The index has the bodies where they are now.
        BoundingBox bounds = state.Shape.GetBounds(state.Position);
        BoundingBox reach = new(bounds.Min - new Vector3(farthest), bounds.Max + new Vector3(farthest));
        foreach (BroadPhaseHit near in _runner.OnGround.Bodies.SweepBox(reach, Vector3.Zero, 1u << GroundRunner.BodyLayer, BroadPhaseOrder.None).Timed(_runner.OnGround.Queries.FindCrossings))
        {
            EntityId who = new(near.Key);
            _compared.Add(who);
            FindCrossings(who, volume, state, moved, isNew);
        }
        if (_inside.TryGetValue(volume, out HashSet<EntityId>? inside))
        {
            // The volume may have become smaller.
            foreach (EntityId who in inside)
            {
                if (!_compared.Contains(who))
                {
                    FindCrossings(who, volume, state, moved, isNew);
                }
            }
        }
    }

    private void FindCrossings(EntityId who, EntityId volume, in Volume state, in PlatformRunner.Shift moved, bool isNew)
    {
        Vector3 end = _runner.Store.Get(who, _schema.Place).Position;
        Vector3 start = isNew ? end : _runner.MovedFrom.GetValueOrDefault(who, end);
        float length = Vector3.Distance(start, end);
        // Its way as seen from the volume.
        start = who == state.Carrier ? end : _arrived.Contains(who) ? start : moved.Apply(start);
        bool wasInside = IsInside(who, volume);
        bool isInside = state.Shape.Contains(state.Position, end);
        SweepHit hit = default;
        bool touches = start != end && state.Shape.SweepPoint(state.Position, start, end - start, out hit);
        if (!wasInside && !isInside && !touches)
        {
            return;
        }
        if (!IsCounted(who, volume))
        {
            if (wasInside)
            {
                _crossings.Add(new(who, volume, 0, 0, LeftVolumeReason.NotCounted));
            }
            return;
        }
        bool passes = hit.ExitFraction > hit.EnterFraction;
        if (!wasInside && (isInside || passes))
        {
            float part = touches ? hit.EnterFraction : start != end ? 1 : 0;
            _crossings.Add(new(who, volume, part * length, part, null));
        }
        if (!isInside && (wasInside || passes))
        {
            float part = touches ? hit.ExitFraction : 0;
            _crossings.Add(new(who, volume, part * length, part, LeftVolumeReason.Outside));
        }
    }

    // What came before in this step may have changed everything.
    private void Land(in Crossing crossing)
    {
        (EntityId who, EntityId volume, _, _, LeftVolumeReason? reason) = crossing;
        bool isEntering = reason is null;
        if (_interrupted.Contains(who) || _interrupted.Contains(volume)
            || !_runner.Exists(who) || !_runner.Exists(volume)
            || IsInside(who, volume) == isEntering
            || (reason is null or LeftVolumeReason.Outside && _reshaped.Contains(volume) && StandsInside(who, volume) != isEntering)
            || (reason != LeftVolumeReason.Outside && IsCounted(who, volume) != isEntering))
        {
            return;
        }
        if (reason is { } why)
        {
            LeaveNow(who, volume, why);
            _runner.SettleAll();
        }
        else
        {
            Enter(who, volume);
            TellEntered(who, volume);
        }
    }

    /// <param name="Who">The body.</param>
    /// <param name="Volume">The volume.</param>
    /// <param name="Distance">How far along its way, in metres. For somebody who stands it is 0, and a volume passes them.</param>
    /// <param name="Part">After which part of the step.</param>
    /// <param name="Reason">Why it leaves, or null if it enters.</param>
    private readonly record struct Crossing(EntityId Who, EntityId Volume, float Distance, float Part, LeftVolumeReason? Reason)
    {
        public static readonly Comparison<Crossing> Compare = (left, right) =>
        {
            int order = left.Distance.CompareTo(right.Distance);
            order = order != 0 ? order : left.Who.Serial.CompareTo(right.Who.Serial);
            order = order != 0 ? order : left.Part.CompareTo(right.Part);
            order = order != 0 ? order : (left.Reason is null).CompareTo(right.Reason is null);
            return order != 0 ? order : left.Volume.Serial.CompareTo(right.Volume.Serial);
        };
    }
}
