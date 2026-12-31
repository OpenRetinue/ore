// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Content.Tests;
using Ore.Simulation.Facts;
using Ore.Simulation.Rules;
using Ore.Simulation.Saves;
using Ore.Simulation.Setup;
using Ore.Simulation.TimeOfDay;

namespace Ore.Simulation.Tests.TimeOfDay;

[TestClass]
public sealed class WorldClockTests
{
    private readonly List<string> _told = [];
    private WorldClock _clock = null!;
    private RuleSchema _schema = null!;
    private World _world = null!;

    [TestMethod]
    [DataRow(0.13, 7, 55)]
    [DataRow(0.05, 20, 60)]
    public void AfterAThousandDaysTheHourIsExactlyRight(double minutesPerDay, int ticksPerSecond, int ticksPerDay)
    {
        Start(new() { MinutesPerDay = minutesPerDay, StartsAt = 0 }, ticksPerSecond, 0, 12, 23.5f);
        for (long step = 1; step <= 1000L * ticksPerDay; step++)
        {
            Step();
            ClockTime now = _clock.Read(_world.View);
            Assert.AreEqual((step / ticksPerDay) + 1, now.Day);
            Assert.AreEqual((float)(step % ticksPerDay * 24d / ticksPerDay), now.Hour);
            Assert.AreEqual(now.Day, _world.View.GetFact(_clock.Day));
        }

        Assert.AreEqual((1000, 1000, 1000), (_told.Count(static one => one == "0"), _told.Count(static one => one == "12"), _told.Count(static one => one == "23.5")));
    }

    [TestMethod]
    public void AStoppedClockStandsStillAndTimeCanStillPass()
    {
        Start(new() { MinutesPerDay = 1, StartsAt = 8, Runs = false }, ticksPerSecond: 10, 9, 12);
        Step(1000);
        Assert.AreEqual(new ClockTime(1, 8, null), _clock.Read(_world.View));
        Assert.IsNull(_clock.GetSecondsUntil(_world.View, 9));

        Do(_clock.Pass, new PassTime(_world.Entity) { Hours = 2 });
        Step(1000);
        Assert.AreEqual(new ClockTime(1, 10, null), _clock.Read(_world.View));
        AssertTold("Passed 1 8 to 1 10", "9");

        Do(_clock.Turn, new TurnClock(_world.Entity, Runs: true));
        Assert.AreEqual(5, _clock.GetSecondsUntil(_world.View, 12));
        Step(50);
        AssertTold("Started 1 10 to 1 10", "12");
        Do(_clock.Turn, new TurnClock(_world.Entity, Runs: false));
        Step(1000);
        Assert.AreEqual(new ClockTime(1, 12, null), _clock.Read(_world.View));
    }

    [TestMethod]
    public void TimePassesToTheNextTimeThatItIsAnHour()
    {
        Start(new() { MinutesPerDay = 1, StartsAt = 8, Runs = false }, ticksPerSecond: 10);
        Do(_clock.Pass, new PassTime(_world.Entity) { Until = 21 });
        Do(_clock.Pass, new PassTime(_world.Entity) { Until = 7 });
        Do(_clock.Pass, new PassTime(_world.Entity) { Until = 7 });
        Do(_clock.Set, new SetHour(_world.Entity, 3));
        AssertTold("Passed 1 8 to 1 21", "Passed 1 21 to 2 7", "Passed 2 7 to 3 7", "Set 3 7 to 3 3");

        Assert.IsNotNull(_world.Check(_clock.Pass, new PassTime(_world.Entity) { Hours = 0 }));
        Assert.IsNotNull(_world.Check(_clock.Pass, new PassTime(_world.Entity) { Hours = float.PositiveInfinity }));
        Assert.IsNotNull(_world.Check(_clock.Pass, new PassTime(_world.Entity)));
        Assert.IsNotNull(_world.Check(_clock.Set, new SetHour(_world.Entity, 24)));
    }

    [TestMethod]
    public void AnHourThatNoFloatHoldsBeginsWithTheStepThatReadsIt()
    {
        Start(new() { StartsAt = 5.9f, Runs = false }, ticksPerSecond: 60);
        Assert.AreEqual(5.9f, _clock.Read(_world.View).Hour);
        Do(_clock.Pass, new PassTime(_world.Entity) { Until = 5.9f });
        Assert.AreEqual(new ClockTime(2, 5.9f, null), _clock.Read(_world.View));
    }

