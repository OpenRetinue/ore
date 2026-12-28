// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text.Json;
using Ore.Content;
using Ore.Simulation.Actors;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Tests.Rules;

/// <summary>
/// A world whose rules do random things and check each call against a plain model. Everything told goes into
/// <see cref="Told"/>, so that two such worlds can be compared.
/// </summary>
internal sealed class RuleModelCheck
{
    private const int LargestPopulation = 60;
    private const int TicksPerSecond = 10;

    private readonly Random _choices;
    private readonly RuleSchema _schema;
    private readonly StateSnapshot _save;
    private readonly Dictionary<EntityId, ModelUse> _uses = [];
    private readonly HashSet<EntityId> _told = [];
    private readonly List<EntityId> _known = [];
    private readonly List<EntityId> _dropped = [];
    private readonly List<(EntityId Started, EntityId By, Lasts Lasts)> _endsWith = [];
    private readonly Dictionary<EntityId, (EntityId BoundTo, EntityId Source)> _asked = [];
    private readonly StateKind<int> _gold;
    private readonly Give _give;
    private readonly Life _life;
    private readonly ConditionKind _hold;
    private readonly ConditionKind _body;
    private readonly ClaimKind<int> _room;

    // What rules claim, also while it is set aside, and the number that each claim was first seen with.
    private readonly Dictionary<(EntityId Rule, ClaimKind Kind, EntityId Target), (int Priority, int Value)> _claims = [];
    private readonly Dictionary<(EntityId Rule, ClaimKind Kind, EntityId Target), long> _claimOrders = [];
    private readonly List<(EntityId Rule, EntityId Target)> _watches = [];

    // The stackers that were told that they are attached, and whether they were last told that they are awake.
    private readonly Dictionary<EntityId, bool> _stackers = [];

    // Who arrived in a stack in this step, and whom it met there.
    private readonly List<(StackerParameters Arriving, EntityId Present)> _met = [];

    private readonly HashSet<EntityId> _rules = [];
    private readonly Dictionary<EntityId, ModelBeats> _beats = [];
    private readonly List<(ModelBeats Beats, long EndTick)> _finished = [];

    // Who sleeps on purpose while the times of their stackers run out, the first of those, and how many steps are left.
    private (EntityId Owner, StackerParameters First, int Left) _sleeper;

    // The stackers whose time was over although nobody was gone, and since when.
    private readonly Dictionary<EntityId, long> _overdue = [];

    // Who has yet to hear of the gift that landed, and the gifts that wait for their answer.
    private readonly Queue<string> _toHear = new();
    private readonly Queue<EntityId> _wardsToHear = new();

    // The wards that took something from the gift that is worked out.
    private readonly List<EntityId> _warding = [];
    private readonly HashSet<int> _unanswered = [];

    // Which rule attached another or created an entity with rules, and who has to hear next that one has ended.
    private readonly Dictionary<EntityId, EntityId> _startedBy = [];
    private (EntityId Ended, EntityId By)? _endToHear;

    // What sleeping rules have to hear when they wake, and whose rules were cancelled.
    private readonly List<(EntityId Ended, EntityId By)> _missed = [];
    private readonly Dictionary<EntityId, EntityId> _cancelled = [];
    private readonly List<int> _askedInCall = [];

    // What the game around the world has heard and read.
    private readonly HashSet<EntityId> _heardOf = [];
    private readonly HashSet<EntityId> _asleep = [];
    private readonly Dictionary<EntityId, (double Maximum, long Revision, long OfWorld)> _maxima = [];
    private int _lastGift;
    private World _world;
    private bool _isPaused;
    private int _failures;
    private (uint, WildTimer)? _lastTimer;

    public RuleModelCheck(int seed)
    {
        _choices = new Random(seed);
        RuleSchemaBuilder rules = new();
        _gold = rules.States.AddState("gold", 1, WildForms.Default.Int32);
        _give = new Give(this);
        rules.AddOperation("give", _give);
        _life = rules.AddLife(new HundredLife());
        rules.AddRule("wild", 1, new Wild(this), WildForms.Default.WildState);
        rules.AddRule("walker", 1, new Walker(this));
        rules.AddRule("doer", 1, new Doer(this));
        rules.AddRule("claimer", 1, new Claimer(this));
        rules.AddRule("stacker", 1, new Stacker(this), WildForms.Default.WildState);
        _hold = rules.AddClaim("hold", new ClaimOptions { HoldsTarget = true });
        _body = rules.AddClaim("body", new ClaimOptions { IsExclusive = true });
        _room = rules.AddClaim("room", 1, WildForms.Default.Int32, new ClaimOptions { StaysWhileHeld = true }, new RoomForTen());
        rules.AddRule("ward", 1, new Ward(this), WildForms.Default.WildState);
        _schema = rules.Build(new ContentReader());
        _world = new World(_schema, TicksPerSecond, (ulong)seed);
        SetLimits();
        _save = _world.CreateSnapshot();
        _known.Add(_world.Entity);
    }

    public List<string> Told { get; } = [];

    public int Stopped { get; private set; }

    // A loaded world has the usual ones.
    private void SetLimits()
    {
        _world.LongestChain = 2;
        _world.MostRequestsPerStep = 30;
        ListenAsAGame();
    }

    /// <summary>Asks for things from outside and lets a tick pass.</summary>
    public void Step()
    {
        for (int paused = _choices.Next(3); paused > 0; paused--)
        {
            AskForSomething();
            _isPaused = true;
            TakeStep(_world.StepPaused);
            _isPaused = false;
        }
        AskForSomething();
        AskForSomething();
        AskAtTheLastMoment();
        LetSeveralRunOut();
        _met.Clear();
        TakeStep(_world.Step);
    }

    // Lets several times run out while somebody sleeps, and then another one arrive that is as strong as the first.
    private void LetSeveralRunOut()
    {
        if (_sleeper.Left == 0)
        {
            EntityId owner = _known[_choices.Next(_known.Count)];
            if (owner != _world.Entity && _world.Exists(owner) && !IsRule(owner) && ReasonsOf(owner) == SleepReasons.None)
            {
                _sleeper = (owner, Lasting(_choices.Next(2) == 0), 14);
                _world.Attach(owner, _sleeper.First);
                _world.Attach(owner, Lasting(isShy: false));
            }
            return;
        }
        _sleeper.Left--;
        switch (_sleeper.Left)
        {
            case 12 when _choices.Next(2) == 0:
                _world.Leave(_sleeper.Owner);
                break;
            case 12:
                _world.Request(_life.Kill, new Kill(_sleeper.Owner));
                break;
            case 1 when _choices.Next(2) == 0 && _world.Exists(_sleeper.Owner):
                _world.Attach(_sleeper.Owner, _sleeper.First with { Ticks = 0, IsShy = false });
                break;
            case 0:
                _world.Return(_sleeper.Owner);
                _world.Request(_life.Revive, new Revive(_sleeper.Owner, 1000));
                break;
        }
    }

    private StackerParameters Lasting(bool isShy)
    {
        while (true)
        {
            StackerParameters parameters = new(_choices.Next(1000), (2 * _choices.Next(2, 6)) + 1, IsLasting: true, isShy);
            if (parameters.Strength is not null && !parameters.Stack.IsLine
                && parameters.StaysAwakeWhile == SleepReasons.None
                && !parameters.Stack.IsPerSource
                && parameters.AlwaysKeepsBoth
                && !parameters.ClaimsBody && !parameters.HoldsOwner && !parameters.TakesRoom)
            {
                return parameters;
            }
        }
    }

    // Lets somebody leave in the very step of a beat, and come back in the very step in which a time runs out.
    private void AskAtTheLastMoment()
    {
        long next = _world.Tick + 1;
        foreach (ModelUse use in _uses.Values.Where(use => use.Counts && use.Owner != _world.Entity))
        {
            if (use.SleptAt is not null && use.EndTick == next)
            {
                _world.Return(use.Owner);
                _world.Request(_life.Revive, new Revive(use.Owner, 1000));
                foreach (HeldClaim held in _world.View.GetClaims(use.Owner, _hold))
                {
                    if (_choices.Next(2) == 0)
                    {
                        _world.End(held.Rule);
                    }
                }
            }
            else if (use.SleptAt is null && use.SleepsWhileHeld && use.Timers.Count > 0 && _uses.Count < LargestPopulation && _choices.Next(4) == 0)
            {
                _known.Add(_world.Attach(use.Owner, new ClaimerParameters(ClaimerParameters.OnlyHolds)));
            }
            else if (use.SleptAt is null
                && use.Timers.Values.Any(timer => timer.Repeat && timer.CountDue(next) > timer.TimesDue)
                && _choices.Next(4) == 0)
            {
                _world.Leave(use.Owner);
            }
        }
    }

    private void TakeStep(Action step)
    {
        _failures = 0;
        _lastTimer = null;
        step();
        _world.Events.Deliver();
        CompareWhatTheGameKnows();
        Compare();
    }

