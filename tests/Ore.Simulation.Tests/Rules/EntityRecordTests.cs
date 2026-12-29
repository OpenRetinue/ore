// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text.Json;
using System.Text.Json.Serialization;
using Ore.Characters.Equipment;
using Ore.Content;
using Ore.Navigation;
using Ore.Simulation.Actors;
using Ore.Simulation.Definitions;
using Ore.Simulation.Items;
using Ore.Simulation.Rules;
using Ore.Simulation.Saves;
using Ore.Simulation.State;

namespace Ore.Simulation.Tests.Rules;

/// <summary>What lasts of somebody is taken, and laid over a new one.</summary>
[TestClass]
public sealed partial class EntityRecordTests
{
    private const int TicksPerSecond = 10;

    private enum PulseTimer
    {
        Beat,
    }

    private readonly record struct Beats(int Count);

    /// <param name="CountsOn">Whether its time runs on while nobody has it.</param>
    /// <param name="Lives">How long it lives at most, or null for the default.</param>
    private sealed record Pulse(string Name, float Seconds, bool Lasts, bool CountsOn = false, Lifetime? Lives = null) : RuleParameters;

    private sealed class PulseRule(List<string> told, Func<string?> getBroken) : Rule<Pulse, Beats>, IReactTo<Attached>, IReactTo<Ended>, IReactToTimer<PulseTimer>
    {
        private readonly List<string> _told = told;
        private readonly Func<string?> _getBroken = getBroken;

        protected internal override bool IsLasting(Pulse parameters) => parameters.Lasts;

        protected internal override Lifetime? GetLifetime(Pulse parameters) => parameters.Lives;

        protected internal override float GetDuration(Pulse parameters) => parameters.Name == _getBroken() ? float.NaN : parameters.Seconds;

        protected internal override bool DurationCountsWhileAsleep(Pulse parameters) => parameters.CountsOn;

        public void React(RuleContext rule, in Attached happened)
        {
            _told.Add($"{Parameters(rule).Name} begins");
            rule.StartTimer(PulseTimer.Beat, 1, repeat: true);
        }

        public void React(RuleContext rule, in Ended happened) => _told.Add($"{rule.Tick} {Parameters(rule).Name} ends");

        public void ReactToTimer(RuleContext rule, PulseTimer timer, int times)
        {
            SetState(rule, new Beats(State(rule).Count + times));
            _told.Add($"{rule.Tick} {Parameters(rule).Name} {State(rule).Count}");
        }
    }

    private sealed record Tough(double Life, bool Lasts = false) : RuleParameters;

    private sealed class ToughRule : Rule<Tough>, IContribute<FullLife>
    {
        protected internal override bool IsLasting(Tough parameters) => parameters.Lasts;

        public void Contribute(RuleAnswer rule, in FullLife question, Role role, Contributions to) => to.Add(Parameters(rule).Life);
    }

    private sealed record Gives : RuleParameters;

    private sealed class GivesRule : Rule<Gives>, IReactTo<Attached>
    {
        protected internal override bool IsLasting(Gives parameters) => true;

        public void React(RuleContext rule, in Attached happened)
        {
            rule.Attach(rule.Owner, new Pulse("passing part", 100, Lasts: false), Lasts.WithRule);
            rule.Attach(rule.Owner, new Pulse("lasting part", 100, Lasts: true), Lasts.WithRule);
        }
    }

    private sealed record Looks : RuleParameters;

    private sealed class LooksRule(List<string> told) : Rule<Looks>, IReactTo<Awoke>
    {
        private readonly List<string> _told = told;

        protected internal override bool IsLasting(Looks parameters) => true;

        public void React(RuleContext rule, in Awoke happened)
        {
            List<EntityId> rules = [];
            rule.World.FindRules(rule.Owner, rules);
            _told.Add($"sees {rules.Count}");
        }
    }

    private sealed class Full : Value<FullLife>
    {
        protected internal override void Describe(in FullLife question, QuestionScope scope) => scope.AddTarget(question.Of);

        protected internal override double GetBase(in FullLife question, WorldView world) => 100;
    }

    [JsonSerializable(typeof(Beats))]
    [JsonSerializable(typeof(int))]
    private sealed partial class RecordForms : JsonSerializerContext;

    private readonly List<string> _told = [];
    private readonly StateKind<int> _rank;
    private readonly StateKind<int> _mood;
    private readonly FlagKind _marked;
    private readonly Life _life;
    private readonly RuleSchema _schema;
    private World _world;
    private int _mostInPile = 1;
    private string? _broken;

