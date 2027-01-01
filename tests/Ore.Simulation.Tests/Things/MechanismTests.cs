// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Globalization;
using Ore.Content.Tests;
using Ore.Simulation.Rules;
using Ore.Simulation.Setup;
using Ore.Simulation.State;
using Ore.Simulation.Things;

namespace Ore.Simulation.Tests.Things;

[TestClass]
public sealed class MechanismTests
{
    private sealed record Listens : RuleParameters;

    private sealed class ListensRule(List<string> told) : Rule<Listens>, IReactTo<MechanismMoved>
    {
        private readonly List<string> _told = told;

        protected internal override Lifetime? GetLifetime(Listens parameters) => Lifetime.UntilRemoved;

        public void React(RuleContext rule, in MechanismMoved happened) =>
            _told.Add($"{rule.World.Tick} {happened.From} {(happened.HasArrived ? "is" : "goes")} {happened.To}");
    }

    private readonly List<string> _told = [];
    private Mechanisms _mechanisms = null!;
    private Operation<TurnCycle, TurnCycle> _turn = null!;
    private RuleSchema _schema = null!;
    private World _world = null!;
    private EntityId _thing;

    [TestInitialize]
    public void Start()
    {
        GameSetup setup = new(new MemoryContentFiles());
        _mechanisms = setup.AddMechanisms();
        _turn = setup.AddClocks();
        setup.Rules.AddRule("listens", 1, new ListensRule(_told));
        Assert.IsTrue(setup.TryBuild(out RuleSchema? schema, out _));
        _schema = schema;
        _world = new World(_schema, ticksPerSecond: 10, seed: 1) { ThrowsOnRuleError = true };
    }

    private void Create(Mechanism mechanism) => _thing = _world.Create(new NewEntity { Rules = [mechanism, new Listens()] });

    private MechanismStatus Status => _mechanisms.TryGet(_world.View, _thing, out MechanismStatus status) ? status : throw new InvalidOperationException();