    // Each rule is heard of once when it comes and once when it goes, and nothing raises the maximum of somebody unnoticed.
    private void ListenAsAGame()
    {
        _heardOf.Clear();
        _heardOf.UnionWith(ListRules());
        _maxima.Clear();
        _asleep.Clear();
        _asleep.UnionWith(ListRules().Where(use => !_world.View.IsAwake(use)));
        _world.Events.Listen<Attached>(happened => Assert.IsTrue(_heardOf.Add(happened.Rule), "It was attached twice."));
        _world.Events.Listen<FellAsleep>(happened => _asleep.Add(happened.Rule));
        _world.Events.Listen<Awoke>(happened => Assert.IsTrue(_asleep.Remove(happened.Rule), "One woke that was awake."));
        _world.Events.Listen<Ended>(happened =>
        {
            _asleep.Remove(happened.Rule);
            Assert.IsTrue(_heardOf.Remove(happened.Rule), "One ended that nobody had heard of.");
        });
    }

    private List<EntityId> ListRules()
    {
        List<EntityId> rules = [];
        foreach (EntityId use in _world.Store.With(_schema.Rule))
        {
            if (_world.Exists(use))
            {
                rules.Add(use);
            }
        }
        return rules;
    }

    private void CompareWhatTheGameKnows()
    {
        Assert.IsTrue(_heardOf.SetEquals(ListRules()), "The game has not heard of the rules that there are.");
        Assert.IsTrue(_asleep.SetEquals(ListRules().Where(use => !_world.View.IsAwake(use))), "The game has not heard who sleeps.");
        long ofWorld = _world.View.GetRevision(_world.Entity);
        foreach (EntityId entity in _known)
        {
            // For somebody dead or away the maximum is what it will be once they are back, which changes with time alone.
            if (!_world.Exists(entity) || !_world.View.Has(entity, _life) || _life.IsDead(_world.View, entity) || _world.View.IsAway(entity))
            {
                _maxima.Remove(entity);
                continue;
            }
            (double Maximum, long Revision, long OfWorld) now =
                (_world.View.GetMaximum(entity, _life), _world.View.GetRevision(entity), ofWorld);
            if (_maxima.TryGetValue(entity, out (double Maximum, long Revision, long OfWorld) before) && before.Maximum != now.Maximum)
            {
                Assert.AreNotEqual((before.Revision, before.OfWorld), (now.Revision, now.OfWorld), $"The maximum of {entity} changed.");
            }
            _maxima[entity] = now;
        }
    }

    private void AskForSomething()
    {
        int told = Told.Count;
        EntityId some = _choices.Next(6) == 0 ? _world.Entity : _known[_choices.Next(_known.Count)];
        RuleParameters parameters = _choices.Next(18) switch
        {
            > 11 when _stackers.Count < LargestPopulation => new StackerParameters(_choices.Next(1000), _choices.Next(30)),
            > 11 => new WalkerParameters(),
            0 or 1 => new WalkerParameters(),
            > 7 => new ClaimerParameters(_choices.Next(20), (SleepReasons)_choices.Next(4)),
            2 or 3 => new WardParameters(_choices.Next(1, 4)),
            _ => new WildParameters(_choices.Next(9), _choices.Next(30), (SleepReasons)_choices.Next(4)),
        };
        switch (_choices.Next(10))
        {
            case 0 or 1 when _uses.Count < LargestPopulation:
                EntityId created = _world.Create(new NewEntity { States = [_gold.WithValue(100), _life.WithFull()], Rules = [parameters, new WildParameters(1), new StackerParameters(_choices.Next(1000), _choices.Next(30))] });
                Assert.IsFalse(_world.Exists(created), "An entity exists before it has landed.");
                _known.Add(created);
                break;
            case 2 when !IsRule(some):
                EntityId[] neighbours = FindNeighbours(some, _choices.Next(8));
                Placing placing = (parameters as StackerParameters)?.PlaceIn(_choices.Next(4)) ?? default;
                _known.Add(_world.Attach(new Attach(some, parameters) { BoundTo = neighbours, Placing = placing }));
                break;
            case 3 when some != _world.Entity:
                _world.Remove(some);
                break;
            case 4 when IsRule(some):
                _world.End(some);
                break;
            case 6:
                _world.Leave(some);
                break;
            case 7:
                _world.Return(some);
                break;
            case 8:
                _world.Request(_life.Kill, new Kill(some));
                break;
            case 9:
                _world.Request(_life.Revive, new Revive(some, 1000));
                break;
            case 5:
                _world.Request(_give, new Gift(0, some, _choices.Next(2) == 0 ? _world.Entity : _known[^1], _choices.Next(30)));
                break;
        }
        Assert.HasCount(told, Told, "A rule was called between two steps.");
    }

    public void SaveAndLoad()
    {
        // The first save still has what ended in the last step, and a load leaves it out.
        _world = World.Load(_schema, Save());
        byte[] json = Save();
        _world = World.Load(_schema, json);
        Assert.AreSequenceEqual(json, Save());
        SetLimits();
        _failures = 0;
        Compare();
    }

    private byte[] Save()
    {
        _world.CopyTo(_save);
        using MemoryStream json = new();
        using (Utf8JsonWriter writer = new(json))
        {
            _save.Write(writer);
        }
        return json.ToArray();
    }

    // The world catches what a rule fails with, and so the assertions made in one.
    private void CheckFailures()
    {
        if (_world.Errors.FirstOrDefault(error => error.Exception is AssertFailedException) is { } failed)
        {
            throw failed.Exception;
        }
        int stopped = _world.Errors.Count(error => error.Exception.Message.StartsWith("More than", StringComparison.Ordinal));
        Assert.HasCount(_failures + stopped, _world.Errors);
        Stopped += stopped;
        if (stopped > 0)
        {
            _unanswered.Clear();
        }
        Assert.IsEmpty(_unanswered, "A request got no answer.");
        Assert.IsNull(_endToHear, "A rule was not told that one which it attached has ended.");
        CheckThatAllHeard();
    }

    // Whoever asked to end while the others were told does not hear it.
    private void CheckThatAllHeard() =>
        Assert.IsTrue(
            _wardsToHear.All(ward => _uses[ward].IsEnding) && _toHear.All(listener => !WouldHear(listener)), "Somebody was not told of a gift.");

    private bool WouldHear(string listener) =>
        _uses.Any(use => listener.StartsWith($"{use.Key.Serial} ", StringComparison.Ordinal) && !use.Value.IsEnding && use.Value.SleptAt is null);

    private void Heard(RuleContext rule, string role)
    {
        Called(rule, $"heard as {role}");
        while (_toHear.Peek() != $"{rule.Id.Serial} {role}")
        {
            Assert.IsFalse(WouldHear(_toHear.Dequeue()), "A gift was told in the wrong order.");
        }
        _toHear.Dequeue();
        if (rule.Random.Next(3) == 0)
        {
            Act(rule, _uses[rule.Id]);
        }
    }

    private void ExpectToHear(EntityId owner, string role)
    {
        foreach (EntityId use in _uses.Where(use => use.Value.Owner == owner && use.Value.IsWild && !use.Value.IsEnding && use.Value.SleptAt is null)
            .Select(use => use.Key).OrderBy(use => use.Serial))
        {
            _toHear.Enqueue($"{use.Serial} {role}");
        }
    }

    private void AskToGive(RuleContext rule, EntityId to)
    {
        EntityId from = rule.Random.Chance(0.5) ? rule.Owner : _known[^(rule.Random.Next(Math.Min(_known.Count, 40)) + 1)];
        int id = ++_lastGift;
        _unanswered.Add(id);
        _askedInCall.Add(id);
        rule.Request(_give, new Gift(id, from, to, rule.Random.Next(30)))
            .Then((r, given) => Answered(r, id, $"gave {given.Amount}"))
            .IfRefused((r, refusal) =>
            {
                Assert.AreEqual(refusal == Refusal.Gone, !r.Exists(from) || !r.Exists(to));
                Answered(r, id, refusal.Reason);
            });
    }

    private void Answered(RuleContext rule, int id, string what)
    {
        Tell(rule, $"{what} ({id})");
        Assert.IsTrue(_unanswered.Remove(id), "A request was answered twice.");
        Assert.AreEqual(_uses.ContainsKey(rule.Id), rule.Exists(rule.Id));
        if (rule.Random.Next(4) == 0 && _uses.TryGetValue(rule.Id, out ModelUse? use) && !use.IsEnding)
        {
            Act(rule, use, mayBind: use.SleptAt is null);
        }
    }

    // What a call that fails had asked for is dropped.
    private void Fail()
    {
        _failures++;
        _unanswered.ExceptWith(_askedInCall);
    }

    // One that was attached asleep is told only when it wakes, and after a load one that has ended can no longer be read.
    private bool IsRule(EntityId entity) => _rules.Contains(entity) || _world.View.IsRule(entity);

