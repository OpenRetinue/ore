// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text.Json;
using System.Text.Json.Serialization;
using Ore.Content;
using Ore.Simulation.Actors;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Tests.Rules;

[TestClass]
public sealed partial class StackTests
{
    private enum SpellTimer
    {
        Pulse,
    }

    // What a spell does about one that is there.
    private enum Landing
    {
        Both,
        Keep,
        Renew,
        TakeOver,
        TakeOverAll,
        Replace,
        RenewStrong,
        ReplaceFree,
        Join,
        Widen,
        UntilDeath,
        OtherStack,
        WrongState,
    }

    private sealed record Spell(string Name, float For = float.PositiveInfinity) : RuleParameters
    {
        public string? Stack { get; init; } = "spell";

        public bool IsPerSource { get; init; }

        public Landing Lands { get; init; }

        public double Amount { get; init; }

        public double? Strength { get; init; }

        public float Every { get; init; }

        // What this one attaches to its owner at its first beat, to end with it.
        public Spell? Next { get; init; }

        public bool Counts { get; init; }

        public bool SleepsWhileHeld { get; init; }

        public bool Stuns { get; init; }

        public int Body { get; init; } = -1;

        public int Width { get; init; }

        // As its width, and also while its owner is held.
        public int Kept { get; init; }

        public bool ResistsStuns { get; init; }

        public Lifetime? Lives { get; init; }

        public bool Starts { get; init; }

        [JsonIgnore]
        public Action<RuleContext>? Attached { get; init; }
    }

    private readonly record struct Count(int Times);

    [JsonSerializable(typeof(Count))]
    [JsonSerializable(typeof(int))]
    private sealed partial class SpellForms : JsonSerializerContext;

    private sealed class SpellRule(List<string> told, Func<StackTests> test) : Rule<Spell, Count>,
        IReactTo<Attached>, IReactTo<Ended>, IReactTo<Renewed>, IReactTo<FellAsleep>, IReactTo<Awoke>, IReactTo<LifeChanged>,
        IReactTo<ConditionBegan>, IReactTo<ConditionEnded>, IReactTo<ClaimLost>, IReactToTimer<SpellTimer>,
        IContribute<FullLife>, IRefuse<Claiming>
    {
        private readonly List<string> _told = told;
        private readonly Func<StackTests> _test = test;

        protected internal override float GetDuration(Spell parameters) => parameters.For;

        protected internal override Lifetime? GetLifetime(Spell parameters) => parameters.Lives;

        protected internal override bool DurationCountsWhileAsleep(Spell parameters) => parameters.Counts;

        protected internal override bool SleepsWhileHeld(Spell parameters) => parameters.SleepsWhileHeld;

        protected internal override StackId? GetStack(Spell parameters) =>
            parameters.Stack is { } name ? new StackId(name, parameters.IsPerSource) : null;

        // Each time that it was renewed makes it weaker.
        protected internal override double? GetStrength(Spell parameters, in Count state) => parameters.Strength - (100 * state.Times);

        protected internal override IEnumerable<Claim> GetClaims(Spell parameters, EntityId owner)
        {
            StackTests test = _test();
            if (parameters.Stuns)
            {
                yield return test._stunned.On(owner);
            }
            if (parameters.Body >= 0)
            {
                yield return test._body.On(owner, parameters.Body);
            }
            if (parameters.Width > 0)
            {
                yield return test._room.On(owner, parameters.Width);
            }
            if (parameters.Kept > 0)
            {
                yield return test._kept.On(owner, parameters.Kept);
            }
        }

        protected internal override StackAnswer Meet(PresentRule present, in ArrivingRule<Spell> arriving)
        {
            Spell before = (Spell)present.Parameters;
            Spell after = arriving.Parameters;
            present.TryGetState(out Count count);
            double larger = Math.Max(before.Amount, after.Amount);
            return after.Lands switch
            {
                Landing.Keep => StackAnswer.KeepPresent(new Refusal("it is there already")),
                Landing.Renew => StackAnswer.Renew(arriving.Duration) with { State = new Count(count.Times + 1) },
                Landing.TakeOver => StackAnswer.Renew(arriving.Duration) with { TakesSource = true },
                Landing.TakeOverAll => StackAnswer.Renew(arriving.Duration) with { TakesSource = true, ReachesStarted = true },
                Landing.Replace => StackAnswer.Replace,
                Landing.RenewStrong => before.Strength is null ? StackAnswer.Replace : StackAnswer.Renew(arriving.Duration),
                Landing.ReplaceFree when before.Strength is null => StackAnswer.Replace,
                Landing.Join => StackAnswer.ReplaceWith(after with
                {
                    Amount = larger,
                    For = (float)(((before.Amount * present.TimeLeft) + (after.Amount * arriving.Duration)) / larger),
                }),
                Landing.Widen => StackAnswer.ReplaceWith(after with { Width = before.Width + after.Width }),
                Landing.UntilDeath => StackAnswer.ReplaceWith(after with { Lives = Lifetime.UntilDeath }),
                Landing.OtherStack => StackAnswer.ReplaceWith(after with { Stack = "other" }),
                Landing.WrongState => StackAnswer.Renew(1) with { State = 1 },
                _ => StackAnswer.KeepBoth,
            };
        }

        public void React(RuleContext rule, in Attached happened)
        {
            Tell(rule, "attached");
            Parameters(rule).Attached?.Invoke(rule);
            if (Parameters(rule).Starts)
            {
                _test()._started = rule.Create(new NewEntity(), Lasts.WhileAwake);
            }
            if (Parameters(rule).Every > 0)
            {
                rule.StartTimer(SpellTimer.Pulse, Parameters(rule).Every, repeat: true, countsWhileAsleep: Parameters(rule).Counts);
            }
        }

        public void React(RuleContext rule, in Ended happened) => Tell(rule, $"ended {happened.Reason}");

        public void React(RuleContext rule, in Renewed happened) => Tell(rule, $"renewed x{State(rule).Times}");

        public void React(RuleContext rule, in FellAsleep happened) => Tell(rule, $"asleep {happened.Reasons}");

        public void React(RuleContext rule, in Awoke happened) => Tell(rule, "awake");

        public void React(RuleContext rule, in LifeChanged happened) => Tell(rule, $"life {happened.Before} to {happened.After}");

        public void React(RuleContext rule, in ConditionBegan happened) => Tell(rule, $"{happened.Kind} began");

        public void React(RuleContext rule, in ConditionEnded happened) => Tell(rule, $"{happened.Kind} ended");

        public void React(RuleContext rule, in ClaimLost happened) => Tell(rule, $"lost {happened.Kind}");

        public void ReactToTimer(RuleContext rule, SpellTimer timer, int times)
        {
            Tell(rule, $"pulse x{times}");
            if (Parameters(rule).Next is { } next)
            {
                rule.Attach(rule.Owner, next, Lasts.WithRule);
            }
        }

        public void Contribute(RuleAnswer rule, in FullLife question, Role role, Contributions contributions)
        {
            if (Parameters(rule).Amount != 0)
            {
                contributions.Add(Parameters(rule).Amount);
            }
        }

        public Refusal? Refuse(RuleAnswer rule, in Claiming request, Role role) =>
            Parameters(rule).ResistsStuns && request.Claim.Kind == _test()._stunned ? new Refusal("it is immune") : null;

        private void Tell(RuleContext rule, string what) => _told.Add($"{rule.Tick} {Parameters(rule).Name} {what}");
    }

