// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using Microsoft.Extensions.Logging;
using Ore.Content;
using Ore.Content.Formulas;
using Ore.Content.Tests;
using Ore.Narrative.Quests;
using Ore.Navigation;
using Ore.Physics.Shapes;
using Ore.Simulation;
using Ore.Simulation.Facts;
using Ore.Simulation.Movement;
using Ore.Simulation.Regions;
using Ore.Simulation.Rules;
using Ore.Simulation.Setup;
using Ore.Simulation.State;
using Ore.Simulation.Things;
using Ore.Simulation.Volumes;

namespace Ore.Narrative.Tests.Quests;

[TestClass]
public sealed class QuestsTests
{
    private const string Cellar = """
        { "id": "cellar", "level": 3, "startsWhen": "told",
          "tasks": [
            { "id": "key", "when": "herbs >= 1" },
            { "id": "rats", "after": ["key"], "count": "rats_killed", "to": 3 },
            { "id": "flood", "after": ["key"], "when": "flooded" }
          ],
          "outcomes": [
            { "id": "flooded", "after": ["flood"] },
            { "id": "cleared", "after": ["rats"], "sets": [{ "fact": "gold", "add": 5 }, { "fact": "gold", "add": 1 }], "rewards": [{ "kind": "coins", "amount": 10 }] },
            { "id": "late", "when": "gone", "fails": true }
          ] }
        """;

    private const string Facts = """
        [
          { "id": "told", "type": "flag" },
          { "id": "flooded", "type": "flag" },
          { "id": "gone", "type": "flag" },
          { "id": "herbs", "type": "number" },
          { "id": "gold", "type": "number" },
          { "id": "rats_killed", "type": "number" },
          { "id": "mood", "type": "number", "of": "actor" }
        ]
        """;

    // The kind of the game, built upon the general one.
    private sealed record Quest(
        DefinitionId Id, FlagOrCondition StartsWhen, IReadOnlyList<QuestTask> Tasks, IReadOnlyList<QuestOutcome> Outcomes, int Level = 1)
        : QuestDefinition(Id, StartsWhen, Tasks, Outcomes);

    private sealed record Coins(int Amount) : QuestReward;