    private void Compare()
    {
        CheckFailures();
        _rules.UnionWith(_known.Where(_world.View.IsRule));
        foreach ((EntityId use, ModelUse model) in _uses)
        {
            Assert.IsTrue(_world.Exists(use), "A rule went without its last call.");
            Assert.IsTrue(_world.Exists(model.Owner), "A rule outlived its owner.");
            Assert.IsTrue(
                model.BoundTo == default || (_world.Exists(model.BoundTo) && !IsDead(model.BoundTo)), "A rule outlived what it is bound to.");
            SleepReasons reasons = ReasonsFor(model);
            Assert.AreEqual(reasons != SleepReasons.None, model.SleptAt is not null, "A rule sleeps and should not, or the other way.");
            Assert.AreEqual(model.SleptAt is null, _world.View.IsAwake(use));
            Assert.IsFalse(model.Lives <= Lifetime.UntilDeath && IsDead(model.Owner), "A rule outlived the death of its owner.");
            Assert.IsFalse(model.Lives <= Lifetime.UntilAway && _world.View.IsAway(model.Owner), "A rule stayed for one who left.");
            if (model.SleptAt is not null)
            {
                continue;
            }
            // One that is due when it wakes, after the times of this step, ends with the next. It may have been so before.
            Assert.IsTrue(
                model.EndTick > _world.Tick || (model.WokeAt == _world.Tick && IsDueWhenItWoke(model)), "A rule outlived its duration.");
            foreach ((WildTimer timer, ModelTimer running) in model.Timers)
            {
                Assert.AreEqual(running.TimesDue, running.CountDue(_world.Tick), $"The timer {timer} was not told.");
            }
        }
        foreach (EntityId entity in _known)
        {
            Assert.IsFalse(_told.Contains(entity) && !_uses.ContainsKey(entity) && _world.Exists(entity), "A rule came back.");
        }
        foreach ((EntityId use, ModelUse model) in _uses.Where(use => _world.View.GetParameters(use.Key) is DoerParameters))
        {
            Assert.IsFalse(
                _startedBy.TryGetValue(use, out EntityId by) && _cancelled.GetValueOrDefault(by) == model.Owner,
                "An action outlived the cancelled rule that attached it.");
            Assert.IsFalse(IsHeld(use, model.Owner, _hold), "An action goes on although its owner is held.");
        }
        // Most of those known are gone by the end of a long run.
        EntityId[] present = [.. _known.Where(_world.Exists).Distinct()];
        CompareClaims(present);
        CompareStacks(present);
        Assert.IsFalse(_dropped.Any(_world.Exists), "What a failed call asked for was done.");
        foreach ((EntityId started, EntityId by, Lasts lasts) in _endsWith)
        {
            bool mayExist = _uses.TryGetValue(by, out ModelUse? use)
                && (use.SleptAt is null || (lasts == Lasts.WithRule && !ReasonsFor(use).HasFlag(SleepReasons.OwnerDead)));
            Assert.IsFalse(_world.Exists(started) && !mayExist, "It outlived the rule it was to end with, or that fell asleep.");
        }
    }

    private bool IsDead(EntityId entity) =>
        _world.Exists(entity) && _world.View.Has(entity, _life) && _life.GetCondition(_world.View, entity) == LifeCondition.Dead;

    private SleepReasons ReasonsOf(EntityId owner) =>
        (IsDead(owner) ? SleepReasons.OwnerDead : SleepReasons.None)
            | (_world.View.IsAway(owner) ? SleepReasons.OwnerAway : SleepReasons.None);

    private SleepReasons ReasonsFor(ModelUse use) =>
        (ReasonsOf(use.Owner) & ~use.StaysAwakeWhile)
            | (use.SleepsWhileHeld && IsHeld(use.Id, use.Owner, _hold) ? SleepReasons.OwnerHeld : SleepReasons.None);

    // What belongs to a hold is not held by it.
    private bool IsHeld(EntityId use, EntityId owner, ClaimKind kind)
    {
        foreach (HeldClaim hold in _world.View.GetClaims(owner, kind))
        {
            (EntityId top, EntityId starter) = (TopOf(hold.Rule), use);
            while (starter != top && _startedBy.TryGetValue(starter, out EntityId next))
            {
                starter = next;
            }
            if (starter != top)
            {
                return true;
            }
        }
        return false;
    }

    private EntityId TopOf(EntityId holder) =>
        _startedBy.TryGetValue(holder, out EntityId starter) && _endsWith.Exists(end => end.Started == holder && end.By == starter)
            ? TopOf(starter)
            : holder;

    private void CompareClaims(EntityId[] present)
    {
        foreach (EntityId target in present)
        {
            int[] values = _world.View.GetClaimValues(target, _room).ToArray();
            Assert.IsLessThanOrEqualTo(10, values.Sum(), "More was claimed than there is room for.");
            Assert.IsLessThanOrEqualTo(1, _world.View.GetClaims(target, _body).Length, "Two have an exclusive claim.");
            foreach (ClaimKind kind in new ClaimKind[] { _hold, _body, _room })
            {
                HeldClaim[] held = _world.View.GetClaims(target, kind).ToArray();
                Assert.AreSequenceEqual(held.OrderBy(claim => claim.Order), held);
                for (int index = 0; index < held.Length; index++)
                {
                    (EntityId, ClaimKind, EntityId) key = (held[index].Rule, kind, target);
                    Assert.IsTrue(_claimOrders.TryAdd(key, held[index].Order) || _claimOrders[key] <= held[index].Order);
                    _claimOrders[key] = held[index].Order;
                    if (_uses.ContainsKey(held[index].Rule))
                    {
                        Assert.AreEqual(_claims[key], (held[index].Priority, kind == _room ? values[index] : 0));
                    }
                }
                if (!_world.View.IsAway(target))
                {
                    Assert.AreEqual(held.Length > 0, _world.Store.Has(target, kind.Told), "A condition was not told.");
                }
            }
        }
        foreach ((EntityId rule, ClaimKind kind, EntityId target) in _claims.Keys)
        {
            SleepReasons reasons = ReasonsFor(_uses[rule]);
            bool counts = HasClaim(rule, kind, target);
            Assert.IsTrue(counts || reasons != SleepReasons.None, "A rule lost a claim and was not told.");
            Assert.IsTrue(
                !counts || reasons == SleepReasons.None || (reasons == SleepReasons.OwnerHeld && kind != _body),
                "A sleeping rule kept a claim.");
        }
    }

    private void CompareStacks(EntityId[] present)
    {
        foreach ((ModelBeats beats, long endTick) in _finished)
        {
            // What was dropped because too much was asked for is not told either.
            Assert.IsTrue(
                beats.HasWaited || beats.Stopped != Stopped || beats.Told >= (endTick - 1 - beats.Start) / 3, "A stacker did not hear its beats.");
        }
        _finished.Clear();
        List<(EntityId Use, EntityId Owner, StackerParameters Parameters, SleepReasons Reasons)> all = [];
        foreach (EntityId use in _world.Store.With(_schema.Rule))
        {
            if (_world.Exists(use) && _world.Store.Get(use, _schema.Rule).Parameters is StackerParameters parameters)
            {
                Assert.IsTrue(_world.Store.TryGetTarget(use, _schema.Owner, out EntityId owner));
                SleepReasons reasons = (ReasonsOf(owner) & ~parameters.StaysAwakeWhile)
                    | ((parameters.SleepsWhileHeld || parameters.Stack.IsLine) && IsHeld(use, owner, _hold) ? SleepReasons.OwnerHeld : SleepReasons.None);
                all.Add((use, owner, parameters, reasons));
                if (HasRunOut(use) && (reasons & (SleepReasons.OwnerDead | SleepReasons.OwnerAway)) == SleepReasons.None)
                {
                    // Somebody may have come back only after the times of this step had run out.
                    _overdue.TryAdd(use, _world.Tick);
                    Assert.IsLessThanOrEqualTo(_overdue[use] + 1, _world.Tick, "A stacker outlived its time.");
                }
                else
                {
                    _overdue.Remove(use);
                }
                _world.Store.TryGet(use, _schema.Asleep, out SleepReasons stored);
                Assert.AreEqual(reasons, stored & ~SleepReasons.NotStrongest, "A stacker sleeps for other reasons than it should.");
                if (_beats.TryGetValue(use, out ModelBeats? beats))
                {
                    beats.HasWaited |= stored.HasFlag(SleepReasons.NotStrongest);
                }
                Assert.AreEqual(_world.View.IsAwake(use), _stackers.GetValueOrDefault(use), "A stacker was not told whether it is awake.");
                Assert.IsTrue(reasons == SleepReasons.None || !_world.View.IsAwake(use), "A stacker is awake and should sleep.");
                Assert.IsFalse(
                    parameters.IsStoppedByBody && _world.View.IsAwake(use) && IsHeld(use, owner, _body), "A stacker goes on although it is stopped.");
            }
        }
        Assert.IsTrue(_stackers.Keys.All(_world.Exists), "A stacker went without its last call.");
        Dictionary<EntityId, double> most = [];
        foreach (var stack in all.GroupBy(use =>
            (use.Owner, use.Parameters.Stack, use.Parameters.Stack.IsPerSource ? _world.View.GetSource(use.Use) : default)))
        {
            var free = stack.Where(use => !use.Parameters.Competes).ToArray();
            Assert.IsTrue(free.All(use => use.Reasons != SleepReasons.None || _world.View.IsAwake(use.Use)), "One without a strength waits.");
            // One whose time was over when its owner came back after the times of this step ends with the next.
            var ready = stack.Except(free).Where(use => use.Reasons == SleepReasons.None
                && (_world.View.IsAwake(use.Use) || !HasRunOut(use.Use))).ToArray();
            if (ready.Length > 0)
            {
                var awake = ready.Where(use => _world.View.IsAwake(use.Use)).ToArray();
                Assert.HasCount(1, awake, "Not exactly one of a stack is awake.");
                Assert.AreEqual(ready.Max(use => StrengthOf(use.Use, use.Parameters)), StrengthOf(awake[0].Use, awake[0].Parameters));
            }
            // What counts once the owner is back.
            var coming = stack.Where(use => !use.Reasons.HasFlag(SleepReasons.OwnerHeld)
                && (_world.View.IsAwake(use.Use) || !HasRunOut(use.Use))).ToArray();
            var strongest = coming.Where(use => use.Parameters.Competes).OrderByDescending(use => StrengthOf(use.Use, use.Parameters)).Take(1);
            double sum = coming.Count(use => !use.Parameters.Competes)
                + strongest.Sum(use => StackerParameters.LifeOf(use.Parameters.Strength - CallsOf(use.Use, use.Parameters)));
            most[stack.Key.Owner] = most.GetValueOrDefault(stack.Key.Owner) + sum;
        }
        foreach (EntityId entity in present.Where(entity => _world.View.Has(entity, _life)))
        {
            double maximum = 100 + most.GetValueOrDefault(entity);
            Assert.AreEqual(maximum, _world.View.GetMaximum(entity, _life));
            Assert.IsTrue(
                ReasonsOf(entity) != SleepReasons.None || _world.Store.Get(entity, _life.State) <= maximum, "Life was not cut.");
        }
    }