    private sealed class LifeValue : Value<FullLife>
    {
        protected internal override void Describe(in FullLife question, QuestionScope scope) => scope.AddTarget(question.Of);

        protected internal override double GetBase(in FullLife question, WorldView world) => 100;
    }

    private sealed class RoomForTen : ClaimFit<int>
    {
        protected internal override Refusal? Check(EntityId target, ReadOnlySpan<int> present, in int wanted, WorldView world)
        {
            int sum = wanted;
            foreach (int width in present)
            {
                sum += width;
            }
            return sum > 10 ? new Refusal("no room") : null;
        }
    }

    private readonly List<string> _told = [];
    private readonly ConditionKind _stunned;
    private readonly ConditionKind _body;
    private readonly ClaimKind<int> _room;
    private readonly ClaimKind<int> _kept;
    private readonly Life _life;
    private readonly RuleSchema _schema;
    private readonly EntityId _actor;
    private World _world;
    private EntityId _started;

    public StackTests()
    {
        RuleSchemaBuilder rules = new();
        rules.AddRule("spell", 1, new SpellRule(_told, () => this), SpellForms.Default.Count);
        _stunned = rules.AddClaim("stunned", new ClaimOptions { HoldsTarget = true });
        _body = rules.AddClaim("body", new ClaimOptions { IsExclusive = true });
        _room = rules.AddClaim("room", 1, SpellForms.Default.Int32, fit: new RoomForTen());
        _kept = rules.AddClaim("kept", 1, SpellForms.Default.Int32, new ClaimOptions { StaysWhileHeld = true }, new RoomForTen());
        _life = rules.AddLife(new LifeValue());
        _schema = rules.Build(new ContentReader());
        _world = new World(_schema, ticksPerSecond: 10, seed: 1);
        _actor = _world.Create(new NewEntity { States = [_life.WithFull()] });
        Pause();
    }

    private double FullLifeNow => _world.View.GetMaximum(_actor, _life);

    private void Pause()
    {
        _world.StepPaused();
        Assert.IsEmpty(_world.Errors);
    }