    private sealed class Warnings(List<string> found) : ILogger<World>
    {
        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => logLevel >= LogLevel.Warning;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            if (IsEnabled(logLevel))
            {
                found.Add(formatter(state, exception));
            }
        }
    }

    private readonly List<string> _told = [];
    private readonly List<string> _given = [];
    private readonly List<string> _warnings = [];
    private float _hour = 8;
    private bool _giverFails;
    private EntityId _hero;
    private Levels _levels = null!;
    private FactNames _names = null!;
    private RuleSchema _schema = null!;
    private QuestLog _log = null!;
    private World _world = null!;

    [TestMethod]
    public void WrongQuestIsAProblemWithItsLine() =>
        WrongRecords.AssertEachIsAProblem("quests/all.json", records => Load($"[\n{records}]"),
        [
            new(""" "startsWhen": "told", "tasks": [{ "id": "x" }], "outcomes": [{ "id": "o", "after": ["x"] }] """, "either"),
            new(""" "startsWhen": "told", "tasks": [{ "id": "x", "count": "gold" }], "outcomes": [{ "id": "o", "after": ["x"] }] """, "either"),
            new(""" "startsWhen": "told", "tasks": [], "outcomes": [{ "id": "o" }] """, "needs"),
            new(""" "startsWhen": "told", "tasks": [], "outcomes": [{ "id": "o", "after": ["x"] }] """, "no task"),
            new(""" "startsWhen": "told", "tasks": [], "outcomes": [{ "id": "o", "when": "gone", "fails": true }] """, "does not fail"),
            new(""" "startsWhen": "told", "tasks": [{ "id": "x", "when": "told" }], "outcomes": [{ "id": "o", "when": "gone" }] """, "optional"),
            new(""" "startsWhen": "told", "tasks": [{ "id": "x", "when": "told", "after": ["y"] }, { "id": "y", "when": "told", "after": ["x"] }], "outcomes": [{ "id": "o", "after": ["x"] }] """, "circle"),
            new(""" "startsWhen": "told", "tasks": [], "outcomes": [{ "id": "o", "when": "gone" }, { "id": "o", "when": "told" }] """, "two"),
            new(""" "startsWhen": false, "tasks": [], "outcomes": [{ "id": "o", "when": "gone" }] """, "never begins"),
            new(""" "startsWhen": "quest_done(b)", "tasks": [], "outcomes": [{ "id": "o", "when": "gone" }] """, "'b'"),
            new(""" "startsWhen": "told", "tasks": [], "outcomes": [{ "id": "o", "when": "gone", "do": [{ "sets": [{ "fact": "speaker.mood", "to": 1 }] }] }] """, "'speaker' is not one of the roles"),
        ]);

    [TestMethod]
    public void QuestGoesOnByFactsAloneAndRewardsOnce()
    {
        Start(Cellar);
        Set("rats_killed", 1);
        Assert.AreEqual("Unknown: key Hidden, rats Hidden 1, flood Hidden", Show());

        Set("told", 1);
        Assert.AreEqual("Active: key Open, rats Hidden 1, flood Hidden", Show());
        Set("herbs", 1);
        Set("herbs", 0);
        Assert.AreEqual("Active: key Done, rats Open 1, flood Open", Show());
        Set("rats_killed", 0);
        Assert.AreEqual("Active: key Done, rats Open 0, flood Open", Show());
        Assert.IsEmpty(_given);

        Set("rats_killed", 4);
        Set("rats_killed", 0);
        Set("flooded", 1);
        Set("gone", 1);
        Assert.AreEqual("Ended cleared: key Done, rats Done 3, flood Dropped", Show());
        Assert.AreSequenceEqual(["cellar cleared 10"], _given);
        Assert.AreEqual(6, _world.View.GetFact(_names["gold"]));
        Assert.AreSequenceEqual(
            [
                "cellar Unknown-Active", "key Hidden-Open", "key Open-Done", "rats Hidden-Open", "flood Hidden-Open",
                "rats Open-Done", "cellar Active-Ended cleared",
            ],
            _told);
    }

    [TestMethod]
    public void AQuestOfARecordComesBackUnderItsIdOfToday()
    {
        Start(Cellar.Replace("\"id\": \"cellar\"", "\"id\": \"cellar\", \"formerIds\": [\"rat_hunt\"]"));
        JsonElement saved = JsonElement.Parse("""[{ "Quest": "rat_hunt", "Task": "key", "IsDone": true, "Outcome": null, "HasFailed": false }]""");

        EntityId keeper = _world.Create(new NewEntity { Record = new EntityRecord { States = new Dictionary<string, RecordedValue> { ["narrative:quests"] = new(saved) } } });
        _world.Step();

        JsonElement now = _world.View.TakeRecord(keeper, new NewEntity())!.States["narrative:quests"].Value;
        Assert.AreEqual("cellar key", $"{now[0].GetProperty("Quest")} {now[0].GetProperty("Task")}");
    }

    [TestMethod]
    public void TheQuestLogCountsAsChangedWhenAQuestDoes()
    {
        Start(Cellar);
        uint Read() => _world.View.GetRevision(_world.View.Entity, _log.Changes);
        uint before = Read();

        // Without the save and load of Set, which begins the numbers anew.
        _world.SetFact(new SetFact(_names["rats_killed"], 1));
        _world.Step();
        uint hidden = Read();
        _world.SetFact(new SetFact(_names["told"], 1));
        _world.Step();

        Assert.AreEqual(before, hidden);
        Assert.AreNotEqual(hidden, Read());
    }

    [TestMethod]
    public void OutcomeDoesWhatItSaysForTheRolesOfTheGame()
    {
        Declare("""
            { "id": "chest", "startsWhen": "told", "tasks": [], "outcomes": [
              { "id": "opened", "when": "flooded", "do": [{ "sets": [{ "fact": "party.mood", "add": 2 }] }, { "sets": [{ "fact": "gold", "add": 1 }] }] }] }
            """);
        Take(new World(_schema, 10, seed: 1));
        _hero = _world.Create(new NewEntity());
        _log.Begin(_world);
        Step();

        Set("told", 1);
        Set("flooded", 1);
        Step();

        Assert.AreEqual((2f, 1f), (_world.View.GetFact(_names["mood"], _hero), _world.View.GetFact(_names["gold"])));
    }

    [TestMethod]
    public void EachThingThatAnOutcomeDoesSeesWhatTheOneBeforeChanged()
    {
        Declare("""
            { "id": "chest", "startsWhen": "told", "tasks": [], "outcomes": [
              { "id": "opened", "when": "flooded", "do": [
                { "sets": [{ "fact": "party.mood", "add": 2 }] }, { "when": "party.mood >= 2", "sets": [{ "fact": "gold", "add": 1 }] }] }] }
            """);
        Take(new World(_schema, 10, seed: 1));
        _hero = _world.Create(new NewEntity());
        _log.Begin(_world);
        Step();

        Set("told", 1);
        Set("flooded", 1);
        Step();

        Assert.AreEqual((2f, 1f), (_world.View.GetFact(_names["mood"], _hero), _world.View.GetFact(_names["gold"])));
    }

    [TestMethod]
    public void ARoleThatNobodyHasIsWarnedOfOnce()
    {
        Start("""
            { "id": "chest", "startsWhen": "told", "tasks": [], "outcomes": [
              { "id": "opened", "when": "flooded", "do": [{ "sets": [{ "fact": "party.mood", "add": 2 }] }, { "sets": [{ "fact": "party.mood", "add": 1 }] }, { "sets": [{ "fact": "gold", "add": 1 }] }] }] }
            """);

        Set("told", 1);
        Set("flooded", 1);
        Step();

        Assert.AreEqual(1f, _world.View.GetFact(_names["gold"]));
        Assert.Contains("party", Assert.ContainsSingle(_warnings));
    }

    [TestMethod]
    public void QuestThatIsOverAsItBeginsIsToldOnce()
    {
        Start(Cellar);
        Set("herbs", 1);
        Set("flooded", 1);
        Set("told", 1);

        Assert.AreSequenceEqual(
            ["key Hidden-Done", "rats Hidden-Open", "flood Hidden-Done", "cellar Unknown-Ended flooded"], _told);
    }

    [TestMethod]
    public void QuestsLeadToEachOtherInOneStepAlsoInACircle()
    {
        Start("""
            { "id": "a", "startsWhen": "told", "tasks": [], "outcomes": [{ "id": "o", "when": "quest_active(a) and gold >= 1", "sets": [{ "fact": "herbs", "to": 1 }] }] },
            { "id": "b", "startsWhen": "herbs == 1", "tasks": [], "outcomes": [{ "id": "o", "when": "quest_done(a)", "sets": [{ "fact": "flooded", "to": true }] }] },
            { "id": "c", "startsWhen": "flooded and not quest_failed(d)", "tasks": [], "outcomes": [{ "id": "o", "when": "quest_done(d)" }] },
            { "id": "d", "startsWhen": "quest_active(c)", "tasks": [], "outcomes": [{ "id": "o", "when": "quest_active(c) and quest_active(d)" }] }
            """);
        _world.SetFact(new SetFact(_names["told"], 1));
        Set("gold", 1);

        Assert.IsTrue(_log.GetViews(_world.View).All(view => view.State == QuestState.Ended), string.Join(", ", _told));
    }

    [TestMethod]
    [DataRow("told and not quest_done(q0)", "gone")]
    [DataRow("told and gold >= 0", "told")]
    public void AnyNumberOfQuestsMovesByOneChange(string startsWhen, string endsWhen)
    {
        Start(string.Join(',', Enumerable.Range(0, 40).Select(index => $$"""
            { "id": "q{{index}}", "startsWhen": "{{startsWhen}}", "tasks": [], "outcomes": [{ "id": "o", "when": "{{endsWhen}}", "sets": [{ "fact": "gold", "add": 1 }] }] }
            """)));
        Set("told", 1);

        Assert.IsTrue(_log.GetViews(_world.View).All(static view => view.State != QuestState.Unknown));
    }

    [TestMethod]
    public void QuestsThatTheLimitOfAChainStopsGoOnSoonAfter()
    {
        Declare(string.Join(',', Enumerable.Range(0, 40).Select(static index => $$"""
            { "id": "q{{index}}", "startsWhen": "{{(index == 0 ? "told" : $"quest_active(q{index - 1})")}}", "tasks": [], "outcomes": [{ "id": "o", "when": "gone" }] }
            """)));
        Take(new World(_schema, 10, seed: 1));
        _log.Begin(_world);
        _world.ThrowsOnRuleError = false;
        _world.SetFact(new SetFact(_names["told"], 1));
        _world.Step();
        Assert.Contains("led to each other", Assert.ContainsSingle(_world.Errors).Exception.Message);
        for (int step = 0; step < 6; step++)
        {
            _world.Step();
        }

        Assert.IsTrue(_log.GetViews(_world.View).All(static view => view.State == QuestState.Active));
    }

    [TestMethod]
    [DoNotParallelize]
    public void AskingForAQuestMakesNothing()
    {
        Start("""{ "id": "a", "startsWhen": "quest_active(a) or quest_done(a) or quest_failed(a) or told", "tasks": [], "outcomes": [{ "id": "o", "when": "gone" }] }""");
        Set("told", 1);
        Condition asks = _log.GetViews(_world.View)[0].Quest.StartsWhen.If!;
        FactScope scope = new(_names, _world.View);

        Assert.AreEqual(0, Allocations.WhenWarm(() => asks.Holds(scope)));
    }

    [TestMethod]
    public void QuestStaysEndedWhenItsRewardsFail()
    {
        Start(Cellar);
        _giverFails = true;
        _world.ThrowsOnRuleError = false;
        _world.SetFact(new SetFact(_names["told"], 1));
        _world.SetFact(new SetFact(_names["herbs"], 1));
        _world.SetFact(new SetFact(_names["rats_killed"], 3));
        _world.Step();

        Assert.ContainsSingle(_world.Errors);
        Assert.AreEqual(0, _world.View.GetFact(_names["flooded"]));
        Assert.AreEqual(6, _world.View.GetFact(_names["gold"]));
        Assert.AreEqual(QuestState.Ended, _log.GetViews(_world.View)[0].State);
        _giverFails = false;
        Set("herbs", 2);
        Assert.IsEmpty(_given);
    }

    [TestMethod]
    public void WhatTellsNobodyIsLookedAtTwiceASecond()
    {
        Start("""{ "id": "a", "startsWhen": "told", "tasks": [], "outcomes": [{ "id": "dawn", "when": "hour > 20" }] }""");
        Set("told", 1);
        _hour = 21;
        for (int step = 0; step < 5; step++)
        {
            Step();
        }

        Assert.AreEqual("Ended dawn: ", Show());
    }

    [TestMethod]
    public void SaveFollowsWhatHasChangedInTheContent()
    {
        Start(Cellar + """, { "id": "old", "startsWhen": "told", "tasks": [], "outcomes": [{ "id": "o", "when": "gone" }] }, """
            + """{ "id": "over", "startsWhen": "told", "tasks": [], "outcomes": [{ "id": "o", "when": "told" }] }""");
        Set("told", 1);
        byte[] save = Save();

        Declare("""
            { "id": "cellar", "startsWhen": "told", "tasks": [{ "id": "new", "when": "flooded" }], "outcomes": [{ "id": "o", "after": ["new"] }] },
            { "id": "Over", "startsWhen": "told", "tasks": [], "outcomes": [{ "id": "other", "when": "gone" }] }
            """);
        _world = World.Load(_schema, save);
        _log.Begin(_world);
        _world.Step();

        Assert.HasCount(3, _world.LoadProblems);
        Assert.AreEqual("Active: new Open", Show());
        Assert.AreEqual(QuestState.Ended, _log.GetViews(_world.View)[1].State);
    }

    [TestMethod]
    [DataRow("speaker")]
    [DataRow("owner")]
    public void FactsOfActorsAndRewardsThatNobodyGivesAreProblems(string role)
    {
        IReadOnlyList<ContentProblem> problems = Load(
            $$"""
            [{ "id": "a", "startsWhen": "{{role}}.mood > 1", "tasks": [], "outcomes": [
              { "id": "o", "when": "gone", "rewards": [{ "kind": "coins", "amount": 1 }] }] }]
            """,
            givesRewards: false);

        Assert.HasCount(2, problems);
        Assert.IsTrue(problems.All(problem => problem.Path == "quests/all.json" && problem.Line == 1));
    }

    [TestMethod]
    public void OpenTasksLeadToWhereTheirThingsArrivalsAndRolesAreNow()
    {
        Start("""
            { "id": "cellar", "startsWhen": "told",
              "tasks": [
                { "id": "key", "when": "herbs >= 1", "at": ["party", "gate", "cellar_foot"] },
                { "id": "rats", "after": ["key"], "count": "rats_killed", "to": 3, "at": ["cellar_foot"] },
                { "id": "flood", "after": ["key"], "when": "flooded" }
              ],
              "outcomes": [{ "id": "cleared", "after": ["rats", "flood"] }, { "id": "late", "when": "gone", "fails": true }] }
            """);
        _levels.Create(_world, "west");
        _hero = _world.Create(new NewEntity { Body = new CylinderShape(0.3f, 1.8f), Place = new NavigationPlace(new(1, 0, 1)) });
        Assert.AreEqual("", Lead());

        Set("told", 1);
        Assert.AreEqual("key party 1 0 1, key gate 4 0 4, key cellar_foot 9 0 9 west", Lead());
        _world.PutBodies([new BodyPlacement(_hero, new NavigationPlace(new(2, 0, 3)))]);
        _world.Remove(_world.View.TryFind(new("gate"), out EntityId gate) ? gate : default);
        Step();
        Assert.AreEqual("key party 2 0 3, key cellar_foot 9 0 9 west", Lead());

        Set("herbs", 1);
        Assert.AreEqual("rats cellar_foot 9 0 9 west", Lead());
        Set("gone", 1);
        Assert.AreEqual("", Lead());

        string Lead()
        {
            List<QuestPlace> found = [];
            _log.FindPlaces(_world.View, found);
            return string.Join(", ", found.Select(one => $"{one.Task.Id} {one.Place.Name} {one.Place.At.X} {one.Place.At.Y} {one.Place.At.Z} {one.Place.Region}".Trim()));
        }
    }

    [TestMethod]
    public void ATaskCannotLeadToWhatIsUnknownOrMeansTwo()
    {
        IReadOnlyList<ContentProblem> problems = Load("""
            [{ "id": "a", "startsWhen": "told", "tasks": [{ "id": "x", "when": "gone", "at": ["gate", "nowhere", "well"] }], "outcomes": [{ "id": "o", "after": ["x"] }] }]
            """);

        Assert.AreSequenceEqual(
            ["$[0].tasks[0].at[1] 'nowhere' is not a thing of a level or an arrival.", "$[0].tasks[0].at[2] 'well' is both a thing of a level and an arrival, so nobody knows which is meant."],
            problems.Select(static problem => $"{problem.JsonPath} {problem.Message}"));
    }

    private IReadOnlyList<ContentProblem> Load(string quests, bool givesRewards = true)
    {
        const string Box = "\"volume\": { \"shape\": { \"kind\": \"box\", \"size\": [1, 1, 1], \"facing\": 0 } }";
        GameSetup setup = new(new MemoryContentFiles
        {
            ["facts/all.json"] = Facts,
            ["quests/all.json"] = quests,
            ["pieces/west.json"] = """[{ "id": "hall", "min": [0, 0, 0], "max": [16, 6, 16] }]""",
            ["levels/west.json"] = $$"""[{ "id": "gate", "at": [4, 0, 4], {{Box}} }, { "id": "well", "at": [6, 0, 6], {{Box}} }]""",
            ["arrivals/west.json"] = """[{ "id": "cellar_foot", "at": [9, 0, 9] }, { "id": "well", "at": [6, 0, 6] }]""",
        });
        setup.Rules.AddVolumes(new VolumeOptions());
        setup.Facts.AddRole("speaker");
        setup.Facts.AddName(new GameName("hour", FormulaType.Number, _ => _hour));
        setup.Content.AddVariant<QuestReward, Coins>("coins");
        Arrivals arrivals = setup.AddArrivals(setup.AddPieces());
        _levels = setup.AddLevels();
        _log = setup.AddQuests<Quest>(new QuestOptions
        {
            GiveRewards = givesRewards ? Give : null,
            Roles = [new QuestRole("party", _ => _hero)],
            Places = new NamedPlaces(_levels, arrivals),
        });
        _names = setup.Facts;
        return setup.TryBuild(out _schema!, out IReadOnlyList<ContentProblem> problems) ? [] : problems;
    }

    private void Declare(string quests)
    {
        IReadOnlyList<ContentProblem> problems = Load($"[{quests}]");
        Assert.IsEmpty(problems, string.Join('\n', problems));
    }

    private void Start(string quests)
    {
        Declare(quests);
        Take(new World(_schema, 10, seed: 1));
        _log.Begin(_world);
        Step();
    }

    private void Give(RuleContext rule, QuestDefinition quest, QuestOutcome outcome)
    {
        rule.SetFact(new SetFact(_names["flooded"], 1));
        if (_giverFails)
        {
            throw new InvalidOperationException("The bag is full.");
        }
        _given.AddRange(outcome.Rewards.Cast<Coins>().Select(coins => $"{quest.Id} {outcome.Id} {coins.Amount}"));
    }

    private void Take(World world)
    {
        _world = world;
        _world.ThrowsOnRuleError = true;
        _world.Events.Listen<QuestChanged>(told => _told.Add($"{told.Event.Quest.Id} {told.Event.Before}-{told.Event.After} {told.Event.Outcome?.Id}".Trim()));
        _world.Events.Listen<QuestTaskChanged>(told => _told.Add($"{told.Event.Task.Id} {told.Event.Before}-{told.Event.After}"));
    }

    private void Set(string fact, float value)
    {
        _world.SetFact(new SetFact(_names[fact], value));
        Step();
    }

    // Saves and loads the world after each step.
    private void Step()
    {
        _world.Step();
        _world.Events.Deliver();
        Take(World.Load(_schema, Save(), logger: new Warnings(_warnings)));
        _log.Begin(_world);
    }

    private string Show()
    {
        QuestView view = _log.GetViews(_world.View)[0];
        return $"{view.State} {view.Outcome?.Id}".Trim() + ": " + string.Join(", ", view.Tasks.Select(task =>
            $"{task.Task.Id} {task.State}" + (task.Task.Count is null ? "" : $" {task.Count}")));
    }

    private byte[] Save()
    {
        StateSnapshot snapshot = _world.CreateSnapshot();
        _world.CopyTo(snapshot);
        using MemoryStream json = new();
        using (Utf8JsonWriter writer = new(json))
        {
            snapshot.Write(writer);
        }
        return json.ToArray();
    }
}