    private bool HasRunOut(EntityId use) =>
        _world.Store.TryGet(use, _schema.Duration, out RuleDuration duration) && duration.HasRunOut(_world.Tick);

    // Every time that it was renewed takes one from it, but not from its place in a line.
    private double StrengthOf(EntityId use, StackerParameters parameters)
    {
        double stored = _world.Store.Get(use, _schema.Strength);
        Assert.IsTrue(parameters.Stack.IsLine || stored == parameters.Strength!.Value - CallsOf(use, parameters));
        return stored;
    }

    private int CallsOf(EntityId use, StackerParameters parameters) =>
        _world.Store.Get(use, (StateKind<WildState>)_schema.RuleOf(parameters).State!).Calls;

    private bool HasClaim(EntityId rule, ClaimKind kind, EntityId target) =>
        _world.View.GetClaims(target, kind).ToArray().Any(held => held.Rule == rule);

    private void AskForClaims(RuleContext rule)
    {
        EntityId id = rule.Id;
        List<(Claim Claim, int Value)> wanted = [];
        for (int count = rule.Random.Next(2); count >= 0; count--)
        {
            EntityId target = _known[^(rule.Random.Next(Math.Min(_known.Count, 15)) + 1)];
            target = IsRule(target) ? rule.Owner : target;
            int value = rule.Random.Next(6) + 1;
            int priority = rule.Random.Next(3);
            (Claim Claim, int Value) next = (target == _world.Entity ? 2 : rule.Random.Next(3)) switch
            {
                0 => (_hold.On(target), 0),
                1 => (_body.On(target, priority), 0),
                _ => (_room.On(target, value), value),
            };
            if (!wanted.Exists(other => other.Claim.Kind == next.Claim.Kind && other.Claim.Target == target))
            {
                wanted.Add(next);
            }
        }
        rule.Claim([.. wanted.Select(want => want.Claim)])
            .Then((r, _) =>
            {
                Tell(r, "claimed");
                foreach ((Claim claim, int value) in wanted)
                {
                    _claims[(id, claim.Kind, claim.Target)] = (claim.Priority, value);
                }
            })
            .IfRefused((r, refusal) =>
            {
                Tell(r, $"refused {refusal.Claim?.Kind}");
                Assert.IsTrue(
                    !_uses.ContainsKey(id)
                        || refusal.Reason.Contains("immune", StringComparison.Ordinal)
                        || wanted.Exists(want => !CanHave(id, want.Claim, want.Value)),
                    "A claim was refused that fits.");
            });
    }

    private bool CanHave(EntityId id, Claim claim, int value)
    {
        if (!_world.Exists(claim.Target) || IsRule(claim.Target))
        {
            return false;
        }
        HeldClaim[] held = _world.View.GetClaims(claim.Target, claim.Kind).ToArray();
        int[] values = _world.View.GetClaimValues(claim.Target, _room).ToArray();
        return claim.Kind == _body ? held.All(other => other.Rule == id || other.Priority < claim.Priority)
            : claim.Kind == _room ? value + values.Where((_, index) => held[index].Rule != id).Sum() <= 10
            : true;
    }

    private void Lost(RuleContext rule, in ClaimLost lost)
    {
        Called(rule, $"lost {lost.Kind} {lost.Reason}");
        Assert.IsTrue(_claims.Remove((rule.Id, lost.Kind, lost.Target)), "A rule lost what it did not have.");
        Assert.AreEqual(lost.Reason == ClaimLossReason.TargetGone, !rule.Exists(lost.Target));
        Assert.AreEqual(lost.Reason == ClaimLossReason.Taken, lost.NewHolder != default);
    }

    private void FellAsleep(RuleContext rule, SleepReasons reasons)
    {
        ModelUse use = Called(rule, $"asleep {reasons}");
        Assert.AreEqual(ReasonsFor(use), reasons);
        use.SleptAt = rule.Tick;
        if (rule.Random.Next(3) == 0)
        {
            Act(rule, use, mayBind: false);
        }
    }

    // The rule goes on as if the time had stood still, except for what counts on.
    private void Awoke(RuleContext rule, SleepReasons reasons)
    {
        Tell(rule, $"awake {reasons}");
        EntityId id = rule.Id;
        Assert.IsFalse(_missed.Exists(end => end.By == id), "A rule was not told what ended while it slept.");
        ModelUse use = _uses[rule.Id];
        Assert.AreNotEqual(SleepReasons.None, reasons);
        Assert.IsNotNull(use.SleptAt, "A rule woke that did not sleep.");
        long slept = rule.Tick - use.SleptAt.Value;
        use.SleptAt = null;
        use.WokeAt = rule.Tick;
        foreach (ModelTimer timer in use.Timers.Values)
        {
            timer.Start += timer.Counts ? 0 : slept;
        }
        use.EndTick += use.Counts || use.EndTick == long.MaxValue ? 0 : slept;
        Assert.IsTrue(!use.Counts || use.EndTick > rule.Tick, "A rule woke although its time had run out.");
        if (rule.Random.Next(3) == 0)
        {
            Act(rule, use);
        }
    }

    private void Attached(
        RuleContext rule, bool isWild, WildParameters? wild = null, ClaimerParameters? claimer = null, DoerParameters? doer = null)
    {
        Tell(rule, "attached");
        Assert.IsTrue(_told.Add(rule.Id), "A rule was told twice that it is attached.");
        Assert.IsTrue(rule.Exists(rule.Id) && rule.Exists(rule.Owner));
        ModelUse use = new(rule.Owner, isWild)
        {
            Id = rule.Id,
            Source = rule.Source,
            Lives = wild?.Lives ?? (doer is null ? Lifetime.UntilRemoved : Lifetime.UntilDown),
            StaysAwakeWhile = wild?.StaysAwakeWhile ?? claimer?.StaysAwakeWhile ?? SleepReasons.None,
            SleepsWhileHeld = claimer?.SleepsWhileHeld ?? wild?.SleepsWhileHeld ?? false,
            Counts = wild?.Counts ?? false,
            WokeAt = rule.Tick,
        };
        int ticks = wild?.Ticks ?? doer?.Ticks ?? 0;
        if (_asked.Remove(rule.Id, out (EntityId BoundTo, EntityId Source) asked))
        {
            use.BoundTo = asked.BoundTo;
            Assert.AreEqual(asked.Source, rule.Source);
        }
        use.EndTick = ticks == 0 ? long.MaxValue : rule.Tick + ticks;
        _uses.Add(rule.Id, use);
        _known.Add(rule.Id);
    }

    private ModelUse Called(RuleContext rule, string what)
    {
        Tell(rule, what);
        Assert.IsTrue(_uses.TryGetValue(rule.Id, out ModelUse? use), "A rule was called before it began or after its end.");
        Assert.IsFalse(use.IsEnding, "A rule was called after it asked to end.");
        Assert.IsNull(use.SleptAt, "A rule was called while it slept.");
        Assert.AreEqual(use.Owner, rule.Owner);
        return use;
    }