    [TestMethod]
    public void ARuleOfTheWorldRefusesToLetTimePass()
    {
        Start(new(), ticksPerSecond: 10);
        _world.Attach(_world.Entity, new Fights());
        Step();
        Assert.AreEqual("there is a fight", _world.Check(_clock.Pass, new PassTime(_world.Entity) { Hours = 1 })?.Reason);
        Assert.IsNull(_world.Check(_clock.Set, new SetHour(_world.Entity, 3)));
    }

    [TestMethod]
    public void ASaveGoesOnAtItsHourAndTellsNothingTwice()
    {
        Start(new() { MinutesPerDay = 1, StartsAt = 8, Parts = [new("day", 6), new("night", 21)] }, ticksPerSecond: 10, 9, 22);
        Do(_clock.Pass, new PassTime(_world.Entity) { Hours = 38 });
        AssertTold("Passed 1 8 to 2 22");
        byte[] afterTheJump = WorldRecord.Take(_world, []).ToJson();
        Step(3);
        AssertTold("9", "22");
        byte[] later = WorldRecord.Take(_world, []).ToJson();
        ClockTime then = _clock.Read(_world.View);

        Take(WorldRecord.FromJson(later).CreateWorld(_schema));
        Assert.AreEqual(then, _clock.Read(_world.View));
        Assert.AreEqual((2, 1), (_world.View.GetFact(_clock.Day), _world.View.GetFact(_clock.DayPart!)));
        Step(3);
        AssertTold();

        // What was still to be told is told after the load.
        Take(WorldRecord.FromJson(afterTheJump).CreateWorld(_schema));
        Step(3);
        AssertTold("9", "22");
    }

    [TestMethod]
    public void NobodyButTheClockSetsTheDay()
    {
        GameSetup setup = new(new MemoryContentFiles { ["changes/all.json"] = """[{ "id": "a", "change": { "fact": "day", "to": 3 } }]""" });
        setup.AddWorldClock(new());
        setup.Content.AddDefinitions<Changing>("changes");
        Assert.IsFalse(setup.TryBuild(out _, out IReadOnlyList<ContentProblem> problems));
        Assert.Contains("'day' is set only by the clock", problems.Single().Message);

        Start(new(), ticksPerSecond: 10);
        _world.SetFact(new SetFact(_clock.Day, 3));
        Step();
        Assert.AreEqual(1, _world.View.GetFact(_clock.Day));
    }

    private sealed record Changing(DefinitionId Id, FactChange Change) : IDefinition;

    private sealed record Fights : RuleParameters;

    private sealed class FightsRule : Rule<Fights>, IRefuse<PassTime>
    {
        public Refusal? Refuse(RuleAnswer rule, in PassTime request, Role role) => new("there is a fight");
    }

    private void Start(ClockOptions options, int ticksPerSecond, params float[] hours)
    {
        GameSetup setup = new(new MemoryContentFiles());
        _clock = setup.AddWorldClock(options);
        setup.Rules.AddRule("fights", 1, new FightsRule());
        foreach (float hour in hours)
        {
            _clock.AddHour(hour);
        }
        Assert.IsTrue(setup.TryBuild(out RuleSchema? schema, out IReadOnlyList<ContentProblem> problems), string.Join('\n', problems));
        _schema = schema;
        Take(new World(schema, ticksPerSecond, seed: 1));
    }

    private void Take(World world)
    {
        _world = world;
        _world.ThrowsOnRuleError = true;
        _world.Events.Listen<HourStruck>(told => _told.Add(FormattableString.Invariant($"{told.Event.Hour}")));
        _world.Events.Listen<ClockChanged>(told => _told.Add(FormattableString.Invariant(
            $"{told.Event.How} {told.Event.From.Day} {told.Event.From.Hour} to {told.Event.To.Day} {told.Event.To.Hour}")));
        _clock.Begin(_world);
    }

    private void Do<TRequest>(Operation<TRequest, ClockTurned> operation, TRequest request)
        where TRequest : struct
    {
        Assert.IsTrue(_world.TryRequest(operation, request, out _, out Refusal? refusal), refusal?.Reason);
        _world.Events.Deliver();
    }

    private void Step(int count = 1)
    {
        for (; count > 0; count--)
        {
            _world.Step();
            _world.Events.Deliver();
        }
    }

    private void AssertTold(params string[] expected)
    {
        Assert.AreSequenceEqual(expected, _told);
        _told.Clear();
    }
}