    public EntityRecordTests()
    {
        RuleSchemaBuilder rules = new();
        _rank = rules.States.AddState("test:rank", 1, RecordForms.Default.Int32, isLasting: true);
        _mood = rules.States.AddState("test:mood", 1, RecordForms.Default.Int32);
        _marked = rules.States.AddFlag("test:marked", isLasting: true);
        _life = rules.AddLife(new Full());
        rules.AddItems(new ItemOptions());
        rules.FindMostInPile = (_, _) => _mostInPile;
        rules.AddRule("pulse", 1, new PulseRule(_told, () => _broken), RecordForms.Default.Beats);
        rules.AddRule("tough", 1, new ToughRule());
        rules.AddRule("gives", 1, new GivesRule());
        rules.AddRule("looks", 1, new LooksRule(_told));
        rules.AddSaveCheck(scope => scope.World.Has(scope.World.Entity, _marked) ? new Refusal("a fight is on") : null);
        _schema = rules.Build(new ContentReader());
        _world = new World(_schema, TicksPerSecond, seed: 1) { ThrowsOnRuleError = true };
    }

    private void Step(int ticks)
    {
        for (int tick = 0; tick < ticks; tick++)
        {
            _world.Step();
        }
    }

    // As a region or a reserve does it, with the way through JSON that a save takes.
    private EntityRecord Take(EntityId who, NewEntity asNew, bool withAmounts = true)
    {
        string json = JsonSerializer.Serialize(_world.View.TakeRecord(who, asNew, withAmounts));
        _world.Remove(who);
        _world.Step();
        _told.Clear();
        return JsonSerializer.Deserialize<EntityRecord>(json)!;
    }

    private EntityId Lay(EntityRecord record, params RuleParameters[] given)
    {
        EntityId who = _world.Create(new NewEntity { States = [_life.WithFull(), _rank.WithValue(1), _mood.WithValue(1)], Rules = given, Record = record });
        _world.Step();
        return who;
    }

    [TestMethod]
    public void WhatLastsIsLaidOverANewOneAndTheRestIsAsNew()
    {
        EntityId before = _world.Create(new NewEntity { States = [_life.WithValue(70), _rank.WithValue(4), _mood.WithValue(9)] });
        _world.Step();

        EntityId after = Lay(Take(before, new NewEntity()));

        Assert.AreEqual((70d, 4, 1), (_world.View.Get(after, _life.State), _world.View.Get(after, _rank), _world.View.Get(after, _mood)));
    }