    private void Step(int ticks)
    {
        for (int tick = 0; tick < ticks; tick++)
        {
            _world.Step();
            Assert.IsEmpty(_world.Errors);
        }
    }

    private EntityId Attach(Spell spell, EntityId source = default)
    {
        EntityId use = _world.Attach(new Attach(_actor, spell) { Source = source });
        Pause();
        return use;
    }

    private void End(EntityId use)
    {
        _world.End(use);
        Pause();
    }

    private void Kill()
    {
        _world.Request(_life.Kill, new Kill(_actor));
        Pause();
    }

    private void Revive()
    {
        _world.Request(_life.Revive, new Revive(_actor, 1000));
        Pause();
    }

    private void SaveAndLoad()
    {
        StateSnapshot save = _world.CreateSnapshot();
        _world.CopyTo(save);
        using MemoryStream json = new();
        using (Utf8JsonWriter writer = new(json))
        {
            save.Write(writer);
        }
        _world = World.Load(_schema, json.ToArray());
    }

    private void AssertTold(params string[] expected)
    {
        Assert.AreSequenceEqual(expected, _told);
        _told.Clear();
    }

    [TestMethod]
    public void JoinedSpellsAreOneWithTheTimeOfAll()
    {
        Attach(new Spell("first", 2) { Amount = 10, Lands = Landing.Join });
        _world.Request(_life.Heal, new Heal(_actor, 1000));
        Pause();
        _told.Clear();
        Attach(new Spell("second", 2) { Amount = 20, Lands = Landing.Join });
        Attach(new Spell("third", 2) { Amount = 40, Lands = Landing.Join });
        Assert.AreEqual(140, FullLifeNow);
        AssertTold("0 first ended Replaced", "0 second attached", "0 second ended Replaced", "0 third attached");
        Step(35);
        AssertTold("35 third ended Finished");
        Assert.AreEqual(100, FullLifeNow);
    }

    [TestMethod]
    [DataRow(-10, 90)]
    [DataRow(10, 110)]
    public void ReplacingChangesAnAmountOnce(double amount, double life)
    {
        Attach(new Spell("first") { Amount = amount });
        _world.Request(_life.Heal, new Heal(_actor, 1000));
        Pause();
        _told.Clear();
        Attach(new Spell("second") { Amount = amount, Lands = Landing.Replace });
        Assert.AreEqual(life, _world.View.Get(_actor, _life));
        AssertTold("0 first ended Replaced", "0 second attached");
    }