    private void Ended(RuleContext rule, EndReason reason)
    {
        Tell(rule, $"ended {reason}");
        Assert.IsTrue(_uses.Remove(rule.Id, out ModelUse? use), "A rule ended twice.");
        Assert.IsFalse(rule.Exists(rule.Id));
        if (reason == EndReason.Finished && !use.IsEnding && use.SleptAt is not null)
        {
            foreach (ModelTimer timer in use.Timers.Values.Where(timer => timer.Counts))
            {
                Assert.AreEqual(timer.CountDue(use.EndTick), timer.TimesDue, "A rule ended without its late beats.");
            }
        }
        Assert.IsTrue(reason is not (EndReason.Failed or EndReason.Finished) || use.HasFailed == (reason == EndReason.Failed));
        EntityId ended = rule.Id;
        if (_startedBy.TryGetValue(ended, out EntityId by)
            && _uses.TryGetValue(by, out ModelUse? giver) && !giver.IsEnding)
        {
            if (rule.World.IsAwake(by) && giver.SleptAt is null)
            {
                _endToHear = (ended, by);
            }
            else
            {
                _missed.Add((ended, by));
            }
        }
        _missed.RemoveAll(end => end.By == ended);
        if (reason == EndReason.Cancelled)
        {
            _cancelled.Add(ended, use.Owner);
        }
        foreach ((EntityId Rule, ClaimKind Kind, EntityId Target) claim in _claims.Keys.Where(claim => claim.Rule == ended))
        {
            _claims.Remove(claim);
        }
        _watches.RemoveAll(watch => watch.Rule == ended);
        Assert.IsTrue(
            rule.Exists(use.Owner) ? reason != EndReason.OwnerRemoved : reason is EndReason.OwnerRemoved or EndReason.BondEnded);
        Assert.IsTrue(use.IsEnding || (reason == EndReason.Finished
            ? use.Charges == 0 || use.EndTick == rule.Tick || IsLateSinceItWoke(use) || (use.SleptAt is not null && use.Counts && use.EndTick < rule.Tick)
            // One that is used up can be bound to another that was used up with it.
            : use.Charges != 0 || reason == EndReason.BondEnded), $"{reason} with {use.Charges} charges, end {use.EndTick} at {rule.Tick}, asleep {use.SleptAt}");
        Assert.IsTrue(reason != EndReason.BondEnded || !rule.Exists(use.BoundTo) || IsDead(use.BoundTo));
        Assert.IsTrue(reason != EndReason.OwnerDied || IsDead(use.Owner));
        Assert.IsTrue(reason != EndReason.OwnerLeft || rule.World.IsAway(use.Owner));
        if (rule.Random.Next(3) == 0)
        {
            _known.Add(rule.Create(new NewEntity(), Lasts.ByItself));
        }
    }

    // It fell asleep when it was due, and woke after the times of that step.
    private bool IsLateSinceItWoke(ModelUse use) => use.WokeAt == _world.Tick - 1 && IsDueWhenItWoke(use);

    private static bool IsDueWhenItWoke(ModelUse use) => use.EndTick == use.WokeAt || (!use.Counts && use.EndTick < use.WokeAt);

    private void AssertThatOthersWereInterrupted(EntityId owner, StackerParameters order)
    {
        List<EntityId> line = [];
        _world.View.FindStack(owner, new StackId("doing") { IsLine = true }, line);
        foreach (EntityId use in line)
        {
            bool hasBegun = _uses.TryGetValue(use, out ModelUse? model);
            bool goesOn = ((DoerParameters)_world.View.GetParameters(use)).GoesOnFor(order);
            Assert.IsTrue(hasBegun && (goesOn || model!.IsEnding), "An order did not interrupt an action.");
        }
    }

    private void HeardOfEnd(RuleContext rule, in StartedRuleEnded happened)
    {
        (EntityId ended, EntityId id) = (happened.Rule, rule.Id);
        Assert.AreEqual(_told.Contains(ended), happened.HadBegun && !_stackers.ContainsKey(ended));
        Assert.AreEqual(happened.Reason == EndReason.Failed, happened.Why is not null);
        int missed = _missed.FindIndex(end => end.By == id);
        if (missed >= 0 && _endToHear is null && happened.HadBegun)
        {
            Assert.AreEqual((ended, id), _missed[missed]);
            _missed.RemoveAt(missed);
            Tell(rule, $"heard late that {ended.Serial} ended {happened.Reason}");
            return;
        }
        if (_uses[id].SleptAt is not null)
        {
            // One that its entity was created with is not noted, and no more to be read.
            Assert.IsTrue(!happened.HadBegun || !_startedBy.ContainsKey(ended), "A rule heard twice of the same end.");
            Tell(rule, $"heard late that {ended.Serial} ended");
            return;
        }
        if (_endToHear is null)
        {
            Assert.IsTrue(_world.Store.TryGetTarget(ended, _schema.Owner, out EntityId owner));
            bool wasAttached = _startedBy.TryGetValue(ended, out EntityId by);
            Assert.AreEqual(id, wasAttached ? by : _startedBy[owner]);
            Assert.IsTrue(!wasAttached || !_told.Contains(ended), "A rule was told twice of the same end.");
        }
        else
        {
            Assert.AreEqual((ended, id), _endToHear);
            _endToHear = null;
        }
        ModelUse use = Called(rule, $"heard that {ended.Serial} ended {happened.Reason}");
        if (rule.Random.Next(4) == 0)
        {
            Act(rule, use);
        }
    }

    // Serials, because a world that was loaded may give a new entity another slot.
    private void Tell(RuleContext rule, string what)
    {
        Assert.IsNull(_endToHear, "A rule was not told that one which it attached has ended.");
        _askedInCall.Clear();
        Told.Add($"{rule.Tick} {rule.Id.Serial} of {rule.Owner.Serial}: {what}");
    }

    // What sleeps or may do so cannot start something that ends with it.
    private void Act(RuleContext rule, ModelUse use, bool mayBind = true)
    {
        EntityId some = _known[^(rule.Random.Next(Math.Min(_known.Count, 40)) + 1)];
        Lasts lasts = (Lasts)rule.Random.Next(3);
        lasts = mayBind ? lasts : Lasts.ByItself;
        switch (rule.Random.Next(25))
        {
            case >= 23 when !IsRule(some) && _uses.Count < LargestPopulation:
                EntityId actor = rule.Random.Next(4) == 0 ? some : rule.Owner;
                Attach doing = new(actor, new DoerParameters(rule.Random.Next(12), 1 + rule.Random.Next(30))) { Lasts = lasts };
                rule.Attach(doing, out EntityId done).MayBeRefused();
                bool isOwn = actor == rule.Owner || rule.Owner == _world.Entity
                    || (!_world.Store.Has(rule.Owner, _life.State) && use.Source != default);
                _asked.Add(done, (default, isOwn ? use.Source : rule.Owner));
                _startedBy.Add(done, rule.Id);
                NoteStarted(rule, done, lasts);
                break;
            case < 4 when rule.Random.Chance(0.5) && _uses.Count < LargestPopulation:
                EntityId created = rule.Create(
                    new NewEntity { Rules = [new WildParameters(rule.Random.Next(9)), new WalkerParameters()] }, lasts);
                Assert.IsFalse(rule.Exists(created), "An entity exists before it has landed.");
                _known.Add(created);
                _startedBy.Add(created, rule.Id);
                NoteStarted(rule, created, lasts);
                break;
            case 4 or 5 when !IsRule(some) && _uses.Count < LargestPopulation:
                EntityId other = rule.Random.Chance(0.4) ? _known[^(rule.Random.Next(Math.Min(_known.Count, 40)) + 1)] : default;
                EntityId[] neighbours = FindNeighbours(some, rule.Random.Next(8));
                other = neighbours is [EntityId neighbour] ? neighbour : other;
                Attach attach = new(some, new WildParameters(rule.Random.Next(9), rule.Random.Next(30), (SleepReasons)rule.Random.Next(4)))
                {
                    BoundTo = other == default ? null : [other],
                    Lasts = lasts,
                };
                rule.Attach(attach, out EntityId attached).MayBeRefused();
                bool isForOwner = some != rule.Owner && rule.Owner != _world.Entity
                    && (_world.Store.Has(rule.Owner, _life.State) || use.Source == default);
                EntityId source = isForOwner ? rule.Owner : use.Source;
                _asked.Add(attached, (other, source));
                _startedBy.Add(attached, rule.Id);
                NoteStarted(rule, attached, lasts);
                break;
            case 6 when some != _world.Entity:
                rule.Remove(some);
                break;
            case 7 when IsRule(some):
                rule.End(some);
                break;
            case 19:
                rule.Leave(some).MayBeRefused();
                break;
            case 20:
                rule.Return(some).MayBeRefused();
                break;
            case 21:
                rule.Request(_life.Kill, new Kill(some)).MayBeRefused();
                break;
            case 22:
                rule.Request(_life.Revive, new Revive(some, 1000)).MayBeRefused();
                break;
            case >= 16 and < 23:
                AskToGive(rule, some);
                break;
            case 8:
                // The rest of this call still counts.
                use.IsEnding = true;
                if (rule.Random.Chance(0.5))
                {
                    use.HasFailed = true;
                    rule.Fail(new Refusal("no luck"));
                }
                rule.End();
                break;
            case 9:
                _dropped.Add(rule.Create(new NewEntity { Rules = [new WildParameters(0)] }, Lasts.ByItself));
                Fail();
                // What it asked for is dropped, its end included.
                use.IsEnding = false;
                use.HasFailed = false;
                throw new InvalidOperationException("A rule that fails.");
        }
    }