    [TestMethod]
    public void AWorldGoesOnFromItsRecordWhichStaysAsItWasTaken()
    {
        _world.Attach(_world.Entity, new Pulse("curse", 4, Lasts: true));
        _world.Attach(_world.Entity, new Pulse("mood", 100, Lasts: false));
        _world.Store.Set(_world.Entity, _rank, 3);
        Step(15);
        _world.Events.Deliver();
        WorldRecord record = WorldRecord.Take(_world, []);
        WorldState state = _world.State;
        byte[] json = WorldRecord.Take(_world, []).ToJson();
        _told.Clear();
        Step(40);
        string[] wentOn = [.. _told.Where(static one => one.Contains("curse", StringComparison.Ordinal))];
        Assert.Contains("ends", wentOn[^1]);
        Assert.AreSequenceEqual(json, record.ToJson());

        _told.Clear();
        _world = WorldRecord.FromJson(json).CreateWorld(_schema);
        _world.ThrowsOnRuleError = true;
        Assert.AreEqual((state.Tick, state.Random, 3), (_world.Tick, _world.State.Random, _world.View.Get(_world.Entity, _rank)));
        Step(40);

        Assert.AreSequenceEqual(wentOn, _told);
        Assert.AreNotEqual(state.Random, record.CreateWorld(_schema, seed: 7).State.Random);
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void WhatARuleHasAttachedComesBackWithItAndEndsWithIt(bool isOfTheWorld)
    {
        EntityId who = isOfTheWorld ? _world.Entity : _world.Create(new NewEntity());
        _world.Land();
        _world.Attach(who, new Tough(1, Lasts: true));
        _world.Attach(who, new Gives());
        Step(12);
        if (isOfTheWorld)
        {
            _world = WorldRecord.FromJson(WorldRecord.Take(_world, []).ToJson()).CreateWorld(_schema);
        }
        else
        {
            ThingRecord record = new(new DefinitionId("somebody")) { Record = Take(who, new NewEntity()) };
            who = _world.Create(new NewEntity { Record = ThingRecord.FromJson(record.ToJson()).Record });
            _world.Land();
        }
        List<EntityId> rules = [];
        _world.View.FindRules(who, rules);
        Assert.HasCount(4, rules);
        _told.Clear();
        Step(10);
        Assert.AreSequenceEqual(["passing part 2", "lasting part 2"], _told.Select(static told => told[(told.IndexOf(' ') + 1)..]));

        _world.End(rules.Single(rule => _world.View.GetParameters(rule) is Gives));
        _world.Step();
        rules.Clear();
        _world.View.FindRules(who, rules);
        Assert.IsInstanceOfType<Tough>(_world.View.GetParameters(Assert.ContainsSingle(rules)));
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void ARuleThatFailsNowIsLeftOutAndTheRestGoesOn(bool isOfTheWorld)
    {
        EntityId who = isOfTheWorld ? _world.Entity : _world.Create(new NewEntity());
        _world.Land();
        _world.Attach(who, new Pulse("broken", 100, Lasts: true));
        _world.Attach(who, new Pulse("whole", 100, Lasts: true));
        _world.Step();
        _broken = "broken";
        if (isOfTheWorld)
        {
            _world = WorldRecord.Take(_world, []).CreateWorld(_schema);
        }
        else
        {
            EntityRecord record = Take(who, new NewEntity());
            _world.ThrowsOnRuleError = false;
            who = _world.Create(new NewEntity { Record = record });
        }

        Assert.AreEqual("pulse", Assert.ContainsSingle(_world.Errors).Name);
        _world.Land();
        List<EntityId> rules = [];
        _world.View.FindRules(who, rules);
        Assert.AreEqual("whole", ((Pulse)_world.View.GetParameters(Assert.ContainsSingle(rules))).Name);
    }

    [TestMethod]
    public void ARuleOfAWorldWakesOnceTheOthersAreThere()
    {
        _world.Attach(_world.Entity, new Looks());
        _world.Attach(_world.Entity, new Tough(5, Lasts: true));
        _world.Step();
        _world.Events.Deliver();

        WorldRecord.Take(_world, []).CreateWorld(_schema);

        Assert.AreSequenceEqual(["sees 2"], _told);
    }

    [TestMethod]
    public void ASaveIsTakenBetweenStepsAndWhenTheGameAllowsIt()
    {
        _world.Events.Listen<Attached>(static _ => { });
        _world.Attach(_world.Entity, new Tough(5));
        Assert.Contains("has not landed", Assert.ThrowsExactly<InvalidOperationException>(() => WorldRecord.Take(_world, [])).Message);
        _world.Step();
        Assert.Contains("Deliver", Assert.ThrowsExactly<InvalidOperationException>(() => WorldRecord.Take(_world, [])).Message);
        _world.Events.Deliver();
        Assert.IsNull(WorldRecord.Check(_world, []));
        WorldRecord.Take(_world, []);

        _world.Store.Set(_world.Entity, _marked);

        Assert.AreEqual("a fight is on", WorldRecord.Check(_world, [])?.Reason);
    }

    [TestMethod]
    public void AWorldSettlesOnceItsListenersAskForNothingMore()
    {
        int more = 5;
        _world.Events.Listen<Attached>(_ =>
        {
            if (more-- > 0)
            {
                _world.Attach(_world.Entity, new Tough(5));
            }
        });
        _world.Attach(_world.Entity, new Tough(5));
        Assert.AreEqual("ore:unsettled", WorldRecord.Check(_world, [])?.Kind.Value);

        Assert.IsTrue(_world.TrySettle());
        Assert.AreEqual(-1, more);
        Assert.AreEqual(0, _world.Tick);
        Assert.IsNull(WorldRecord.Check(_world, []));
        WorldRecord.Take(_world, []);

        more = int.MaxValue;
        _world.Attach(_world.Entity, new Tough(5));
        Assert.IsFalse(_world.TrySettle());
    }

    [TestMethod]
    public void OnlyWhatIsNotAsNewIsTakenDown()
    {
        NewEntity asNew = new() { States = [_life.WithFull(), _rank.WithValue(1), _marked.AsValue()], Rules = [new Tough(5, Lasts: true)] };
        EntityId who = _world.Create(asNew);
        _world.Step();
        Assert.IsNull(_world.View.TakeRecord(who, asNew));

        _world.Store.Set(who, _rank, 2);

        EntityRecord? record = _world.View.TakeRecord(who, asNew);
        Assert.IsNotNull(record);
        Assert.AreEqual("test:rank", Assert.ContainsSingle(record.States).Key);
        Assert.IsEmpty(record.Rules);
    }

    [TestMethod]
    public void APileKeepsItsCount()
    {
        _mostInPile = 40;
        NewEntity arrow = new() { Item = new NewItem(new NavigationPlace(default)) };
        EntityId before = _world.Create(arrow with { Item = new NewItem(new NavigationPlace(default)) { Count = 40 } });
        _world.Step();

        EntityId after = _world.Create(arrow with { Record = Take(before, arrow) });
        _world.Step();

        Assert.AreEqual(40, _world.View.GetCount(after));
    }

    [TestMethod]
    public void WithoutAmountsSomebodyComesBackWhole()
    {
        EntityId before = _world.Create(new NewEntity { States = [_life.WithValue(70), _rank.WithValue(4)] });
        _world.Step();

        EntityId after = Lay(Take(before, new NewEntity(), withAmounts: false));

        Assert.AreEqual((100d, 4), (_world.View.Get(after, _life.State), _world.View.Get(after, _rank)));
    }

    [TestMethod]
    public void OneWhoWasDeadIsDead()
    {
        EntityId before = _world.Create(new NewEntity { States = [_life.WithFull()] });
        _world.Step();
        _world.Request(_life.Kill, new Kill(before));
        _world.Step();

        EntityId after = Lay(Take(before, new NewEntity()));

        Assert.AreEqual(LifeCondition.Dead, _life.GetCondition(_world.View, after));
    }

    [TestMethod]
    public void ARuleThatLastsGoesOnWithItsStateAndTheTimeThatWasLeft()
    {
        EntityId before = _world.Create(new NewEntity { Rules = [new Pulse("curse", 3, Lasts: true), new Pulse("stun", 3, Lasts: false)] });
        Step(16);

        // One beat has passed, the next is due in half a second, and one and a half seconds are left.
        EntityRecord record = Take(before, new NewEntity());
        Step(20);
        long start = _world.Tick;
        Lay(record);
        Step(20);

        Assert.AreSequenceEqual([$"{start + 6} curse 2", $"{start + 16} curse 3", $"{start + 16} curse ends"], _told);
    }

    [TestMethod]
    public void ARuleOfAnItemThatIsPutAwayWaitsUntilItIsWorn()
    {
        EntityId wearer = _world.Create(new NewEntity());
        EntityId worn = _world.Create(new NewEntity { Item = new NewItem(wearer, SlotSet.Of(0)), Rules = [new Pulse("glow", 3, Lasts: true)] });
        Step(16);

        EntityRecord record = Take(worn, new NewEntity());
        EntityId carried = _world.Create(new NewEntity { Item = new NewItem(wearer), Record = record });
        Step(40);
        Assert.IsEmpty(_told);
        long start = _world.Tick;
        _world.MoveItems(new MoveItems([new ItemMove(carried, wearer, wearer) { Slots = SlotSet.Of(0) }]));
        Step(20);

        Assert.AreSequenceEqual([$"{start + 6} glow 2", $"{start + 16} glow 3", $"{start + 16} glow ends"], _told);
    }

    [TestMethod]
    public void ARuleOfAnItemThatWasNeverWornBeginsOnceItIs()
    {
        EntityId wearer = _world.Create(new NewEntity());
        EntityId carried = _world.Create(new NewEntity { Item = new NewItem(wearer), Rules = [new Pulse("glow", 3, Lasts: true)] });
        Step(1);

        EntityRecord record = Take(carried, new NewEntity());
        EntityId again = _world.Create(new NewEntity { Item = new NewItem(wearer), Record = record });
        Step(1);
        _world.MoveItems(new MoveItems([new ItemMove(again, wearer, wearer) { Slots = SlotSet.Of(0) }]));
        long start = _world.Tick;
        Step(11);

        Assert.AreSequenceEqual(["glow begins", $"{start + 11} glow 1"], _told);
    }

    [TestMethod]
    [DataRow(false, 0, 25)]
    [DataRow(true, 0, 25)]
    [DataRow(true, 2, 5)]
    [DataRow(true, 9, 1)]
    public void ATimeGoesOnInAnotherWorldAndOneThatCountsOnHasRunMeanwhile(bool countsOn, double secondsSince, int ticksLeft)
    {
        Step(40);
        EntityId before = _world.Create(new NewEntity { Rules = [new Pulse("wait", 3, Lasts: true, countsOn)] });
        Step(6);

        EntityRecord record = Take(before, new NewEntity());
        _world = new World(_schema, TicksPerSecond, seed: 1) { ThrowsOnRuleError = true };
        EntityId after = _world.Create(new NewEntity { Record = record, SecondsSinceRecord = secondsSince });
        Step(ticksLeft);
        Assert.AreEqual(ticksLeft > 1, _world.View.FindParameters<Pulse>(after) is not null);
        Step(1);

        Assert.IsNull(_world.View.FindParameters<Pulse>(after));
    }

    [TestMethod]
    public void ARuleThatContentGivesAgainIsThereOnceWithItsState()
    {
        Pulse trap = new("trap", float.PositiveInfinity, Lasts: true);
        EntityId before = _world.Create(new NewEntity { Rules = [trap] });
        Step(26);

        EntityRecord record = Take(before, new NewEntity { Rules = [trap] });
        Lay(record, trap);
        Step(5);

        Assert.AreSequenceEqual([$"{_world.Tick} trap 3"], _told);
    }

    [TestMethod]
    public void WhatContentGivesDoesNotComeBackOnceItIsGone()
    {
        Pulse trap = new("trap", 1, Lasts: true);
        NewEntity asNew = new() { States = [_marked.AsValue(), _rank.WithValue(1)], Rules = [trap, new Pulse("hum", 1, Lasts: false)] };
        EntityId before = _world.Create(asNew);
        _world.Step();
        _world.Store.Clear(before, _marked);
        Step(11);

        EntityRecord record = Take(before, asNew);
        EntityId after = _world.Create(asNew with { Record = record });
        _world.Step();

        Assert.IsFalse(_world.View.Has(after, _marked));
        Assert.AreSequenceEqual(["hum begins"], _told);
    }

    [TestMethod]
    public void ARuleThatContentNoLongerGivesIsNotLaidOver()
    {
        Pulse trap = new("trap", float.PositiveInfinity, Lasts: true);
        EntityId before = _world.Create(new NewEntity { Rules = [trap] });
        Step(1);

        EntityId after = Lay(Take(before, new NewEntity { Rules = [trap] }));

        Assert.IsNull(_world.View.FindParameters<Pulse>(after));
    }

    [TestMethod]
    public void ARuleLastsAlsoIfWhoeverAttachesItSaysSo()
    {
        EntityId before = _world.Create(new NewEntity());
        _world.Attach(new Attach(before, new Tough(5)) { IsLasting = true });
        _world.Attach(new Attach(before, new Tough(7)));
        _world.Step();

        EntityId after = Lay(Take(before, new NewEntity()));
        after = Lay(Take(after, new NewEntity()));

        Assert.AreEqual(5, _world.View.FindParameters<Tough>(after)?.Life);
        Assert.AreEqual(105, _world.View.Get(after, _life.State));
    }

    [TestMethod]
    public void DeathEndsARuleAfterwardsAsItWouldHaveBefore()
    {
        EntityId before = _world.Create(new NewEntity { States = [_life.WithFull()] });
        _world.Attach(new Attach(before, new Pulse("curse", float.PositiveInfinity, Lasts: true)));
        _world.Attach(new Attach(before, new Pulse("blessing", float.PositiveInfinity, Lasts: true, Lives: Lifetime.UntilRemoved)));
        _world.Step();
        EntityId after = Lay(Take(before, new NewEntity()));

        _world.Request(_life.Kill, new Kill(after));
        _world.Step();

        Assert.AreEqual("blessing", _world.View.FindParameters<Pulse>(after)?.Name);
        Assert.Contains($"{_world.Tick} curse ends", _told);
    }

    [TestMethod]
    public void LifeAboveTheMaximumWaitsForTheItemsThatRaiseIt()
    {
        EntityId before = _world.Create(new NewEntity { States = [_life.WithFull()], Rules = [new Tough(50)] });
        _world.Step();
        EntityRecord record = Take(before, new NewEntity());

        EntityId after = _world.Create(new NewEntity { States = [_life.WithFull()], Record = record });
        _world.Create(new NewEntity { Item = new NewItem(after, SlotSet.Of(0)), Rules = [new Tough(30)] });
        _world.Step();

        Assert.AreEqual(130, _world.View.Get(after, _life.State));
    }

    [TestMethod]
    public void WhatCanNoLongerBeReadIsReportedAndLeftOut()
    {
        EntityId before = _world.Create(new NewEntity { States = [_life.WithValue(70), _rank.WithValue(4)] });
        _world.Step();
        EntityRecord record = Take(before, new NewEntity());
        record = record with { States = new Dictionary<string, RecordedValue>(record.States) { ["test:rank"] = new(JsonSerializer.SerializeToElement("high")) } };

        _world.ThrowsOnRuleError = false;
        EntityId after = _world.Create(new NewEntity { States = [_life.WithFull(), _rank.WithValue(1)], Record = record });

        Assert.AreEqual("test:rank", Assert.ContainsSingle(_world.Errors).Name);
        _world.Step();
        Assert.AreEqual((70d, 1), (_world.View.Get(after, _life.State), _world.View.Get(after, _rank)));
    }
}