    [TestMethod]
    public void RenewedSpellKeepsItsRhythmAndGetsTheNewSource()
    {
        EntityId caster = _world.Create(new NewEntity { States = [_life.WithFull()] });
        EntityId other = _world.Create(new NewEntity { States = [_life.WithFull()] });
        Pause();
        EntityId use = _world.Attach(
            new Attach(_actor, new Spell("poison", 2) { Every = 1 }) { Source = caster, BoundTo = [caster] });
        Step(9);
        EntityId second = Attach(new Spell("poison", 2) { Lands = Landing.TakeOver }, other);
        Assert.IsFalse(_world.Exists(second));
        Assert.AreEqual(other, _world.View.GetSource(use));
        _world.Remove(caster);
        Step(9);
        Attach(new Spell("poison", 2) { Lands = Landing.TakeOver });
        Assert.AreEqual(other, _world.View.GetSource(use));
        Step(4);
        _world.Remove(other);
        Pause();
        AssertTold(
            "1 poison attached", "9 poison renewed x0", "11 poison pulse x1", "18 poison renewed x0", "21 poison pulse x1", "22 poison ended BondEnded");
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void ARenewalReachesWhatTheSpellHasGivenItsOwnerIfItSaysSo(bool reaches)
    {
        (EntityId caster, EntityId other) = (_world.Create(new NewEntity()), _world.Create(new NewEntity()));
        EntityId given = default;
        Attach(new Spell("spell", 2) { Attached = rule => given = rule.Attach(rule.Owner, new Spell("given") { Stack = null, Every = 1 }, Lasts.WithRule) }, caster);
        Step(9);
        Attach(new Spell("spell", 2) { Lands = reaches ? Landing.TakeOverAll : Landing.TakeOver }, other);
        Assert.AreEqual(reaches ? other : caster, _world.View.GetSource(given));
        Step(2);
        AssertTold(["0 spell attached", "0 given attached", "9 spell renewed x0", .. reaches ? ["9 given renewed x0"] : Array.Empty<string>(), "10 given pulse x1"]);
    }

    [TestMethod]
    public void WhatEndsWithASpellPulsesOnTheLastTickAsTheSpellItselfDoes()
    {
        Spell given = new("given")
        {
            Stack = null,
            Every = 0.5f,
            Attached = static rule => rule.Attach(rule.Owner, new Spell("inner") { Stack = null, Every = 1 }, Lasts.WithRule),
        };
        Attach(new Spell("spell", 1) { Attached = rule => rule.Attach(rule.Owner, given, Lasts.WithRule) });
        Step(12);
        AssertTold(
            "0 spell attached", "0 given attached", "0 inner attached", "5 given pulse x1", "10 given pulse x1", "10 inner pulse x1",
            "10 spell ended Finished", "10 given ended Cancelled", "10 inner ended Cancelled");
    }

    [TestMethod]
    public void NothingIsRenewedByADeadOneThatItWouldBeBoundTo()
    {
        EntityId caster = _world.Create(new NewEntity { States = [_life.WithFull()] });
        EntityId dead = _world.Create(new NewEntity { States = [_life.WithFull()] });
        EntityId use = _world.Attach(new Attach(_actor, new Spell("poison", 2)) { Source = caster, BoundTo = [caster] });
        _world.Request(_life.Kill, new Kill(dead));
        Pause();
        Attach(new Spell("poison", 5) { Lands = Landing.TakeOver }, dead);
        Assert.AreEqual(2, _world.View.GetTimeLeft(use));
    }

    [TestMethod]
    public void CheckAnswersAsAttachingDoes()
    {
        Spell keep = new("second") { Lands = Landing.Keep };
        Assert.IsNull(_world.Check(new Attach(_actor, keep)));
        Attach(keep with { Name = "first" });
        Assert.AreEqual("it is there already", _world.Check(new Attach(_actor, keep))?.Reason);
        Assert.IsFalse(_world.Exists(Attach(keep)));
        Assert.IsTrue(_world.Exists(Attach(keep with { Stack = null })));
    }

    [TestMethod]
    public void EachSourceHasItsOwnStackIfTheRuleSaysSo()
    {
        EntityId caster = _world.Create(new NewEntity());
        Pause();
        Spell spell = new("spell") { IsPerSource = true, Lands = Landing.Keep };
        Assert.IsTrue(_world.Exists(Attach(spell)));
        Assert.IsTrue(_world.Exists(Attach(spell, caster)));
        Assert.IsFalse(_world.Exists(Attach(spell, caster)));
        Assert.IsFalse(_world.Exists(Attach(spell)));
        Assert.IsTrue(_world.Exists(Attach(spell with { IsPerSource = false })));
    }

    [TestMethod]
    public void ClaimsOfTheReplacedMakeRoomForTheNext()
    {
        EntityId watcher = Attach(new Spell("watcher") { Stack = null });
        Attach(new Spell("first") { Body = 0, Width = 8, Stuns = true });
        _told.Clear();
        EntityId second = Attach(new Spell("second") { Body = 0, Width = 8, Stuns = true, Lands = Landing.Replace });
        Assert.AreEqual(second, _world.View.GetClaims(_actor, _body)[0].Rule);
        Assert.AreEqual(1, _world.View.GetClaims(_actor, _room).Length);
        Assert.IsTrue(_world.Exists(watcher));
        AssertTold("0 first ended Replaced", "0 second attached");

        Assert.IsFalse(_world.Exists(Attach(new Spell("third") { Width = 11, Lands = Landing.Replace })));
        Assert.IsTrue(_world.Exists(second));
        AssertTold();
    }

    [TestMethod]
    public void ImmuneOneIsNotStunnedLongerByRenewing()
    {
        EntityId stun = Attach(new Spell("stun", 2) { Stuns = true, Lands = Landing.Renew });
        Attach(new Spell("immunity") { Stack = null, ResistsStuns = true });
        Step(10);
        _told.Clear();
        Attach(new Spell("stun", 5) { Stuns = true, Lands = Landing.Renew });
        Assert.AreEqual(1f, _world.View.GetTimeLeft(stun), 0.01f);
        AssertTold();
    }

    [TestMethod]
    [DataRow(Landing.OtherStack)]
    [DataRow(Landing.WrongState)]
    public void AnswerThatDoesNotFitAttachesNothing(object landing)
    {
        EntityId first = Attach(new Spell("first"));
        EntityId second = _world.Attach(_actor, new Spell("second") { Lands = (Landing)landing });
        _world.StepPaused();
        Assert.HasCount(1, _world.Errors);
        Assert.IsTrue(_world.Exists(first));
        Assert.IsFalse(_world.Exists(second));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => StackAnswer.Renew(float.NaN));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => StackAnswer.Renew(0));
    }

    [TestMethod]
    public void OnlyTheStrongestIsAwakeAndTheNextTakesOverWithoutAGap()
    {
        EntityId weak = Attach(new Spell("weak") { Amount = 10, Strength = 10, Stuns = true, Body = 0, Width = 6 });
        EntityId strong = Attach(new Spell("strong") { Amount = 20, Strength = 20, Stuns = true, Body = 0, Width = 6 });
        Attach(new Spell("equal") { Amount = 20, Strength = 20 });
        Attach(new Spell("beside") { Amount = 1 });
        Assert.AreEqual(121, FullLifeNow);
        _world.Request(_life.Heal, new Heal(_actor, 1000));
        Pause();
        AssertTold(
            "0 weak attached", "0 weak stunned began", "0 weak body began", "0 weak room began", "0 strong attached", "0 weak asleep NotStrongest",
            "0 beside attached", "0 strong life 100 to 121", "0 beside life 100 to 121");
        SaveAndLoad();
        End(_world.View.GetClaims(_actor, _body)[0].Rule);
        Assert.IsFalse(_world.Exists(strong));
        AssertTold(
            "0 strong ended Cancelled", "0 equal attached", "0 equal stunned ended", "0 beside stunned ended", "0 equal body ended",
            "0 beside body ended", "0 equal room ended", "0 beside room ended");
        Assert.IsFalse(_world.View.IsAwake(weak));
    }

    [TestMethod]
    public void ClaimThatAHeldOneKeepsCountsAgainstAStrongerOne()
    {
        _world.Attach(_actor, new Spell("weak") { Strength = 1, Kept = 7, SleepsWhileHeld = true });
        _world.Attach(_actor, new Spell("stun") { Stack = null, Stuns = true });
        _world.StepPaused();
        _world.Attach(_actor, new Spell("strong") { Strength = 2, Kept = 7 });
        _world.StepPaused();
        Assert.AreSequenceEqual([7], _world.View.GetClaimValues(_actor, _kept).ToArray());
    }

    [TestMethod]
    public void OneThatRenewsReplacesNothing()
    {
        Attach(new Spell("first"));
        Attach(new Spell("strong") { Strength = 1 });
        _told.Clear();
        Attach(new Spell("next") { Lands = Landing.RenewStrong });
        AssertTold("0 strong renewed x0");
    }

    [TestMethod]
    public void OneThatWakesSinceAStrongerOneIsHeldDoesNotTakeWhatThatKeeps()
    {
        _world.Attach(_actor, new Spell("strong") { Strength = 2, Kept = 7, SleepsWhileHeld = true });
        _world.Attach(_actor, new Spell("weak") { Strength = 1, Kept = 7 });
        _world.Attach(_actor, new Spell("stun") { Stack = null, Stuns = true });
        _told.Clear();
        _world.StepPaused();
        Assert.AreSequenceEqual([7], _world.View.GetClaimValues(_actor, _kept).ToArray());
        Assert.Contains("0 weak lost kept", _told);
    }

    [TestMethod]
    public void NextOneHoldsWhatTheStrongestHeld()
    {
        EntityId weak = Attach(new Spell("weak") { Amount = 10, Strength = 10, Stuns = true, Body = 0, Width = 6 });
        EntityId strong = Attach(new Spell("strong") { Amount = 20, Strength = 20, Stuns = true, Body = 0, Width = 6 });
        Attach(new Spell("beside") { Stack = null });
        _world.Request(_life.Heal, new Heal(_actor, 1000));
        Pause();
        _told.Clear();
        End(strong);
        Assert.IsTrue(_world.View.IsAwake(weak));
        Assert.AreEqual(weak, _world.View.GetClaims(_actor, _body)[0].Rule);
        Assert.AreEqual(1, _world.View.GetClaims(_actor, _room).Length);
        Assert.AreEqual(110, _world.View.Get(_actor, _life));
        AssertTold("0 strong ended Cancelled", "0 weak life 120 to 110", "0 beside life 120 to 110", "0 weak awake");
    }

    [TestMethod]
    [DataRow(false, 120)]
    [DataRow(true, 110)]
    public void TheDeadCountOnlyTheStrongestOnce(bool isRemoved, double expected)
    {
        Attach(new Spell("weak") { Amount = 10, Strength = 10, Lives = Lifetime.UntilRemoved });
        EntityId strong = Attach(new Spell("strong") { Amount = 20, Strength = 20, Lives = Lifetime.UntilRemoved });
        Kill();
        if (isRemoved)
        {
            End(strong);
        }
        Assert.AreEqual(expected, FullLifeNow);
        _told.Clear();
        Revive();
        Assert.AreEqual(expected, FullLifeNow);
        Assert.AreEqual(expected, _world.View.Get(_actor, _life));
        AssertTold(isRemoved ? "0 weak awake" : "0 strong awake");
    }

    [TestMethod]
    public void OneThatIsRenewedWeakerLetsTheNextTakeOver()
    {
        EntityId strong = Attach(new Spell("strong") { Amount = 20, Strength = 20 });
        EntityId weak = Attach(new Spell("weak") { Amount = 10, Strength = 10 });
        _told.Clear();
        Attach(new Spell("strong", 5) { Lands = Landing.Renew });
        Assert.IsFalse(_world.View.IsAwake(strong));
        Assert.IsTrue(_world.View.IsAwake(weak));
        Assert.AreEqual(110, FullLifeNow);
        AssertTold("0 strong renewed x1", "0 strong asleep NotStrongest", "0 weak attached");
    }

    [TestMethod]
    public void StrongestThatHoldsItsOwnerStaysAwakeItself()
    {
        Attach(new Spell("weak") { Strength = 10, Starts = true });
        Attach(new Spell("strong") { Strength = 20, Stuns = true, SleepsWhileHeld = true });
        AssertTold("0 weak attached", "0 strong attached", "0 strong stunned began", "0 weak asleep NotStrongest");
        Assert.IsFalse(_world.Exists(_started));
    }

    [TestMethod]
    public void NextOneIsAwakeWhileTheStrongestIsHeld()
    {
        Attach(new Spell("weak") { Strength = 10 });
        Attach(new Spell("strong") { Strength = 20, SleepsWhileHeld = true });
        _told.Clear();
        EntityId stun = Attach(new Spell("stun") { Stack = null, Stuns = true });
        AssertTold(
            "0 stun attached", "0 strong stunned began", "0 stun stunned began", "0 strong asleep OwnerHeld", "0 weak awake");
        End(stun);
        AssertTold("0 stun ended Cancelled", "0 weak stunned ended", "0 weak asleep NotStrongest", "0 strong awake");
    }

    [TestMethod]
    public void WeakerOneThatCountsOnEndsWhileItWaits()
    {
        Attach(new Spell("strong", 1) { Strength = 20 });
        EntityId weak = Attach(new Spell("weak", 0.5f) { Strength = 10, Counts = true });
        EntityId patient = Attach(new Spell("patient", 0.5f) { Strength = 5 });
        _told.Clear();
        Step(5);
        Assert.IsFalse(_world.Exists(weak));
        Assert.IsTrue(_world.Exists(patient));
        AssertTold();
        Step(10);
        AssertTold("10 strong ended Finished", "10 patient attached", "15 patient ended Finished");
    }

    [TestMethod]
    public void BeatsThatFallDueInTheWaitAreNeverTold()
    {
        Attach(new Spell("weak") { Strength = 10, Every = 0.2f, Counts = true });
        EntityId strong = Attach(new Spell("strong") { Strength = 20 });
        Step(5);
        _world.Leave(_actor);
        Step(2);
        _world.End(strong);
        Step(2);
        _world.Return(_actor);
        _told.Clear();
        Step(4);
        AssertTold("10 weak awake", "10 weak pulse x1", "12 weak pulse x1");
    }

    [TestMethod]
    public void BeatsOfTheWaitAreNeverToldThoughAHoldOutlastsIt()
    {
        Attach(new Spell("weak") { Strength = 10, Every = 0.2f, Counts = true, SleepsWhileHeld = true });
        EntityId strong = Attach(new Spell("strong") { Strength = 20 });
        EntityId stun = Attach(new Spell("stun") { Stack = null, Stuns = true });
        Step(3);
        End(strong);
        Step(2);
        _told.Clear();
        End(stun);
        Step(2);
        AssertTold("5 stun ended Cancelled", "5 weak awake", "6 weak pulse x1");
    }

    [TestMethod]
    public void OverdueBeatsOfEachOwnerFollowItsOwnWaking()
    {
        EntityId caster = _world.Create(new NewEntity { States = [_life.WithFull()] });
        EntityId other = _world.Create(new NewEntity { States = [_life.WithFull()] });
        Pause();
        _world.Attach(_actor, new Spell("weak 1") { Strength = 10, Every = 0.2f, Counts = true });
        _world.Attach(other, new Spell("weak 2") { Strength = 10, Every = 0.2f, Counts = true });
        Pause();
        Step(1);
        _told.Clear();
        _world.Attach(new Attach(_actor, new Spell("strong 1") { Strength = 20 }) { BoundTo = [caster] });
        _world.Attach(new Attach(other, new Spell("strong 2") { Strength = 20 }) { BoundTo = [caster] });
        _world.Remove(caster);
        Step(1);
        Assert.AreSequenceEqual(
            ["2 weak 1 awake", "2 weak 1 pulse x1", "2 weak 2 awake", "2 weak 2 pulse x1"], _told.TakeLast(4));
    }

    // The stronger one ends at once with the one that it replaces, in the very step in which a beat of the weaker one is due.
    [TestMethod]
    public void OneThatWasNeverMadeToWaitHearsEveryBeat()
    {
        Attach(new Spell("weak") { Strength = 10, Every = 0.2f, Counts = true });
        EntityId free = _world.Attach(_actor, new Spell("free"));
        Step(1);
        _told.Clear();
        _world.Attach(new Attach(_actor, new Spell("strong") { Strength = 20, Lands = Landing.ReplaceFree }) { BoundTo = [free] });
        Step(1);
        AssertTold("2 free ended Replaced", "2 strong ended BondEnded", "2 weak pulse x1");
    }

    [TestMethod]
    public void OneThatTakesOverWhileItLandsHearsOnceThatItWasAttached()
    {
        EntityId free = Attach(new Spell("free"));
        _world.Attach(new Attach(_actor, new Spell("strong") { Strength = 20 }) { BoundTo = [free] });
        Step(1);
        _told.Clear();
        Attach(new Spell("weak") { Strength = 10, Lands = Landing.ReplaceFree });
        AssertTold("1 free ended Replaced", "1 strong ended BondEnded", "1 weak attached");
    }

    [TestMethod]
    public void WeakerPoisonGoesOnWithSingleBeats()
    {
        Attach(new Spell("weak") { Strength = 10, Every = 0.2f, Counts = true });
        Attach(new Spell("strong", 0.9f) { Strength = 20, Every = 0.3f, Counts = true });
        _told.Clear();
        Step(12);
        AssertTold(
            "3 strong pulse x1", "6 strong pulse x1", "9 strong pulse x1", "9 strong ended Finished", "9 weak awake", "10 weak pulse x1",
            "12 weak pulse x1");
    }

    [TestMethod]
    [DataRow("spell")]
    [DataRow("other")]
    public void AllWhoseTimeRanOutInSleepEndOnReturn(string stack)
    {
        Attach(new Spell("first", 0.5f) { Strength = 20, Counts = true, Lives = Lifetime.UntilRemoved });
        EntityId second = Attach(
            new Spell("second", 0.5f) { Stack = stack, Strength = 10, Counts = true, Lives = Lifetime.UntilRemoved });
        Kill();
        Step(6);
        Revive();
        Step(1);
        Assert.IsFalse(_world.Exists(second));
    }

    [TestMethod]
    public void OneThatRanOutAsTheStrongestHearsItsBeatsThoughAnotherArrivedSince()
    {
        Attach(new Spell("first", 0.5f)
        {
            Strength = 10,
            Every = 0.2f,
            Counts = true,
            SleepsWhileHeld = true,
            Lives = Lifetime.UntilRemoved,
        });
        Kill();
        Step(6);
        Attach(new Spell("second") { Strength = 20, Lives = Lifetime.UntilRemoved });
        _told.Clear();
        Revive();
        AssertTold("6 second attached", "6 first pulse x2", "6 first ended Finished");
    }

    [TestMethod]
    public void OfTwoEquallyStrongWhoeverWasAwakeHearsItsBeatsOnReturn()
    {
        Attach(new Spell("first") { Strength = 10, SleepsWhileHeld = true });
        EntityId stun = Attach(new Spell("stun") { Stack = null, Stuns = true });
        Attach(new Spell("second") { Strength = 10, Every = 0.2f, Counts = true });
        _world.Leave(_actor);
        Step(3);
        End(stun);
        Step(2);
        _told.Clear();
        _world.Return(_actor);
        Pause();
        AssertTold("5 second awake", "5 second pulse x2", "5 second stunned ended");
    }

    [TestMethod]
    public void OneThatEndsWithItsOwnerBeatsNobody()
    {
        Attach(new Spell("stun") { Stack = null, Stuns = true, Lives = Lifetime.UntilRemoved });
        Attach(new Spell("weak") { Strength = 10, Lives = Lifetime.UntilRemoved });
        Attach(new Spell("strong") { Strength = 20, SleepsWhileHeld = true });
        _told.Clear();
        Kill();
        Assert.Contains("0 weak asleep OwnerDead", _told);
    }

    [TestMethod]
    public void WeakerOneThatLowersAMaximumMoreCutsItWhenItTakesOver()
    {
        Attach(new Spell("strong") { Amount = -5, Strength = 20, SleepsWhileHeld = true });
        Attach(new Spell("weak") { Amount = -20, Strength = 10 });
        EntityId stun = Attach(new Spell("stun") { Stack = null, Stuns = true });
        End(stun);
        Assert.AreEqual(95, FullLifeNow);
        Assert.AreEqual(80, _world.View.Get(_actor, _life));
    }

    [TestMethod]
    public void EachOfSeveralIsAskedWithWhatTheOneBeforeMadeOfIt()
    {
        Attach(new Spell("first", 2) { Amount = 10 });
        Attach(new Spell("second", 2) { Amount = 20 });
        Attach(new Spell("third", 2) { Amount = 40, Lands = Landing.Join });
        _told.Clear();
        Step(34);
        AssertTold();
        Step(1);
        AssertTold("35 third ended Finished");
    }

    [TestMethod]
    public void OneThatIsReplacedWithOthersClaimsWhatTheseSay()
    {
        Attach(new Spell("first") { Width = 3 });
        Attach(new Spell("second") { Width = 4, Lands = Landing.Widen });
        Assert.AreSequenceEqual([7], _world.View.GetClaimValues(_actor, _room).ToArray());
    }

    [TestMethod]
    public void RenewingNeedsNoMoreRoom()
    {
        EntityId first = Attach(new Spell("first", 1) { Width = 8 });
        Attach(new Spell("second", 5) { Width = 8, Lands = Landing.Renew });
        Assert.AreEqual(5, _world.View.GetTimeLeft(first));
    }

    [TestMethod]
    public void WhatReplacesOthersHasToBeAbleToLast()
    {
        EntityId first = Attach(new Spell("first") { Lives = Lifetime.UntilRemoved });
        Kill();
        Attach(new Spell("second") { Lives = Lifetime.UntilRemoved, Lands = Landing.UntilDeath });
        Assert.IsTrue(_world.Exists(first));
    }

    [TestMethod]
    public void OneThatIsAboutToEndIsNotRenewed()
    {
        Attach(new Spell("first")
        {
            Attached = rule =>
            {
                rule.Attach(new Attach(_actor, new Spell("second") { Lands = Landing.Renew }), out _);
                rule.End();
            },
        });
        AssertTold("0 first attached", "0 second attached", "0 first ended Finished");
    }

    [TestMethod]
    public void OneWhoseTimeIsOverIsNotRenewed()
    {
        Attach(new Spell("first", 0.5f) { Counts = true, Lives = Lifetime.UntilRemoved });
        Kill();
        Step(6);
        Attach(new Spell("second") { Lands = Landing.Renew, Lives = Lifetime.UntilRemoved });
        _told.Clear();
        Revive();
        AssertTold("6 second attached", "6 first ended Finished");
    }

    // An order that waits first and then attacks. Each of the two states is a rule, and the order changes them.
    [TestMethod]
    public void StatesOfARuleCanBeRulesThatReplaceEachOther()
    {
        Spell attacking = new("attacking") { Stack = "state", Lands = Landing.Replace, Stuns = true, Every = 0.4f };
        Spell waiting = new("waiting") { Stack = "state", Lands = Landing.Replace, Stuns = true, Every = 0.2f };
        EntityId order = Attach(new Spell("order")
        {
            Stack = null,
            Every = 0.3f,
            Next = attacking,
            Attached = rule => rule.Attach(rule.Owner, waiting, Lasts.WithRule),
        });
        _told.Clear();
        for (int tick = 0; tick < 5; tick++)
        {
            SaveAndLoad();
            Step(1);
        }
        AssertTold("2 waiting pulse x1", "3 order pulse x1", "3 waiting ended Replaced", "3 attacking attached");
        End(order);
        AssertTold("5 order ended Cancelled", "5 attacking ended Cancelled");
        Assert.IsFalse(_world.View.Has(_actor, _stunned));
    }

    [TestMethod]
    public void RulesOfOneNewEntityMeetInTheirOrder()
    {
        EntityId created = _world.Create(new NewEntity
        {
            States = [_life.WithFull()],
            Rules =
            [
                new Spell("first") { Amount = 10 },
                new Spell("second") { Amount = 20, Lands = Landing.Replace },
                new Spell("second", 5) { Lands = Landing.Renew },
                new Spell("weak") { Stack = "strength", Amount = 1, Strength = 1 },
                new Spell("strong") { Stack = "strength", Amount = 2, Strength = 2 },
            ],
        });
        Pause();
        Assert.AreEqual(122, _world.View.Get(created, _life));
        AssertTold("0 second attached", "0 strong attached", "0 second renewed x1");
    }

    // Two casters with the same aura, of whom one goes, with a save between any two steps.
    [TestMethod]
    public void AuraOfTheOtherTakesOverAfterALoadToo()
    {
        Attach(new Spell("one", 0.5f) { Amount = 10, Strength = 10, Every = 0.2f });
        Attach(new Spell("other", 0.5f) { Amount = 10, Strength = 10, Every = 0.2f });
        for (int tick = 0; tick < 12; tick++)
        {
            SaveAndLoad();
            Step(1);
            Assert.AreEqual(tick < 9 ? 110 : 100, FullLifeNow);
        }
        AssertTold(
            "0 one attached", "2 one pulse x1", "4 one pulse x1", "5 one ended Finished", "5 other attached", "7 other pulse x1", "9 other pulse x1",
            "10 other ended Finished");
    }
}