    // Another rule of the same owner, or nothing.
    private EntityId[] FindNeighbours(EntityId owner, int index) =>
        [.. _uses.Where(use => use.Value.Owner == owner).Select(use => use.Key).OrderBy(use => use.Serial).Skip(index).Take(1)];

    private void NoteStarted(RuleContext rule, EntityId started, Lasts lasts)
    {
        if (lasts != Lasts.ByItself)
        {
            _endsWith.Add((started, rule.Id, lasts));
        }
    }

    private static void ChangeTimer(RuleContext rule, ModelUse use)
    {
        if (rule.Random.Next(6) == 0)
        {
            int ticks = rule.Random.Next(40);
            rule.SetTimeLeft(ticks == 39 ? float.PositiveInfinity : ticks / (float)TicksPerSecond);
            use.EndTick = ticks == 39 ? long.MaxValue : rule.Tick + Math.Max(1, ticks);
        }
        WildTimer timer = (WildTimer)rule.Random.Next(3);
        if (rule.Random.Next(4) == 0)
        {
            Assert.AreEqual(use.Timers.Remove(timer), rule.StopTimer(timer));
            return;
        }
        bool repeat = rule.Random.Chance(0.6);
        float seconds = timer == WildTimer.Fast && !repeat ? 0 : 0.1f + (rule.Random.Next(90) / 70f);
        bool counts = rule.Random.Chance(0.5);
        rule.StartTimer(timer, seconds, repeat, counts);
        use.Timers[timer] = new ModelTimer(seconds, repeat, counts) { Start = rule.Tick };
    }

    private void TimerDue(RuleContext rule, WildTimer timer, int times)
    {
        ModelUse use = _uses[rule.Id];
        bool runsOut = use.SleptAt is not null && use.Counts && use.EndTick <= rule.Tick;
        bool isOverdue = runsOut || use.WokeAt == rule.Tick;
        Assert.IsTrue(isOverdue || !_isPaused, "A timer ran while the world stood still.");
        if (runsOut)
        {
            Assert.IsTrue(use.Timers[timer].Counts, "A timer that stood still was told in the end.");
            Assert.IsFalse(use.IsEnding);
            Tell(rule, $"{timer} x{times} in the end");
        }
        else
        {
            Called(rule, $"{timer} x{times}");
        }
        Assert.IsTrue(use.Timers.TryGetValue(timer, out ModelTimer? running), "A timer that does not run was told.");
        int total = running.CountDue(runsOut ? use.EndTick : rule.Tick);
        Assert.AreEqual(total - running.TimesDue, times);
        running.TimesDue = total;
        if (!running.Repeat)
        {
            use.Timers.Remove(timer);
        }
        if (!isOverdue)
        {
            Assert.IsTrue(_lastTimer is null || _lastTimer.Value.CompareTo((rule.Id.Serial, timer)) < 0, "Wrong order.");
            _lastTimer = (rule.Id.Serial, timer);
        }
    }

    private sealed class ModelUse(EntityId owner, bool isWild)
    {
        public bool IsWild => isWild;

        public EntityId Id { get; init; }

        public EntityId Owner => owner;

        public EntityId Source { get; init; }

        public EntityId BoundTo { get; set; }

        public long EndTick { get; set; }

        public Lifetime Lives { get; init; }

        public SleepReasons StaysAwakeWhile { get; init; }

        public bool SleepsWhileHeld { get; init; }

        /// <summary>Whether its duration runs on while it sleeps.</summary>
        public bool Counts { get; init; }

        public long? SleptAt { get; set; }

        /// <summary>When it was first or last awake again.</summary>
        public long WokeAt { get; set; }

        public bool IsEnding { get; set; }

        public bool HasFailed { get; set; }

        /// <summary>What a ward has left, and -1 for other rules.</summary>
        public int Charges { get; set; } = -1;

        public Dictionary<WildTimer, ModelTimer> Timers { get; } = [];
    }

    private sealed class ModelTimer(float seconds, bool repeat, bool counts)
    {
        public long Start { get; set; }

        public bool Counts => counts;

        public bool Repeat => repeat;

        public int TimesDue { get; set; }

        // Counts one by one. It is never due on the tick on which it was started.
        public int CountDue(long tick)
        {
            int count = 0;
            while (tick > Start && (repeat || count == 0)
                && Math.Round((count + 1) * (double)seconds * TicksPerSecond, MidpointRounding.AwayFromZero) <= tick - Start)
            {
                count++;
            }
            return count;
        }
    }

    private sealed class Give(RuleModelCheck check) : Operation<Gift, Given>
    {
        private readonly RuleModelCheck _check = check;
        private readonly List<EntityId> _wards = [];

        protected internal override void Describe(in Gift request, OperationScope scope)
        {
            scope.AddTarget(request.To);
            scope.SetSource(request.From);
            scope.AllowChange(request.From, _check._gold);
            scope.AllowChange(request.To, _check._gold);
        }

        protected internal override Refusal? Check(in Gift request, WorldView world)
        {
            _check._warding.Clear();
            return world.TryGet(request.From, _check._gold, out int gold) && gold >= request.Amount && request.From != request.To
                ? null : new Refusal("too poor");
        }

        protected internal override Given Resolve(in Gift request, OperationRolls rolls) =>
            new(rolls.Random.Next(request.Amount + 1));

        // Each ward takes one, those of the target first and then in order of attachment.
        protected internal override Given Conclude(in Gift request, in Given outcome, WorldView world)
        {
            (EntityId from, EntityId to) = (request.From, request.To);
            _wards.Clear();
            _wards.AddRange(_check._uses.Where(use => use.Value.Charges > 0 && use.Value.SleptAt is null
                    && (use.Value.Owner == from || use.Value.Owner == to || use.Value.Owner == _check._world.Entity))
                .OrderBy(use => use.Value.Owner == to ? 0 : 1).ThenBy(use => use.Key.Serial).Select(use => use.Key));
            Assert.AreSequenceEqual(_wards.Take(_check._warding.Count), _check._warding);
            Assert.IsTrue(_wards.Count == _check._warding.Count || outcome.Amount == 0, "A ward was not asked.");
            return outcome;
        }

        protected internal override void Apply(in Gift request, in Given outcome, OperationChanges changes)
        {
            foreach (EntityId ward in _check._warding)
            {
                _check._uses[ward].Charges--;
                _check._wardsToHear.Enqueue(ward);
            }
            changes.World.TryGet(request.To, _check._gold, out int gold);
            changes.Set(request.From, _check._gold, changes.World.Get(request.From, _check._gold) - outcome.Amount);
            changes.Set(request.To, _check._gold, gold + outcome.Amount);
        }

        protected internal override void Tell(in Gift request, in Given outcome, OperationEvents events)
        {
            _check.CheckThatAllHeard();
            _check._wardsToHear.Clear();
            _check._toHear.Clear();
            _check.ExpectToHear(request.To, "target");
            _check.ExpectToHear(request.From, "source");
            _check.ExpectToHear(_check._world.Entity, "place");
            events.Tell(outcome);
        }
    }

    private sealed class Wild(RuleModelCheck check) : Rule<WildParameters, WildState>,
        IReactTo<Attached>, IReactTo<Ended>, IReactTo<StartedRuleEnded>, IReactTo<FellAsleep>, IReactTo<Awoke>, IReactToTimer<WildTimer>,
        IReactTo<Given>, IReactInRole<Given, AsSource>, IReactInRole<Given, AsPlace>
    {
        private readonly RuleModelCheck _check = check;

        protected internal override float GetDuration(WildParameters parameters) =>
            parameters.Ticks == 0 ? float.PositiveInfinity : parameters.Ticks / (float)TicksPerSecond;

        protected internal override Lifetime? GetLifetime(WildParameters parameters) => parameters.Lives;

        protected internal override SleepReasons GetStaysAwakeWhile(WildParameters parameters) => parameters.StaysAwakeWhile;

        protected internal override bool DurationCountsWhileAsleep(WildParameters parameters) => parameters.Counts;

        protected internal override bool SleepsWhileHeld(WildParameters parameters) => parameters.SleepsWhileHeld;

        public void React(RuleContext rule, in Attached happened)
        {
            Assert.AreEqual(default, State(rule));
            _check.Attached(rule, isWild: true, Parameters(rule));
            ModelUse use = _check._uses[rule.Id];
            for (int i = 0; i < Parameters(rule).Actions % 3; i++)
            {
                ChangeTimer(rule, use);
            }
            if (Parameters(rule).Actions > 6)
            {
                _check.Act(rule, use);
            }
        }

        public void React(RuleContext rule, in Ended happened)
        {
            _check.Ended(rule, happened.Reason);
            if (rule.Random.Next(5) == 0)
            {
                _check.Fail();
                rule.StartTimer(WildTimer.Slow, 1);
            }
        }

        public void React(RuleContext rule, in StartedRuleEnded happened) => _check.HeardOfEnd(rule, happened);

        public void React(RuleContext rule, in FellAsleep happened) => _check.FellAsleep(rule, happened.Reasons);

        public void React(RuleContext rule, in Awoke happened) => _check.Awoke(rule, happened.Reasons);

        public void React(RuleContext rule, in Given happened) => _check.Heard(rule, "target");

        public void ReactInRole(RuleContext rule, in Given happened, AsSource role) => _check.Heard(rule, "source");

        public void ReactInRole(RuleContext rule, in Given happened, AsPlace role) => _check.Heard(rule, "place");

        public void ReactToTimer(RuleContext rule, WildTimer timer, int times)
        {
            _check.TimerDue(rule, timer, times);
            ModelUse use = _check._uses[rule.Id];
            _check.Told.Add($"state {State(rule).Calls}");
            SetState(rule, new WildState(State(rule).Calls + times));
            if (use.SleptAt is null)
            {
                ChangeTimer(rule, use);
            }
            _check.Act(rule, use);
            _check.Act(rule, use);
        }
    }