    // Steps up to a tick, and loads a save of the world after each of them.
    private void StepTo(long tick, bool saves = false)
    {
        while (_world.Tick < tick)
        {
            _world.Step();
            if (saves)
            {
                StateSnapshot snapshot = _world.CreateSnapshot();
                _world.CopyTo(snapshot);
                _world = World.Load(_schema, snapshot.ToJson());
                _world.ThrowsOnRuleError = true;
            }
        }
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void ItArrivesBeforeItGoesWhereItWasSentLast(bool saves)
    {
        Create(new Mechanism(["low", "middle", "high"], seconds: 0.4f, startsAt: "middle"));
        StepTo(1);
        Assert.AreEqual("middle", Status.Position);

        _world.Request(_mechanisms.Move, new(_thing, "high"));
        StepTo(4);
        Assert.AreEqual(new MechanismStatus("middle", "high", "high", 0.5f, 0.2f), Status);
        _world.Request(_mechanisms.Move, new(_thing, "middle"));
        _world.Request(_mechanisms.Move, new(_thing, "low"));
        StepTo(5, saves);
        Assert.AreEqual(("high", "low", 0.75f), (Status.To, Status.Wanted, Status.Fraction));

        StepTo(20, saves);
        Assert.AreEqual("low", Status.Position);
        _world.Request(_mechanisms.Move, new(_thing, "low"));
        StepTo(30, saves);
        Assert.AreEqual("2 middle goes high, 6 middle is high, 6 high goes low, 10 high is low", string.Join(", ", _told));
    }

    [TestMethod]
    public void ItReturnsByItselfAndItsTimeGoesOnWhileItIsAway()
    {
        Create(new Mechanism(["up", "down"], seconds: 0.2f, returnsAfter: 1));
        _world.Request(_mechanisms.Move, new(_thing, "down"));
        StepTo(20);
        Assert.AreEqual("1 up goes down, 3 up is down, 13 down goes up, 15 down is up", string.Join(", ", _told));

        _told.Clear();
        _world.Request(_mechanisms.Move, new(_thing, "down"));
        StepTo(21);
        _world.Leave(_thing);
        StepTo(30);
        Assert.AreEqual("down", Status.Position);
        _world.Return(_thing);
        StepTo(40);
        Assert.AreEqual("21 up goes down, 31 up is down, 33 down goes up, 35 down is up", string.Join(", ", _told));
    }

    [TestMethod]
    public void TheFirstOfItsMovesThatFitsSaysHowLongItTakesAndItReturnsFromThen()
    {
        var lift = new Mechanism(["top", "hall", "cellar"], seconds: 1, returnsAfter: 1, moves: [new(0.7f, "cellar", "hall"), new(0.4f, To: "hall")]);
        Create(lift);
        Assert.AreEqual((0.7f, 0.4f, 1f), (lift.GetSeconds("cellar", "hall"), lift.GetSeconds("top", "hall"), lift.GetSeconds("hall", "top")));
        Assert.ThrowsExactly<ArgumentException>(() => lift.GetSeconds("top", "attic"));
        _world.Request(_mechanisms.Move, new(_thing, "hall"));
        StepTo(3);
        Assert.AreEqual(0.5f, Status.Fraction);
        StepTo(25, saves: true);
        _world.Request(_mechanisms.Move, new(_thing, "cellar"));
        StepTo(36);
        Assert.AreEqual("1 top goes hall, 5 top is hall, 15 hall goes top, 25 hall is top, 26 top goes cellar, 36 top is cellar", string.Join(", ", _told));

        _told.Clear();
        _world.Request(_mechanisms.Move, new(_thing, "hall"));
        StepTo(37);
        _world.Leave(_thing);
        StepTo(50);
        _world.Return(_thing);
        StepTo(64);
        Assert.AreEqual("37 cellar goes hall, 51 cellar is hall, 54 hall goes top, 64 hall is top", string.Join(", ", _told));
    }

    [TestMethod]
    [DataRow(20, "31 low is high")]
    [DataRow(29, "34 low is high")]
    public void WhereItIsSentWhileItIsAwayIsToldOnceWhenItIsBack(int sentAt, string told)
    {
        Create(new Mechanism(["low", "middle", "high"], seconds: 0.4f));
        StepTo(1);
        _world.Request(_mechanisms.Move, new(_thing, "middle"));
        StepTo(3);
        _world.Leave(_thing);
        StepTo(10, saves: true);
        _told.Clear();
        _world.Request(_mechanisms.Move, new(_thing, "low"));
        StepTo(sentAt, saves: true);
        _world.Request(_mechanisms.Move, new(_thing, "high"));
        StepTo(30, saves: true);
        Assert.IsEmpty(_told);
        _world.Return(_thing);
        StepTo(50, saves: true);
        Assert.AreEqual(told, string.Join(", ", _told));
        Assert.AreEqual("high", Status.Position);
    }

    [TestMethod]
    public void ACycleIsStartedOrStoppedOnceItIsBackAsItWasToldLast()
    {
        Create(new Mechanism(["down", "up"]));
        _world.Attach(_thing, new Cycle([0.5f]));
        StepTo(2);
        _world.Leave(_thing);
        StepTo(3, saves: true);
        _world.Request(_turn, new TurnCycle(_thing, IsOn: false));
        StepTo(20, saves: true);
        _world.Return(_thing);
        StepTo(40, saves: true);
        Assert.IsEmpty(_told);

        _world.Leave(_thing);
        StepTo(41, saves: true);
        _world.Request(_turn, new TurnCycle(_thing, IsOn: false));
        _world.Request(_turn, new TurnCycle(_thing, IsOn: true));
        StepTo(60, saves: true);
        Assert.IsEmpty(_told);
        _world.Return(_thing);
        StepTo(67, saves: true);
        Assert.AreEqual("66 down goes up, 67 down is up", string.Join(", ", _told));
    }

    // Taken down on its way, with the position in which it is when it is made again.
    [TestMethod]
    [DataRow("high", null, "high")]
    [DataRow("low", null, null)]
    [DataRow("high", 5f, null)]
    public void ItLastsWhereItRestsInTheEnd(string sentTo, float? returnsAfter, string? expected)
    {
        Mechanism mechanism = new(["low", "high"], seconds: 1, returnsAfter: returnsAfter);
        Create(mechanism);
        _world.Request(_mechanisms.Move, new(_thing, "high"));
        StepTo(3);
        _world.Request(_mechanisms.Move, new(_thing, sentTo));
        StepTo(4);

        EntityRecord? record = _world.View.TakeRecord(_thing, new NewEntity { Rules = [mechanism] });
        Assert.AreEqual(expected is not null, record is not null);
        _thing = _world.Create(new NewEntity { Rules = [mechanism], Record = record });
        StepTo(5);
        Assert.AreEqual((expected ?? "low", false), (Status.Position, Status.IsMoving));
    }

    [TestMethod]
    public void ACycleLastsStoppedAndRunsAnewOtherwise()
    {
        NewEntity spikes = new() { Rules = [new Mechanism(["down", "up"]), new Cycle([0.5f]), new Listens()] };
        _thing = _world.Create(spikes);
        StepTo(7);
        Assert.AreEqual("up", Status.To);
        Assert.IsNull(_world.View.TakeRecord(_thing, spikes));

        _world.Request(_turn, new TurnCycle(_thing, IsOn: false));
        StepTo(8);
        _thing = _world.Create(spikes with { Record = _world.View.TakeRecord(_thing, spikes) });
        _told.Clear();
        StepTo(30);
        Assert.AreEqual("up", Status.Position);
        Assert.IsEmpty(_told);
    }

    [TestMethod]
    public void ItsArrivalIsToldAlsoIfItIsSentOnInThatStep()
    {
        Create(new Mechanism(["up", "down"], seconds: 0.2f));
        _world.Request(_mechanisms.Move, new(_thing, "down"));
        StepTo(2);
        _world.Request(_mechanisms.Move, new(_thing, "up"));
        StepTo(10);
        Assert.AreEqual("1 up goes down, 3 up is down, 3 down goes up, 5 down is up", string.Join(", ", _told));
    }

    [TestMethod]
    public void SpikesKeepToTheirPlanWhateverStopsThemOrKeepsThemAway()
    {
        Create(new Mechanism(["down", "up"]));
        _world.Attach(_thing, new Cycle([0.6f, 0.4f], startsAfter: 0.2f));
        EntityId other = _world.Create(new NewEntity { Rules = [new Mechanism(["down", "up"]), new Cycle([0.6f, 0.4f], startsAfter: 0.2f)] });
        StepTo(26, saves: true);
        Assert.AreEqual("9 down goes up, 13 up goes down, 19 down goes up, 23 up goes down", string.Join(", ", _told.Where(told => told.Contains("goes"))));

        _told.Clear();
        _world.Leave(_thing);
        StepTo(130);
        _world.Return(_thing);
        for (int tick = 132; tick < 160; tick++)
        {
            StepTo(tick);
            _mechanisms.TryGet(_world.View, other, out MechanismStatus status);
            Assert.AreEqual(status.To, Status.To, $"{tick}");
        }

        while (Status.To != "up")
        {
            _world.Step();
        }
        _world.Request(_turn, new TurnCycle(_thing, IsOn: false));
        StepTo(200);
        Assert.AreEqual("up", Status.Position);
        _told.Clear();
        _world.Request(_turn, new TurnCycle(_thing, IsOn: true));
        StepTo(210);
        Assert.AreEqual("201 up goes down, 202 up is down, 209 down goes up, 210 down is up", string.Join(", ", _told));
    }

    [TestMethod]
    public void SpreadDoesNotAddUp()
    {
        Create(new Mechanism(["down", "up"]));
        _world.Attach(_thing, new Cycle([1], spread: 0.3f));
        StepTo(2005);

        long[] ticks = [.. _told.Where(told => told.Contains("goes")).Select(told => long.Parse(told.Split(' ')[0], CultureInfo.InvariantCulture))];
        Assert.HasCount(200, ticks);
        long[] late = [.. ticks.Select((tick, index) => tick - 1 - (10 * (index + 1)))];
        Assert.AreEqual((-3, 3), (late.Min(), late.Max()));
    }
}