    private sealed class Doer(RuleModelCheck check) : Rule<DoerParameters>, IAction, IReactTo<Attached>, IReactTo<Ended>
    {
        private readonly RuleModelCheck _check = check;

        protected internal override StackId? GetStack(DoerParameters parameters) => new StackId("doing") { IsLine = true };

        protected internal override float GetDuration(DoerParameters parameters) => parameters.Ticks / (float)TicksPerSecond;

        public bool EndsFor(PresentRule action, in Attach order) =>
            !((DoerParameters)action.Parameters).GoesOnFor((StackerParameters)order.Parameters);

        public void React(RuleContext rule, in Attached happened) => _check.Attached(rule, isWild: false, doer: Parameters(rule));

        public void React(RuleContext rule, in Ended happened) => _check.Ended(rule, happened.Reason);
    }

    private sealed class Walker(RuleModelCheck check) : Rule<WalkerParameters>,
        IReactTo<Attached>, IReactTo<Ended>, IReactTo<StartedRuleEnded>, IReactTo<FellAsleep>, IReactTo<Awoke>, IRunEachStep
    {
        private readonly RuleModelCheck _check = check;

        public StepPhase Phase => StepPhase.Movement;

        public void React(RuleContext rule, in Attached happened) => _check.Attached(rule, isWild: false);

        public void React(RuleContext rule, in Ended happened) => _check.Ended(rule, happened.Reason);

        public void React(RuleContext rule, in StartedRuleEnded happened) => _check.HeardOfEnd(rule, happened);

        public void React(RuleContext rule, in FellAsleep happened) => _check.FellAsleep(rule, happened.Reasons);

        public void React(RuleContext rule, in Awoke happened) => _check.Awoke(rule, happened.Reasons);

        public void Run(RuleContext rule)
        {
            Assert.IsFalse(_check._isPaused, "A rule had its turn while the world stood still.");
            ModelUse use = _check.Called(rule, "run");
            if (rule.Random.Next(20) == 0)
            {
                _check.Act(rule, use);
            }
        }
    }

    private sealed class Claimer(RuleModelCheck check) : Rule<ClaimerParameters>,
        IReactTo<Attached>, IReactTo<Ended>, IReactTo<StartedRuleEnded>, IReactTo<FellAsleep>, IReactTo<Awoke>, IReactTo<ClaimLost>,
        IReactTo<ConditionBegan>, IReactTo<ConditionEnded>, IReactToWatched<ClaimReleased>, IRefuse<Claiming>, IRunEachStep
    {
        private readonly RuleModelCheck _check = check;

        public StepPhase Phase => StepPhase.Movement;

        protected internal override SleepReasons GetStaysAwakeWhile(ClaimerParameters parameters) => parameters.StaysAwakeWhile;

        protected internal override bool SleepsWhileHeld(ClaimerParameters parameters) => parameters.SleepsWhileHeld;

        protected internal override IEnumerable<Claim> GetClaims(ClaimerParameters parameters, EntityId owner)
        {
            if (parameters.HoldsOwner && _check._uses.Count > 0 && owner != _check._world.Entity)
            {
                yield return _check._hold.On(owner);
            }
            if (parameters.ClaimsBody)
            {
                yield return _check._body.On(owner, 1);
            }
        }

        public void React(RuleContext rule, in Attached happened)
        {
            _check.Attached(rule, isWild: false, claimer: Parameters(rule));
            foreach (ClaimKind kind in new ClaimKind[] { _check._hold, _check._body })
            {
                EntityId id = rule.Id;
                if (rule.World.GetClaims(rule.Owner, kind).ToArray().Any(held => held.Rule == id)
                    || (kind == _check._body && Parameters(rule).ClaimsBody))
                {
                    _check._claims[(id, kind, rule.Owner)] = (kind == _check._body ? 1 : 0, 0);
                }
            }
        }

        public void React(RuleContext rule, in Ended happened) => _check.Ended(rule, happened.Reason);

        public void React(RuleContext rule, in StartedRuleEnded happened) => _check.HeardOfEnd(rule, happened);

        public void React(RuleContext rule, in FellAsleep happened) => _check.FellAsleep(rule, happened.Reasons);

        public void React(RuleContext rule, in Awoke happened) => _check.Awoke(rule, happened.Reasons);

        public void React(RuleContext rule, in ClaimLost happened) => _check.Lost(rule, happened);

        public void React(RuleContext rule, in ConditionBegan happened)
        {
            _check.Called(rule, $"began {happened.Kind}");
            Assert.IsTrue(rule.World.Has(rule.Owner, happened.Kind));
        }

        public void React(RuleContext rule, in ConditionEnded happened)
        {
            _check.Called(rule, $"over {happened.Kind}");
            Assert.IsFalse(rule.World.Has(rule.Owner, happened.Kind));
        }

        public void ReactToWatched(RuleContext rule, EntityId watched, in ClaimReleased happened)
        {
            _check.Called(rule, $"saw {happened.Kind} of {happened.Rule.Serial} released");
            Assert.Contains((rule.Id, watched), _check._watches, "A rule heard what it does not watch.");
            if (rule.Random.Next(2) == 0)
            {
                _check.AskForClaims(rule);
            }
        }

        public Refusal? Refuse(RuleAnswer rule, in Claiming request, Role role) =>
            Parameters(rule).IsImmune && role.IsTarget && request.Claim.Kind == _check._hold ? new Refusal("immune") : null;

        public void Run(RuleContext rule)
        {
            _check.Called(rule, "run");
            EntityId some = _check._known[^(rule.Random.Next(Math.Min(_check._known.Count, 15)) + 1)];
            (EntityId, EntityId) watch = (rule.Id, some);
            switch (rule.Random.Next(8))
            {
                case 0 or 1:
                    _check.AskForClaims(rule);
                    break;
                case 2:
                    EntityId id = rule.Id;
                    foreach ((EntityId holder, ClaimKind kind, EntityId target) in _check._claims.Keys.Where(claim => claim.Rule == id).Take(1))
                    {
                        rule.Release(kind, target);
                        _check._claims.Remove((holder, kind, target));
                    }
                    break;
                case 3 when rule.Watch(some):
                    if (!_check._watches.Contains(watch))
                    {
                        _check._watches.Add(watch);
                    }
                    break;
                case 4:
                    // A watch is gone with what it watched.
                    Assert.AreEqual(_check._watches.Remove(watch) && _check._world.Store.Exists(some), rule.StopWatching(some));
                    break;
            }
        }
    }

    private sealed class Stacker(RuleModelCheck check) : Rule<StackerParameters, WildState>,
        IReactTo<Attached>, IReactTo<Ended>, IReactTo<FellAsleep>, IReactTo<Awoke>, IReactTo<Renewed>, IReactTo<ClaimLost>,
        IReactToTimer<WildTimer>, IContribute<FullLife>
    {
        private readonly RuleModelCheck _check = check;

        protected internal override float GetDuration(StackerParameters parameters) =>
            parameters.Ticks == 0 ? float.PositiveInfinity : parameters.Ticks / (float)TicksPerSecond;

        protected internal override Lifetime? GetLifetime(StackerParameters parameters) => parameters.Lives;

        protected internal override SleepReasons GetStaysAwakeWhile(StackerParameters parameters) => parameters.StaysAwakeWhile;

        protected internal override bool DurationCountsWhileAsleep(StackerParameters parameters) => parameters.Counts;

        protected internal override bool SleepsWhileHeld(StackerParameters parameters) => parameters.SleepsWhileHeld;

        protected internal override StackId? GetStack(StackerParameters parameters) => parameters.Stack;

        protected internal override IEnumerable<ClaimKind> GetStoppedBy(StackerParameters parameters) =>
            parameters.IsStoppedByBody ? [_check._body] : [];

        protected internal override Refusal? Check(StackerParameters parameters, EntityId owner, WorldView world) =>
            parameters.Shape % 13 == 0 && world.Tick % 2 == 0 ? new Refusal("not now") : null;

        protected internal override double? GetStrength(StackerParameters parameters, in WildState state) => parameters.Strength - state.Calls;

        protected internal override IEnumerable<Claim> GetClaims(StackerParameters parameters, EntityId owner)
        {
            if (parameters.HoldsOwner && owner != _check._world.Entity)
            {
                yield return _check._hold.On(owner);
            }
            if (parameters.ClaimsBody)
            {
                yield return _check._body.On(owner, 1);
            }
            if (parameters.TakesRoom)
            {
                yield return _check._room.On(owner, 4);
            }
        }

        protected internal override StackAnswer Meet(PresentRule present, in ArrivingRule<StackerParameters> arriving)
        {
            Assert.IsTrue(present.TryGetState(out WildState state));
            _check._met.Add((arriving.Parameters, present.Id));
            return arriving.Parameters.AnswerTo((StackerParameters)present.Parameters) switch
            {
                0 => StackAnswer.KeepPresent(new Refusal("there is one")),
                1 => StackAnswer.Renew(Math.Max(0.1f, arriving.Duration)) with { State = new WildState(state.Calls + 1), TakesSource = true },
                2 => StackAnswer.Replace,
                3 => StackAnswer.ReplaceWith(arriving.Parameters with { Ticks = Math.Min(40, arriving.Parameters.Ticks + 2) }),
                _ => StackAnswer.KeepBoth,
            };
        }

        public void React(RuleContext rule, in Attached happened)
        {
            _check.Tell(rule, "attached");
            Assert.IsTrue(_check._stackers.TryAdd(rule.Id, true), "A stacker was told twice that it is attached.");
            _check._known.Add(rule.Id);
            rule.StartTimer(WildTimer.Slow, 0.3f, repeat: true, countsWhileAsleep: Parameters(rule).HasCountingTimer);
            _check._beats[rule.Id] = new ModelBeats { Start = rule.Tick, Stopped = _check.Stopped };
        }

        public void React(RuleContext rule, in Ended happened)
        {
            _check.Tell(rule, $"ended {happened.Reason}");
            Assert.IsTrue(_check._stackers.Remove(rule.Id), "A stacker ended twice, or never knew that it was there.");
            if (happened.Reason == EndReason.Finished && Parameters(rule).Counts && Parameters(rule).HasCountingTimer)
            {
                _check._finished.Add((_check._beats[rule.Id], _check._world.Store.Get(rule.Id, _check._schema.Duration).EndTick));
            }
            _check._beats.Remove(rule.Id);
        }

        public void React(RuleContext rule, in FellAsleep happened)
        {
            Called(rule, $"asleep {happened.Reasons}");
            Assert.AreNotEqual(SleepReasons.None, happened.Reasons);
            _check._stackers[rule.Id] = false;
            _check._beats[rule.Id].HasWaited |= happened.Reasons.HasFlag(SleepReasons.NotStrongest);
        }

        public void React(RuleContext rule, in Awoke happened)
        {
            _check.Tell(rule, $"awake {happened.Reasons}");
            Assert.IsFalse(_check._stackers[rule.Id], "A stacker woke that did not sleep.");
            _check._stackers[rule.Id] = true;
        }

        public void React(RuleContext rule, in Renewed happened) => Called(rule, $"renewed x{State(rule).Calls}");

        public void React(RuleContext rule, in ClaimLost happened) => Called(rule, $"lost {happened.Kind} {happened.Reason}");

        public void ReactToTimer(RuleContext rule, WildTimer timer, int times)
        {
            _check.Tell(rule, $"beat x{times}");
            _check._beats[rule.Id].Told += times;
            if (rule.Random.Next(6) == 0 && _check._stackers.Count < LargestPopulation)
            {
                EntityId some = _check._known[^(rule.Random.Next(Math.Min(_check._known.Count, 40)) + 1)];
                some = _check.IsRule(some) ? rule.Owner : some;
                StackerParameters parameters = new(rule.Random.Next(1000), rule.Random.Next(30));
                EntityId use = default;
                Placing placing = parameters.PlaceIn(rule.Random.Next(4));
                Request<AttachOutcome> request = rule.Attach(new Attach(some, parameters) { Placing = placing }, out use);
                _check._startedBy.Add(use, rule.Id);
                request.Then((r, outcome) =>
                {
                    if (parameters.Stack.IsLine && placing is Placing.Replace or Placing.InFront && outcome.Kind != AttachOutcomeKind.Renewed)
                    {
                        _check.AssertThatOthersWereInterrupted(some, parameters);
                    }
                    _check.Tell(r, $"{outcome.Kind}");
                    Assert.AreEqual(outcome.Kind == AttachOutcomeKind.Renewed, outcome.Use != use);
                    Assert.IsTrue(
                        outcome.Kind != AttachOutcomeKind.Renewed || parameters.Stack.IsLine
                            || _check._met.TrueForAll(met => !ReferenceEquals(met.Arriving, parameters) || _check._world.Exists(met.Present)),
                        "One was replaced although another was renewed.");
                    Assert.IsTrue(r.Exists(outcome.Use));
                }).IfRefused((r, refusal) =>
                {
                    _check.Tell(r, "not attached");
                    Assert.IsFalse(r.Exists(use));
                });
            }
        }

        public void Contribute(RuleAnswer rule, in FullLife question, Role role, Contributions contributions)
        {
            if (role.IsTarget)
            {
                contributions.Add(StackerParameters.LifeOf(Parameters(rule).Strength - State(rule).Calls));
            }
        }

        private void Called(RuleContext rule, string what)
        {
            _check.Tell(rule, what);
            Assert.IsTrue(
                _check._stackers.GetValueOrDefault(rule.Id),
                $"A stacker was called while it slept, or before or after its life: {string.Join("; ", _check.Told.TakeLast(25))}");
        }
    }

    private sealed class ModelBeats
    {
        public long Start { get; init; }

        public int Stopped { get; init; }

        public int Told { get; set; }

        public bool HasWaited { get; set; }
    }

    private sealed class RoomForTen : ClaimFit<int>
    {
        protected internal override Refusal? Check(
            EntityId target, ReadOnlySpan<int> present, in int wanted, WorldView world)
        {
            int sum = wanted;
            foreach (int value in present)
            {
                sum += value;
            }
            return sum > 10 ? new Refusal("no room") : null;
        }
    }

    private sealed class Ward(RuleModelCheck check) : Rule<WardParameters, WildState>,
        IReactTo<Attached>, IReactTo<Ended>, IReactTo<StartedRuleEnded>, IReactTo<FellAsleep>, IReactTo<Awoke>,
        IReplace<Given>, IReactTo<OutcomeReplaced<Given>>, IRefuse<Gift>
    {
        private readonly RuleModelCheck _check = check;

        public ReplaceStage Stage => ReplaceStage.Absorb;

        public void React(RuleContext rule, in Attached happened)
        {
            _check.Attached(rule, isWild: false);
            _check._uses[rule.Id].Charges = Parameters(rule).Charges;
        }

        public void React(RuleContext rule, in Ended happened) => _check.Ended(rule, happened.Reason);

        public void React(RuleContext rule, in StartedRuleEnded happened) => _check.HeardOfEnd(rule, happened);

        public void React(RuleContext rule, in FellAsleep happened) => _check.FellAsleep(rule, happened.Reasons);

        public void React(RuleContext rule, in Awoke happened) => _check.Awoke(rule, happened.Reasons);

        public Refusal? Refuse(RuleAnswer rule, in Gift request, Role role) =>
            role.IsSource && request.Amount == 13 ? new Refusal("unlucky") : null;

        public Given Replace(RuleAnswer rule, in Given outcome, Role role)
        {
            if (outcome.Amount == 0)
            {
                return outcome;
            }
            _check._warding.Add(rule.Id);
            SetStateIfApplied(rule, new WildState(State(rule).Calls + 1));
            if (State(rule).Calls == Parameters(rule).Charges)
            {
                rule.EndIfApplied();
            }
            return new Given(outcome.Amount - 1);
        }

        public void React(RuleContext rule, in OutcomeReplaced<Given> happened)
        {
            ModelUse use = _check.Called(rule, $"took {happened.Before.Amount - happened.After.Amount}");
            while (_check._wardsToHear.Dequeue() is var ward && ward != rule.Id)
            {
                Assert.IsTrue(_check._uses[ward].IsEnding, "The wards were told in the wrong order.");
            }
            Assert.AreEqual(Parameters(rule).Charges - use.Charges, State(rule).Calls);
        }
    }

    private sealed class HundredLife : Value<FullLife>
    {
        protected internal override void Describe(in FullLife question, QuestionScope scope) => scope.AddTarget(question.Of);

        protected internal override double GetBase(in FullLife question, WorldView world) => 100;
    }
}
