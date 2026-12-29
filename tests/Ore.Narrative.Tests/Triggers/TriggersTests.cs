// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.


using System.Globalization;
using System.Numerics;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using Ore.Content;
using Ore.Content.Formulas;
using Ore.Content.Tests;
using Ore.Narrative.Triggers;
using Ore.Navigation;
using Ore.Physics.Shapes;
using Ore.Simulation;
using Ore.Simulation.Actors;
using Ore.Simulation.Amounts;
using Ore.Simulation.Combat;
using Ore.Simulation.Commands;
using Ore.Simulation.Definitions;
using Ore.Simulation.Facts;
using Ore.Simulation.Items;
using Ore.Simulation.Movement;
using Ore.Simulation.Orders;
using Ore.Simulation.Rules;
using Ore.Simulation.Saves;
using Ore.Simulation.Setup;
using Ore.Simulation.Spawning;
using Ore.Simulation.State;
using Ore.Simulation.Statuses;
using Ore.Simulation.Things;
using Ore.Simulation.Triggers;
using Ore.Simulation.Volumes;

namespace Ore.Narrative.Tests.Triggers;

[TestClass]
public sealed class TriggersTests
{
    private const int TicksPerSecond = 10;

    private readonly record struct Said(EntityId World, string Text, EntityId Who);

    private sealed record Burning : RuleParameters;

    private sealed class BurningRule : Rule<Burning>;

    // Commands, as a trigger gives them. What is refused is noted with its kind.
    private sealed record Orders(string Command) : RuleParameters;

    private sealed class OrdersRule(TriggersTests test, GameCommands commands) : Rule<Orders>, IReactTo<Attached>, ICommandGiver
    {
        private readonly TriggersTests _test = test;
        private readonly GameCommands _commands = commands;

        public void React(RuleContext rule, in Attached happened)
        {
            string[] words = Parameters(rule).Command.Split(' ');
            Assert.IsTrue(_commands.TryRead(words[0], words[1..], out PreparedCommand? command, out string? problem), problem);
            Assert.IsTrue(command.CanStart(new FactScope(_test._names, rule.World)));
            command.Start(rule, new FactScope(_test._names, rule.World), this);
            rule.End();
        }

        public void Follow<TOutcome>(Request<TOutcome> request)
            where TOutcome : struct => request.IfRefused(Report);

        public void FollowRule(RuleContext rule, in Attach attach) => Follow(rule.Attach(attach, out _));

        public void Report(RuleContext rule, Refusal why) => _test._refused.Add($"{why.Kind}");
    }

    private sealed class Hundred : Value<FullLife>
    {
        protected override void Describe(in FullLife question, QuestionScope scope) => scope.AddTarget(question.Of);

        protected override double GetBase(in FullLife question, WorldView world) => 100;
    }

    private readonly List<string> _told = [];
    private readonly List<string> _errors = [];
    private readonly List<string> _refused = [];
    private float _hour = 8;
    // Closes the ground within the volume of the hole.
    private static readonly NavigationObstacle InTheHole = new(new(-60, 0, 0), new(2, 2, 2), 0);

    private bool _hasGround;
    private float _captainStands = 80;
    private float _farPlateStands = 50;
    private FactNames _names = null!;
    private EntityDefinitions _entities = null!;
    private Life _life = null!;
    private TellOperation<UseRefused> _refuse = null!;
    private LevelTriggers _triggers = null!;
    private Levels _levels = null!;
    private RuleSchema _schema = null!;
    private World _world = null!;
    private EntityId _hero;
    private EntityId _thief;
    private EntityId _captain;
    private EntityId _lever;

    [TestMethod]
    public void WrongTriggerIsAProblemWithItsLine() =>
        WrongRecords.AssertEachIsAProblem("triggers/all.json", records => Declare(records),
        [
            new(""" "do": [] """, "needs 'when'"),
            new(""" "when": "ready" """, "does nothing"),
            new(""" "when": "ready", "repeats": true, "do": [{ "command": "say", "text": "x" }] """, "needs a 'cooldown'"),
            new(""" "when": "ready", "delay": 2, "cooldown": 1, "do": [{ "command": "say", "text": "x" }] """, "not shorter than the 'delay'"),
            new(""" "on": [{ "entered": "captain" }], "do": [{ "command": "say", "text": "x" }] """, "not a volume"),
            new(""" "on": [{ "struck": "plate" }], "do": [{ "command": "say", "text": "x" }] """, "'plate' is a volume"),
            new(""" "on": [{ "spawned": "lever" }], "do": [{ "command": "say", "text": "x" }] """, "'lever' is no spawner"),
            new(""" "on": [{ "spawnedDied": "lever" }], "do": [{ "command": "say", "text": "x" }] """, "'lever' is no spawner"),
            new(""" "on": [{ "cleared": "lever" }], "do": [{ "command": "say", "text": "x" }] """, "'lever' is no spawner"),
            new(""" "on": [{ "taken": "lever" }], "do": [{ "command": "say", "text": "x" }] """, "'lever' is no item"),
            new(""" "on": [{ "died": "captian" }], "do": [{ "command": "say", "text": "x" }] """, "'captian'"),
            new(""" "on": [{ "died": "captain", "signal": "lever" }], "do": [{ "command": "say", "text": "x" }] """, "It needs one of"),
            new(""" "on": [{ "signal": "levr" }], "do": [{ "command": "say", "text": "x" }] """, "no trigger 'levr'"),
            new(""" "id": "lever", "when": "ready", "do": [{ "command": "say", "text": "x" }] """, "two meanings"),
            new(""" "on": [{ "inside": "plate", "who": "crew" }], "do": [{ "command": "say", "text": "x" }] """, "'crew'"),
            new(""" "on": [{ "signal": "lever", "who": "party" }], "do": [{ "command": "say", "text": "x" }] """, "'who'"),
            new(""" "on": [{ "entered": "plate", "reasons": "died" }], "do": [{ "command": "say", "text": "x" }] """, "Only 'left' has 'reasons'"),
            new(""" "when": "ready", "do": [{ "command": "sing" }] """, "no command 'sing'"),
            new(""" "when": "ready", "do": [{ "command": "say" }] """, "needs 'text'"),
            new(""" "when": "ready", "do": [{ "command": "say", "text": "x", "loud": 1 }] """, "has no 'loud'"),
            new(""" "when": "ready", "do": [{ "command": "turn_off", "trigger": "b" }] """, "'b' is not a known"),
            new(""" "when": "ready", "do": [{ "command": "greet", "who": "activator" }] """, "Nobody sets this trigger off"),
            new(""" "when": "ready", "do": [{ "command": "drop_loot", "table": "thugs", "at": "lever" }] """, "'thugs' is not a loot table that gives only items"),
            new(""" "on": [{ "cleared": "hole" }], "do": [{ "command": "greet", "who": "activator" }] """, "Nobody sets this trigger off"),
            new(""" "on": [{ "signal": "lever" }], "do": [{ "command": "greet", "who": "speaker" }] """, "'speaker'"),
            new(""" "on": [{ "signal": "lever" }], "do": [{ "command": "greet", "who": "held" }] """, "'held'"),
            new(""" "on": [{ "signal": "lever" }], "when": "speaker.mood > 1", "do": [{ "command": "say", "text": "x" }] """, "'speaker'"),
            new(""" "on": [{ "signal": "lever" }], "when": "behind", "do": [{ "command": "say", "text": "x" }] """, "'source'"),
            new(""" "on": [{ "signal": "lever" }], "when": "owner.mood > 1", "do": [{ "command": "say", "text": "x" }] """, "has no owner"),
            new(""" "on": [{ "signal": "lever" }], "do": [{ "attach": { "rule": "burning" }, "to": "cook" }] """, "'cook'"),
            new(""" "when": "ready", "do": [{ "sets": [{ "fact": "coins", "add": 1 }], "loud": 1 }] """, "An action has one of"),
        ]);

    [TestMethod]
    public void PlateActsOnWhoeverEntersAndHasACooldown()
    {
        Start("""{ "id": "plate_hurts", "on": [{ "entered": "plate" }], "cooldown": 1, "do": [{ "command": "greet", "who": "activator" }] }""");
        Put(_hero, 0);
        AssertTold("hello hero");
        Put(_thief, 0);
        Run(15);
        AssertTold();

        Put(_thief, 30);
        Put(_thief, 0);
        AssertTold("hello thief");
    }

    [TestMethod]
    public void WhoeverIsThereFromTheStartDoesNotEnterAlsoAfterAPausedStep()
    {
        Assert.IsEmpty(Declare("""{ "id": "plate_hurts", "on": [{ "entered": "plate" }], "do": [{ "command": "greet", "who": "activator" }] }"""));
        World world = new(_schema, TicksPerSecond, seed: 1);
        _hero = CreateAt(world, 0);
        _levels.Create(world, "cave");
        Take(world);
        _world.StepPaused();
        Run(3);
        AssertTold();
    }

    [TestMethod]
    public void EachWhoLeavesIsToldOfForTheReasonsThatCount()
    {
        Start("""
            { "id": "out", "on": [{ "left": "plate" }], "do": [{ "command": "greet", "who": "activator" }] },
            { "id": "out_of_party", "on": [{ "left": "plate", "who": "party" }], "do": [{ "command": "say", "text": "party" }] },
            { "id": "taken", "on": [{ "left": "plate", "reasons": ["died", "turnedOff"] }], "do": [{ "command": "greet", "who": "activator" }, { "command": "say", "text": "taken" }] },
            { "id": "z_empty", "on": [{ "empty": "plate" }], "do": [{ "command": "say", "text": "empty" }] }
            """);
        AssertTold("empty");
        Put(_hero, 0);
        Put(_thief, 0);
        Put(_captain, 0);
        AssertTold();
        _world.PutBodies([new BodyPlacement(_hero, new NavigationPlace(new Vector3(30, 0, 0))), new BodyPlacement(_thief, new NavigationPlace(new Vector3(-30, 0, 0)))]);
        Step();
        Assert.AreEquivalent(["hello hero", "party", "hello thief"], _told);
        _told.Clear();

        _world.Request(_life.Kill, new Kill(_captain));
        Step();
        AssertTold("hello captain", "taken", "empty");
        Put(_hero, 0);
        Assert.IsTrue(_world.View.TryFind(new("plate"), out EntityId plate));
        _world.ChangeVolume(new ChangeVolume(plate) { IsOff = true });
        Step();
        AssertTold("hello hero", "taken");
        _world.ChangeVolume(new ChangeVolume(plate) { IsOff = false });
        Step();
        _world.Remove(_hero);
        Step();
        AssertTold("empty");
    }

    [TestMethod]
    public void EachWhoIsInsideAsATriggerBeginsOrIsTurnedOnIsToldOfOnce()
    {
        _captainStands = 0;
        Assert.IsEmpty(Declare("""
            { "id": "a", "on": [{ "foundInside": "plate" }], "do": [{ "command": "greet", "who": "activator" }] },
            { "id": "b", "on": [{ "foundInside": "plate", "who": "party" }], "startsOff": true, "do": [{ "command": "say", "text": "party" }] }
            """));
        World world = new(_schema, TicksPerSecond, seed: 1);
        _hero = CreateAt(world, 0);
        _thief = CreateAt(world, 30);
        _levels.Create(world, "cave");
        Take(world);
        Run(3);
        AssertTold("hello hero", "hello captain");
        Put(_thief, 0);
        AssertTold();

        foreach (string trigger in (string[])["a", "b"])
        {
            Turn(trigger, isOff: true);
            Turn(trigger, isOff: false);
            Turn(trigger, isOff: false);
        }
        AssertTold("hello hero", "hello thief", "hello captain", "party");

        void Turn(string trigger, bool isOff)
        {
            _world.Request(_triggers.Turn, new TriggerTurned(_world.Entity, new(trigger), isOff));
            Step();
        }
    }

    // The hero comes before the captain.
    [TestMethod]
    [DataRow(""" "foundInside": "plate" """, """ "when": "coins < 1", "sets": [{ "fact": "coins", "add": 1 }], """, """ "command": "say", "text": "x" """)]
    [DataRow(""" "foundInside": "plate" """, "", """ "command": "kill", "who": "captain" """)]
    [DataRow(""" "left": "plate", "reasons": "turnedOff" """, """ "when": "coins < 1", "sets": [{ "fact": "coins", "add": 1 }], """, """ "command": "say", "text": "x" """)]
    [DataRow(""" "left": "plate", "reasons": "removed" """, "", """ "command": "turn_off", "trigger": "a" """)]
    public void OfSeveralAtOnceTheNextComesAfterAllThatWasDoneForTheOneBefore(string cause, string settings, string action)
    {
        _captainStands = 0;
        Start($$"""{ "id": "a", "on": [{ {{cause}} }], "startsOff": true, {{settings}} "do": [{ "command": "greet", "who": "activator" }, { {{action}} }] }""");
        Put(_hero, 0);
        _world.Request(_triggers.Turn, new TriggerTurned(_world.Entity, new("a"), IsOff: false));
        Step();
        Assert.IsTrue(_world.View.TryFind(new("plate"), out EntityId plate));
        if (cause.Contains("removed", StringComparison.Ordinal))
        {
            _world.Remove(plate);
        }
        else
        {
            _world.ChangeVolume(new ChangeVolume(plate) { IsOff = true });
        }
        Run(2);

        Assert.AreSequenceEqual(["hello hero"], _told.Where(static told => told != "x"));
        Assert.IsEmpty(_errors);
    }

    // The second one is turned on in the step in which the far plate gets empty, before it has looked at that itself.
    [TestMethod]
    public void EachWhoIsInsideSetsItOffAlsoIfAnotherPlaceHasToBeEmpty()
    {
        _captainStands = 0;
        Assert.IsEmpty(Declare("""
            { "id": "a", "on": [{ "foundInside": "plate" }, { "empty": "far_plate" }], "do": [{ "command": "greet", "who": "activator" }] },
            { "id": "b", "on": [{ "empty": "far_plate" }, { "left": "far_plate" }], "do": [{ "command": "turn_on", "trigger": "c" }] },
            { "id": "c", "on": [{ "foundInside": "plate" }, { "empty": "far_plate" }], "startsOff": true, "do": [{ "command": "greet", "who": "activator" }] }
            """));
        World world = new(_schema, TicksPerSecond, seed: 1);
        _hero = CreateAt(world, 0);
        _thief = CreateAt(world, 30);
        _levels.Create(world, "cave");
        Take(world);
        Run(3);
        AssertTold("hello hero", "hello captain");

        Put(_thief, 50);
        AssertTold();
        Put(_thief, 30);
        Run(3);
        AssertTold("hello hero", "hello captain");
    }

    [TestMethod]
    public void NothingSetsItOffAgainBeforeItHasDoneEverything()
    {
        Start("""
            { "id": "once", "on": [{ "inside": "plate" }], "when": "coins < 5", "delay": 1, "cooldown": 1, "repeats": true, "sets": [{ "fact": "coins", "add": 1 }],
              "do": [{ "command": "say", "text": "x" }, { "command": "turn_off", "trigger": "once" }] }
            """);
        Put(_hero, 0);
        Run(40);
        AssertTold("x");
    }

    [TestMethod]
    public void EverythingIsNeededInAnyOrderAndCountsOnlyWhileTheConditionHolds()
    {
        Start("""
            { "id": "ambush", "on": [{ "inside": ["plate", "far_plate"] }, { "signal": "lever" }], "when": "ready", "times": 1, "delay": 1,
              "do": [{ "command": "say", "text": "archers" }] }
            """);
        Pull(_hero);
        Set("ready", 1);
        Put(_hero, 50);
        Run(20);
        AssertTold();
        Put(_hero, 30);
        Pull(_thief);
        Run(20);
        AssertTold();

        Put(_hero, 50);
        Run(8);
        AssertTold();
        Run(2);
        AssertTold("archers");
        Pull(_hero);
        Run(20);
        AssertTold();
    }

    [TestMethod]
    public void ActivatorIsWhoeverMadeTheLastThingHappenAndOtherwiseSomebodyInside()
    {
        Start("""{ "id": "a", "on": [{ "inside": "plate" }, { "signal": "lever" }], "do": [{ "command": "greet", "who": "activator" }] }""");
        Put(_hero, 0);
        Pull(_thief);
        AssertTold("hello thief");

        Put(_hero, 30);
        Pull(_thief);
        Put(_hero, 0);
        AssertTold("hello hero");
    }

    [TestMethod]
    public void AStatusThatSomebodyGetsWhileTheyAreInsideSetsItOff()
    {
        Start("""
            { "id": "a", "on": [{ "inside": "plate" }], "when": "activator.has_status(blessing)", "times": 1,
              "do": [{ "command": "greet", "who": "activator" }, { "command": "end_status", "who": "activator", "status": "blessing" }] },
            { "id": "b", "on": [{ "signal": "lever" }], "do": [{ "command": "give_status", "who": "activator", "status": "might" }] }
            """);
        Put(_hero, 0);
        AssertTold();
        Pull(_hero);
        Assert.IsTrue(GameStatuses.Has(_world.View, _hero, new("might")));
        Run(6);
        AssertTold("hello hero");
        Assert.IsFalse(GameStatuses.Has(_world.View, _hero, new("might")));
    }

    [TestMethod]
    public void OnlyThoseForWhomItIsMeantSetItOff()
    {
        Start("""
            { "id": "a", "on": [{ "inside": "plate", "who": "party" }], "times": 1, "do": [{ "command": "greet", "who": "activator" }] },
            { "id": "b", "on": [{ "entered": "plate", "who": "party" }], "times": 1, "do": [{ "command": "greet", "who": "activator" }] },
            { "id": "c", "on": [{ "empty": "plate", "who": "party" }], "do": [{ "command": "say", "text": "nobody" }] }
            """);
        AssertTold("nobody");
        Put(_thief, 0);
        AssertTold();
        Put(_hero, 0);
        Assert.AreSequenceEqual(["hello hero", "hello hero"], _told);
        _told.Clear();
        Put(_hero, 30);
        AssertTold("nobody");
    }

    [TestMethod]
    public void GuardSpeaksUpWhenSomebodyCannotUseAThing()
    {
        Start("""{ "id": "a", "on": [{ "refused": "lever" }], "do": [{ "command": "greet", "who": "activator" }] }""");
        _world.Request(_refuse, new UseRefused(_thief, _lever, new Refusal("it is locked")));
        Step();
        AssertTold("hello thief");
    }

    [TestMethod]
    public void AnItemIsTakenOnlyFromTheGroundAlsoInPartAndIfItIsGoneAtOnce()
    {
        Start("""{ "id": "a", "on": [{ "taken": "idol" }], "do": [{ "command": "greet", "who": "activator" }] }""");
        Assert.IsTrue(_world.View.TryFind(new("idol"), out EntityId idol));
        Move(new ItemMove(idol, default, _hero) { Count = 1 }, by: _thief);
        AssertTold("hello thief");
        Move(new ItemMove(idol, default, _hero));
        AssertTold("hello hero");
        Move(new ItemMove(idol, _hero, _thief));
        Move(new ItemMove(idol, _thief, default) { Place = new NavigationPlace(new Vector3(20, 0, 0)) });
        AssertTold();

        Move(new ItemMove(idol, default, _captain));
        Assert.IsFalse(_world.View.Exists(idol), "it has become an amount");
        AssertTold("hello captain");

        void Move(ItemMove move, EntityId by = default)
        {
            _world.MoveItems(new MoveItems([move]) { By = by });
            Step();
        }
    }

    [TestMethod]
    public void APileThatIsTakenIntoAnotherCountsAndOnlyWhatIsLeftOfItKeepsItsName()
    {
        const string Taken = """{ "id": "a", "on": [{ "taken": "idol" }], "do": [{ "command": "greet", "who": "activator" }] }""";
        Start(Taken);
        (EntityId idol, EntityId pile) = (Find(), Make(new NewItem(_hero) { Count = 3 }));
        Move(new ItemMove(idol, default, _hero) { Into = pile });
        AssertTold("hello hero");
        Assert.AreEqual((5, 1, idol), (_world.View.GetCount(pile), _world.View.GetCount(idol), Find()));

        Move(new ItemMove(pile, _hero, _hero) { Count = 2 }, new ItemMove(idol, default, _hero) { Joins = true });
        AssertTold("hello hero");
        Assert.IsFalse(_world.View.TryFind(new("idol"), out _));

        // Its name ends in the same request in which it is taken.
        Start(Taken);
        idol = Find();
        Move(new ItemMove(idol, default, _hero) { Joins = true }, new ItemMove(Make(new NewItem(new NavigationPlace(default))), default, _hero) { Joins = true });
        AssertTold("hello hero");
        Assert.AreEqual((4, false), (_world.View.GetCount(idol), _world.View.TryFind(new("idol"), out _)));

        EntityId Find() => _world.View.TryFind(new("idol"), out EntityId found) ? found : default;

        EntityId Make(NewItem item)
        {
            EntityId made = _world.Create(_entities.Make(new DefinitionId("idol")) with { Item = item });
            Step();
            return made;
        }

        void Move(params ItemMove[] moves)
        {
            _world.MoveItems(new MoveItems(moves));
            Step();
        }
    }

    [TestMethod]
    public void TriggersHearEachOtherAndCanBeTurnedOffAndOn()
    {
        Start("""
            { "id": "gate", "on": [{ "signal": "lever" }, { "died": "captain" }], "do": [{ "command": "say", "text": "opens" }] },
            { "id": "second", "on": [{ "signal": "gate" }], "startsOff": true, "do": [{ "command": "greet", "who": "activator" }] },
            { "id": "switch", "when": "ready", "do": [{ "command": "turn_on", "trigger": "second" }, { "command": "turn_off", "trigger": "gate" }] }
            """);
        Pull(_hero);
        _world.Request(_life.Kill, new Kill(_captain, _thief));
        Step();
        AssertTold("opens");

        Set("ready", 1);
        Pull(_hero);
        AssertTold();
        _world.Request(_triggers.Turn, new TriggerTurned(_world.Entity, new("gate"), IsOff: false));
        _world.Request(_life.Revive, new Revive(_captain, 1));
        Step();
        _world.Request(_life.Kill, new Kill(_captain, _thief));
        Step();
        AssertTold();
        Pull(_hero);
        AssertTold("opens", "hello hero");
    }

    [TestMethod]
    [DataRow("\"cooldown\": 1", 1)]
    [DataRow("\"cooldown\": 1, \"repeats\": true", 3)]
    [DataRow("\"cooldown\": 1, \"repeats\": true, \"delay\": 1", 2)]
    public void OneThatRepeatsFiresAgainForWhoeverStays(string settings, int times)
    {
        Start($$"""{ "id": "a", "on": [{ "inside": "plate" }], {{settings}}, "do": [{ "command": "say", "text": "x" }] }""");
        Put(_hero, 0);
        Run(25);

        Assert.HasCount(times, _told);
    }

    [TestMethod]
    [DataRow("entered")]
    [DataRow("inside")]
    public void TripwireThinnerThanAStepIsNotMissed(string cause)
    {
        Start($$"""{ "id": "a", "on": [{ "{{cause}}": "wire" }], "do": [{ "command": "greet", "who": "activator" }] }""");

        // 2 m in each step, through 1 cm.
        _world.Attach(_hero, new Fling(MathF.PI / 2, 20, 0.5f));
        Run(10);

        Assert.IsGreaterThan(35, _world.View.GetPlace(_hero).Position.X);
        AssertTold("hello hero");
    }

    [TestMethod]
    public void PlaceIsNotLeftByWalkingFromOneOfItsVolumesToTheNext()
    {
        _farPlateStands = 4;
        Start("""
            { "id": "a", "on": [{ "inside": ["plate", "far_plate"] }], "do": [{ "command": "greet", "who": "activator" }] },
            { "id": "b", "on": [{ "empty": ["plate", "far_plate"] }], "do": [{ "command": "say", "text": "empty" }] }
            """, plateWidth: 4);
        _told.Clear();
        Put(_hero, 0);
        AssertTold("hello hero");

        _world.Attach(_hero, new Fling(MathF.PI / 2, 3, 0.1f));
        Run(3);
        Assert.IsGreaterThan(2.5f, _world.View.GetPlace(_hero).Position.X);
        AssertTold();
        Put(_hero, 30);
        AssertTold("empty");
    }

    [TestMethod]
    public void PlaceIsNotEmptyWhenSomebodyComesAsAnotherLeaves()
    {
        Start("""
            { "id": "a", "on": [{ "inside": "plate" }], "do": [{ "command": "greet", "who": "activator" }] },
            { "id": "b", "on": [{ "empty": "plate" }], "do": [{ "command": "say", "text": "empty" }] }
            """);
        _told.Clear();
        Put(_hero, 0);
        AssertTold("hello hero");

        _world.PutBodies([new(_hero, new NavigationPlace(new Vector3(30, 0, 0))), new(_thief, new NavigationPlace(Vector3.Zero))]);
        Run(2);
        AssertTold();
    }

    [TestMethod]
    public void WhoeverIsThereFromTheStartIsInsideAndHasNotEntered()
    {
        _captainStands = 50;
        Start("""
            { "id": "a", "on": [{ "inside": "far_plate" }], "do": [{ "command": "greet", "who": "activator" }] },
            { "id": "b", "on": [{ "entered": "far_plate" }], "do": [{ "command": "say", "text": "entered" }] },
            { "id": "c", "on": [{ "empty": "far_plate" }], "do": [{ "command": "say", "text": "empty" }] }
            """);
        Run(3);
        AssertTold("hello captain");

        Put(_captain, 80);
        AssertTold("empty");
    }

    [TestMethod]
    public void WhatNeedsAnActivatorWhoIsGoneIsLeftOut()
    {
        Start("""
            { "id": "a", "on": [{ "signal": "lever" }], "delay": 1, "sets": [{ "fact": "activator.mood", "to": 1 }, { "fact": "ready", "to": true }],
              "do": [{ "command": "greet", "who": "activator" }, { "attach": { "rule": "burning" }, "to": "activator" }, { "command": "say", "text": "on" }] }
            """);
        Pull(_hero);
        _world.Remove(_hero);
        Run(12);

        AssertTold("on");
        Assert.AreEqual(1, _world.View.GetFact(_names["ready"]));
    }

    [TestMethod]
    public void EachActionSeesWhatCameBeforeAndOneThatIsRefusedStopsNothing()
    {
        Start("""
            { "id": "a", "on": [{ "signal": "lever" }], "sets": [{ "fact": "coins", "add": 2 }],
              "do": [{ "command": "count" }, { "command": "kill", "who": "lever" }, { "attach": { "rule": "burning" }, "to": "captain" },
                     { "sets": [{ "fact": "coins", "add": 3 }], "when": "coins < 3" }, { "sets": [{ "fact": "coins", "add": 9 }], "when": "coins < 3" },
                     { "sets": [{ "fact": "coins", "add": 9 }], "chance": 0 }, { "command": "count", "chance": 1 }] }
            """);
        Pull(_hero);

        AssertTold("2 coins", "5 coins");
        Assert.Contains("'a'", Assert.ContainsSingle(_errors));
        List<EntityId> rules = [];
        _world.View.FindRules(_captain, rules);
        Assert.IsInstanceOfType<Burning>(_world.View.GetParameters(Assert.ContainsSingle(rules)));
        Assert.AreEqual(default, _world.View.GetSource(rules[0]));
    }

    [TestMethod]
    public void WhatATriggerLeadsToIsDoneBeforeTheNextOneAlsoInTheFirstStep()
    {
        Start("""
            { "id": "a", "on": [{ "empty": "plate" }], "do": [{ "command": "say", "text": "a" }, { "command": "turn_off", "trigger": "c" }] },
            { "id": "b", "on": [{ "signal": "a" }], "do": [{ "command": "say", "text": "b" }] },
            { "id": "c", "on": [{ "empty": "plate" }], "do": [{ "command": "say", "text": "c" }] },
            { "id": "t3", "on": [{ "signal": "lever" }], "do": [{ "command": "say", "text": "t3" }, { "command": "turn_off", "trigger": "t7" }] },
            { "id": "t5", "on": [{ "signal": "t3" }], "do": [{ "command": "say", "text": "t5" }] },
            { "id": "t7", "on": [{ "signal": "lever" }], "do": [{ "command": "say", "text": "t7" }] }
            """);
        AssertTold("a", "b");
        Pull(_hero);
        AssertTold("t3", "t5", "t7");
        Pull(_hero);
        AssertTold("t3", "t5");
    }

    [TestMethod]
    public void VolumeWithLifeIsHarmedAndDiesAsAnythingElse()
    {
        Start("""
            { "id": "a", "on": [{ "struck": "door" }], "do": [{ "command": "say", "text": "struck" }] },
            { "id": "b", "on": [{ "harmed": "door" }], "do": [{ "command": "say", "text": "harmed" }] },
            { "id": "c", "on": [{ "died": "door" }], "do": [{ "command": "say", "text": "broken" }] }
            """);
        Assert.IsTrue(_world.View.TryFind(new("door"), out EntityId door));
        _world.Request(_life.Strike, new Strike(door, _hero, new BlowNumbers([new HarmRange(default, 500, 500)])));
        Step();
        AssertTold("struck", "harmed", "broken");
    }

    [TestMethod]
    [DataRow("captain")]
    [DataRow("door")]
    public void WhoeverHasDiedAndWhatIsBrokenIsRemovedAfterADelay(string name)
    {
        Start($$"""{ "id": "bursts", "on": [{ "died": "{{name}}" }], "delay": 1, "do": [{ "command": "remove", "who": "{{name}}" }] }""");
        Assert.IsTrue(_world.View.TryFind(new(name), out EntityId who));
        _world.Request(_life.Kill, new Kill(who));
        Run(9);
        Assert.IsTrue(_world.View.IsDead(who));
        Run(5);
        Assert.IsFalse(_world.View.Exists(who));
    }

    [TestMethod]
    [DataRow("hide captain", "")]
    [DataRow("show captain", "")]
    [DataRow("put captain [70,0,0]", "")]
    [DataRow("end_cooldowns captain all", "")]
    [DataRow("end_status captain might", "")]
    [DataRow("set_fact captain mood 3", "")]
    [DataRow("walk captain [70,0,0] 2", "ore:owner-dead")]
    [DataRow("face captain [70,0,0]", "ore:owner-dead")]
    [DataRow("push captain [70,0,0] 2", "ore:owner-dead")]
    [DataRow("pull captain [70,0,0]", "ore:owner-dead")]
    [DataRow("lift captain 1 1", "ore:owner-dead")]
    [DataRow("drop captain", "ore:owner-dead")]
    [DataRow("jump captain [79,0,0] 1 1", "ore:owner-dead")]
    [DataRow("animate captain wave 1", "ore:owner-dead")]
    [DataRow("fill captain glory", "ore:owner-dead")]
    [DataRow("give_status captain might", "ore:owner-dead")]
    [DataRow("heal captain 5", "ore:dead")]
    public void WhatIsDoneWithTheDeadIsDoneAndWhatTheyWouldDoIsRefused(string command, string refusal)
    {
        Start("""{ "id": "a", "when": "ready", "do": [{ "command": "say", "text": "x" }] }""");
        _world.Attach(_captain, new Hidden());
        _world.Request(_life.Kill, new Kill(_captain));
        Run(2);

        _world.Attach(_world.Entity, new Orders(command));
        Run(2);

        Assert.AreEqual(refusal, string.Join(' ', _refused));
        Assert.IsEmpty(_errors);
        Assert.AreEqual(!command.StartsWith("show", StringComparison.Ordinal), _world.View.IsHidden(_captain));
        Assert.AreEqual(command.StartsWith("put", StringComparison.Ordinal) ? 70 : 80, _world.View.GetPlace(_captain).Position.X);
    }

    [TestMethod]
    public void HarmAndBlowsAreHeardBeforeADeath()
    {
        Start("""
            { "id": "a", "on": [{ "harmed": "captain" }], "do": [{ "command": "say", "text": "harmed" }] },
            { "id": "b", "on": [{ "struck": "captain" }], "do": [{ "command": "greet", "who": "activator" }] },
            { "id": "c", "on": [{ "harmed": "captain" }], "times": 1, "do": [{ "command": "say", "text": "first" }] },
            { "id": "d", "on": [{ "died": "captain" }], "do": [{ "command": "say", "text": "dead" }] }
            """);
        Strike(_captain, 30, hitChance: 0);
        Strike(_thief, 30);
        AssertTold();
        Strike(_captain, 0);
        AssertTold("hello hero");
        Strike(_captain, 30);
        AssertTold("harmed", "hello hero", "first");
        _world.Request(_life.Harm, new Harm(_captain, 10));
        Step();
        AssertTold("harmed");
        _world.Request(_life.Heal, new Heal(_captain, 20));
        Step();
        AssertTold();
        Strike(_captain, 500);
        AssertTold("harmed", "hello hero", "dead");

        void Strike(EntityId target, double harm, double hitChance = 1)
        {
            _world.Request(_life.Strike, new Strike(target, _hero, new BlowNumbers([new HarmRange(default, harm, harm)], hitChance)));
            Step();
        }
    }

    [TestMethod]
    public void OneThatFailsIsNamedAndTheOthersStillAct()
    {
        Start("""
            { "id": "a", "on": [{ "signal": "lever" }], "when": "broken >= 0", "do": [{ "command": "say", "text": "a" }] },
            { "id": "b", "on": [{ "signal": "lever" }], "do": [{ "command": "break" }, { "command": "say", "text": "b" }] },
            { "id": "c", "on": [{ "signal": "lever" }], "do": [{ "command": "say", "text": "c" }] }
            """);
        Pull(_hero);

        AssertTold("b", "c");
        Assert.HasCount(2, _errors, string.Join('\n', _errors));
        Assert.Contains("Trigger = a", _errors[0]);
        Assert.Contains("'b'", _errors[1]);
    }

    [TestMethod]
    [DataRow("""{ "id": "a", "when": "hour > 5", "cooldown": 1, "repeats": true, "do": [{ "command": "say", "text": "x" }] }""")]
    [DataRow("""{ "id": "a", "on": [{ "inside": "plate", "who": "party" }], "cooldown": 1, "repeats": true, "do": [{ "command": "say", "text": "x" }] }""")]
    public void OneThatFailsAsItsCooldownEndsFiresAgainLater(string trigger)
    {
        Start(trigger);
        Put(_hero, 0);
        Run(5);
        _hour = float.NaN;
        Run(20);
        Assert.IsNotEmpty(_errors);
        _told.Clear();
        _hour = 8;
        Run(20);
        Assert.IsNotEmpty(_told);
    }

    [TestMethod]
    public void SomebodyIsHarmedForWhoeverIsNamedOrForNobody()
    {
        Start("""
            { "id": "a", "on": [{ "signal": "lever" }], "times": 1, "do": [{ "command": "harm", "who": "captain", "amount": 30, "kind": "fire" }] },
            { "id": "b", "on": [{ "signal": "a" }], "do": [{ "command": "harm", "who": "captain", "amount": 40, "kind": "fire", "source": "activator" }] }
            """);
        List<(double Lost, EntityId Source, string? Kind)> harmed = [];
        _world.Events.Listen<Harmed>(told => harmed.Add((told.Event.Outcome.LifeLost, told.Event.Outcome.Context.Source, told.Event.Outcome.Parts[0].Kind.Value)));
        Pull(_hero);
        Run(5);

        Assert.AreSequenceEqual([(30, default, "fire"), (60, _hero, "fire")], harmed);
        Assert.Contains("'harm' needs 'amount'", Assert.ContainsSingle(Declare("""{ "id": "a", "on": [{ "signal": "lever" }], "do": [{ "command": "harm", "who": "captain" }] }""")).Message);
    }

    [TestMethod]
    public void SomebodyIsToldToWalkAndToFaceAndIsPut()
    {
        _hasGround = true;
        Start("""
            { "id": "a", "on": [{ "signal": "lever" }], "do": [{ "command": "walk", "who": "captain", "to": [50, 0, 0], "speed": 20 }] },
            { "id": "b", "on": [{ "signal": "a" }], "delay": 3, "do": [{ "command": "face", "who": "captain", "at": [0, 0, 0] }] },
            { "id": "c", "on": [{ "signal": "b" }], "delay": 3, "do": [{ "command": "put", "who": "captain", "at": [5, 0, 0] }] }
            """);
        Pull(_hero);
        Run(28);
        Assert.AreEqual(50, _world.View.GetPlace(_captain).Position.X, 0.1f);

        Run(28);
        Assert.IsTrue(_world.View.IsFacing(_captain, Vector3.Zero, 0.01f));
        List<EntityId> rules = [];
        _world.View.FindRules(_captain, rules);
        Assert.IsEmpty(rules);
        Run(8);
        Assert.AreEqual(5, _world.View.GetPlace(_captain).Position.X, 0.1f);
    }

    [TestMethod]
    public void LootFallsBesideAClosedVolumeAsOftenAsItIsAskedForByTheNumberOfWhomItIsFor()
    {
        _hasGround = true;
        Start("""
            { "id": "a", "on": [{ "signal": "lever" }], "sets": [{ "fact": "activator.mood", "add": 1 }],
              "do": [{ "command": "drop_loot", "table": "purse", "at": "hole", "for": "activator" }] },
            { "id": "b", "when": "ready", "do": [{ "command": "drop_loot", "table": "purse", "at": "hole" }, { "command": "kill", "who": "captain" }] },
            { "id": "c", "on": [{ "refused": "lever" }], "do": [{ "command": "drop_loot", "table": "purse", "at": "captain" }] }
            """);
        Pull(_hero);
        Run(2);
        Assert.AreEqual(2, CountCoinsAt(-60));
        Pull(_hero);
        Run(2);
        Assert.AreEqual(2 + 3, CountCoinsAt(-60));

        // For nobody, and then beside somebody dead.
        Set("ready", 1);
        Run(2);
        Assert.AreEqual(2 + 3 + 1, CountCoinsAt(-60));
        DropAtTheCaptain();
        Assert.AreEqual(1, CountCoinsAt(_captainStands));

        _world.Leave(_captain);
        Step();
        DropAtTheCaptain();
        Assert.AreEqual(1, CountCoinsAt(_captainStands));
        Assert.IsEmpty(_errors);
        List<EntityId> waiting = [];
        _world.View.FindRules(_captain, waiting);
        Assert.IsEmpty(waiting.Where(rule => _world.View.GetParameters(rule).GetType().Name == "DropLoot"));

        void DropAtTheCaptain()
        {
            _world.Request(_refuse, new UseRefused(_hero, _lever, new Refusal("it is locked")));
            Run(3);
        }
    }

    // Each at a place of its own, where somebody can stand.
    private int CountCoinsAt(float x)
    {
        List<EntityId> found = [];
        _world.View.FindItemsNear(new Vector3(x, 0, 0), 5, found);
        INavigator navigator = CreateNavigator()!;
        int walker = navigator.AddAgentType(FlatGround.Walker);
        Assert.IsFalse(navigator.CanStand(walker, new(new Vector3(-61.2f, 0, 0)), 0));
        HashSet<Vector3> places = [];
        foreach (EntityId item in found)
        {
            Assert.IsTrue(_world.View.TryGetGround(item, out NavigationPlace place) && places.Add(place.Position));
            Assert.IsTrue(navigator.CanStand(walker, place, 0), $"{place}");
        }
        return found.Count;
    }

    [TestMethod]
    public void TwoThatSetEachOtherOffAreStoppedUnlessTheyWait()
    {
        const string Loop = """
            { "id": "a", "on": [{ "signal": "lever" }], "do": [{ "command": "signal", "thing": "captain", "by": "activator" }] },
            { "id": "b", "on": [{ "signal": "captain" }], DELAY "do": [{ "command": "greet", "who": "activator" }, { "command": "signal", "thing": "lever", "by": "activator" }] }
            """;
        Start(Loop.Replace("DELAY", "", StringComparison.Ordinal));
        Pull(_hero);
        Assert.Contains("requests led to each other", Assert.ContainsSingle(_errors));
        _errors.Clear();
        _told.Clear();

        Start(Loop.Replace("DELAY", "\"delay\": 0.5,", StringComparison.Ordinal));
        Pull(_hero);
        Run(15);
        AssertTold("hello hero", "hello hero", "hello hero");
        Assert.IsEmpty(_errors);
    }

    [TestMethod]
    public void OneWithoutACauseFiresEachTimeThatItsConditionBeginsToHold()
    {
        Start("""{ "id": "a", "when": "hour >= 20", "do": [{ "command": "say", "text": "night" }] }""");
        Run(10);
        AssertTold();
        _hour = 21;
        Run(20);
        AssertTold("night");
        _hour = 8;
        Run(10);
        _hour = 21;
        Run(10);
        AssertTold("night");
    }

    [TestMethod]
    public void SpawnerIsStartedHeardAndCounted()
    {
        Start("""
            { "id": "a", "on": [{ "signal": "lever" }], "do": [{ "command": "start_by", "thing": "hole", "by": "activator" }] },
            { "id": "b", "on": [{ "spawned": "hole" }], "when": "made_by(hole) > 1", "do": [{ "command": "greet", "who": "activator" }] },
            { "id": "c", "on": [{ "spawned": "hole" }], "delay": 0.2, "do": [{ "command": "kill", "who": "activator" }] },
            { "id": "d", "on": [{ "cleared": "hole" }], "when": "alive_from(hole) < 1", "do": [{ "command": "say", "text": "opens" }] }
            """);
        Pull(_hero);
        Run(20);
        AssertTold("hello nobody", "opens");
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void EachDeathOfASpawnersOwnCountsAlsoWhileItSleeps(bool sleeps)
    {
        Start("""
            { "id": "a", "on": [{ "signal": "lever" }], "do": [{ "command": "start_by", "thing": "den", "by": "activator" }] },
            { "id": "b", "on": [{ "spawnedDied": "den" }], "sets": [{ "fact": "coins", "add": 1 }], "do": [{ "command": "count" }, { "command": "greet", "who": "activator" }] },
            { "id": "c", "on": [{ "spawnedDied": "den" }], "when": "alive_from(den) < 1", "do": [{ "command": "say", "text": "last" }] }
            """);
        Pull(_hero);
        Run(20);
        Assert.IsTrue(_world.View.TryFind(new("den"), out EntityId den));
        List<EntityId> made = [];
        Spawners.FindAlive(_world.View, den, made);
        Assert.HasCount(5, made);
        if (sleeps)
        {
            _world.Leave(den);
        }
        _world.Remove(_thief);
        EntityId[] killers = [_hero, default, _hero, _thief, _hero];
        for (int index = 0; index < killers.Length; index++)
        {
            _world.Request(_life.Kill, new Kill(made[index], killers[index]));
        }
        Step();
        AssertTold("1 coins", "hello hero", "2 coins", "3 coins", "hello hero", "4 coins", "5 coins", "hello hero", "last");
    }

    [TestMethod]
    public void SaveFollowsWhatHasChangedInTheContent()
    {
        Start("""
            { "id": "gate", "on": [{ "signal": "lever" }, { "died": "captain" }], "do": [{ "command": "say", "text": "opens" }] },
            { "id": "old", "on": [{ "signal": "lever" }], "do": [{ "command": "say", "text": "old" }] }
            """);
        Pull(_hero);
        AssertTold("old");
        byte[] save = Save();

        Assert.IsEmpty(Declare("""
            { "id": "fresh", "on": [{ "signal": "lever" }], "do": [{ "command": "say", "text": "new" }] },
            { "id": "gate", "on": [{ "signal": "lever" }, { "inside": "plate" }], "do": [{ "command": "say", "text": "opens" }] }
            """));
        Take(World.Load(_schema, save));
        Assert.Contains("'old'", Assert.ContainsSingle(_world.LoadProblems).Message);
        Put(_hero, 0);
        Run(2);
        AssertTold();
        Pull(_hero);
        AssertTold("new", "opens");
    }

    [TestMethod]
    public void ANewWorldGoesOnWithWhatTheTriggersOfASaveRemember()
    {
        Start("""
            { "id": "both", "on": [{ "signal": "lever" }, { "died": "captain" }], "do": [{ "command": "say", "text": "both" }] },
            { "id": "later", "on": [{ "signal": "lever" }], "delay": 1, "times": 1, "do": [{ "command": "greet", "who": "activator" }] },
            { "id": "off", "on": [{ "signal": "lever" }], "do": [{ "command": "say", "text": "off" }] },
            { "id": "once", "on": [{ "signal": "lever" }], "times": 1, "do": [{ "command": "say", "text": "once" }] },
            { "id": "slow", "on": [{ "signal": "lever" }], "cooldown": 1.5, "do": [{ "command": "say", "text": "slow" }] },
            { "id": "untouched", "on": [{ "died": "lever" }], "do": [{ "command": "say", "text": "untouched" }] }
            """);
        _world.Request(_triggers.Turn, new TriggerTurned(_world.Entity, new("off"), IsOff: true));
        Step();
        Pull(_captain);
        AssertTold("once", "slow");
        Run(4);

        GoOnIn(WorldRecord.Take(_world, [_hero, _thief]).ToJson(), withLevel: true);
        _world.Request(_life.Kill, new Kill(_captain));
        Step();
        AssertTold("both");
        Pull(_hero);
        AssertTold();
        Run(5);
        AssertTold("hello captain");
        Run(5);
        Pull(_hero);
        AssertTold("slow");
    }

    [TestMethod]
    public void ATriggerThatResetsIsAsNewAfterTheLoadOfASaveAndTheOthersGoOn()
    {
        static string Pair(string id, string resets) => $$"""
            { "id": "{{id}}_once", "on": [{ "signal": "lever" }], "times": 1, {{resets}}"do": [{ "command": "say", "text": "{{id}} once" }] },
            { "id": "{{id}}_later", "on": [{ "signal": "lever" }], "times": 1, "delay": 1, {{resets}}"do": [{ "command": "say", "text": "{{id}} later" }] }
            """;
        Start($"{Pair("kept", "")},\n{Pair("new", "\"resetsOnLoad\": true, ")}");
        Pull(_hero);
        AssertTold("kept once", "new once");
        Run(4);

        GoOnIn(WorldRecord.Take(_world, [_hero, _thief]).ToJson(), withLevel: true);
        Run(15);
        AssertTold("kept later");
        Pull(_hero);
        AssertTold("new once");
        Run(12);
        AssertTold("new later");
    }

    [TestMethod]
    public void ThePartyIsInNoPlaceOfASave()
    {
        Start("""{ "id": "a", "on": [{ "inside": "plate" }, { "signal": "lever" }], "do": [{ "command": "say", "text": "in" }] }""");
        Put(_hero, 0);

        GoOnIn(WorldRecord.Take(_world, [_hero, _thief]).ToJson(), withLevel: false);
        Pull(_hero);
        AssertTold();
    }

    private void GoOnIn(byte[] save, bool withLevel)
    {
        World world = WorldRecord.FromJson(save).CreateWorld(_schema, navigator: CreateNavigator());
        _hero = CreateAt(world, 30);
        _thief = CreateAt(world, -30);
        if (withLevel)
        {
            _levels.Create(world, "cave");
        }
        else
        {
            world.Create(new NewEntity { Name = new("lever") });
        }
        Take(world);
        Run(2);
        Assert.IsTrue(_world.View.TryFind(new("lever"), out _lever));
        Assert.AreEqual(withLevel, _world.View.TryFind(new("captain"), out _captain));
        AssertTold();
    }

    private float GetHour() => float.IsNaN(_hour) ? throw new NotSupportedException("a fault of the game") : _hour;

    private IReadOnlyList<ContentProblem> Declare(string triggers, float plateWidth = 2)
    {
        GameSetup setup = new(new MemoryContentFiles
        {
            ["facts/all.json"] = """
                [{ "id": "ready", "type": "flag" }, { "id": "coins", "type": "number" }, { "id": "mood", "type": "number", "of": "actor" }]
                """,
            ["entities/all.json"] = """
                [{ "id": "guard", "body": { "radius": 0.3, "height": 1.8 }, "amounts": ["glory"] }, { "id": "lever" }, { "id": "coin", "isItem": true }, { "id": "idol", "isItem": true, "stack": 5, "becomes": "glory" },
                 { "id": "pit", "volume": { "shape": { "kind": "box", "size": [2, 2, 2], "facing": 0 } },
                   "rules": { "spawner": { "rule": "entities:spawner", "what": "guard", "inAll": 2, "every": 0.5, "startsOff": true } } },
                 { "id": "door", "volume": { "shape": { "kind": "box", "size": [2, 2, 2], "facing": 0 } } }]
                """,
            ["levels/cave.json"] = string.Create(CultureInfo.InvariantCulture, $$"""
                [
                  { "id": "plate", "volume": { "shape": { "kind": "box", "size": [{{plateWidth}}, 4, 4], "facing": 0 } }, "at": [0, 0, 0] },
                  { "id": "far_plate", "volume": { "shape": { "kind": "box", "size": [{{plateWidth}}, 4, 4], "facing": 0 } }, "at": [{{_farPlateStands}}, 0, 0] },
                  { "id": "wire", "volume": { "shape": { "kind": "box", "size": [0.01, 4, 4], "facing": 0 } }, "at": [35, 0, 0] },
                  { "id": "captain", "what": "guard", "at": [{{_captainStands}}, 0, 0] },
                  { "id": "lever", "what": "lever", "at": [0, 0, 0] },
                  { "id": "idol", "what": "idol", "amount": 3, "at": [20, 0, 0] },
                  { "id": "hole", "what": "pit", "at": [-60, 0, 0] },
                  { "id": "door", "what": "door", "at": [-90, 0, 0] },
                  { "id": "den", "what": "pit", "at": [-120, 0, 0], "rules": { "spawner": { "inAll": 5, "every": 0.1 } } }
                ]
                """),
            ["loot/all.json"] = """
                [{ "id": "purse", "pools": [{ "entries": [{ "item": "coin", "amount": { "least": "1 + killer.mood" } }] }] },
                 { "id": "thugs", "pools": [{ "entries": [{ "item": "guard" }] }] }]
                """,
            ["amounts/all.json"] = """[{ "id": "glory", "most": 100, "starts": 0 }]""",
            ["harm/all.json"] = """[{ "id": "fire", "dealt": 0.5 }]""",
            ["statuses/all.json"] = """[{ "id": "might", "kind": "blessing" }]""",
            ["triggers/all.json"] = $"[\n{triggers}]",
        });
        RuleSchemaBuilder rules = setup.Rules;
        _life = rules.AddLife(new Hundred(), kinds: setup.AddHarmKinds());
        setup.AddHarmBonuses(_life);
        rules.AddItems(new ItemOptions());
        setup.AddLifeEffects(_life);
        setup.AddStatuses();
        rules.AddMovement(new MovementOptions
        {
            Walks = new WalkSettings
            {
                LeastProgressMeters = 0.05f,
                WaitSeconds = 1,
                ForceSeconds = 1,
                StallSeconds = 4,
                BlockedSeconds = 10,
                ArrivalMeters = 0.05f,
                NearGoalMeters = 0.5f,
                NearGoalSeconds = 1,
            },
            AgentTypes = [FlatGround.Walker],
        });
        setup.AddOrderCommands(rules.AddOrders(new OrderOptions { Line = new StackId("orders") { IsLine = true } }));
        rules.AddVolumes(new VolumeOptions());
        _names = setup.Facts;
        _names.AddRole("speaker");
        _names.AddName(new GameName("hour", FormulaType.Number, _ => GetHour()));
        _names.AddName(new GameName("broken", FormulaType.Number, static _ => throw new NotSupportedException("a fault of the game")));
        rules.AddRule("burning", 1, new BurningRule());
        setup.AddHiding();
        setup.AddClocks();
        rules.AddRule("orders", 1, new OrdersRule(this, setup.Commands));
        TellOperation<Said> say = new(static said => said.World);
        rules.AddOperation("say", say);
        GameCommands commands = setup.Commands;
        commands.Add("say", [CommandParameter.Text("text")], say, call => new Said(call.World.Entity, call.GetText("text"), default));
        commands.Add("greet", [CommandParameter.Somebody("who")], say, call => new Said(call.World.Entity, "hello", call["who"]));
        commands.Add("count", [], say, call => new Said(call.World.Entity, $"{call.World.GetFact(_names["coins"])} coins", default));
        commands.Add("break", [], say, static Said (_) => throw new NotSupportedException("a fault of the game"));
        commands.Add("kill", [CommandParameter.Somebody("who")], _life.Kill, call => new Kill(call["who"]));
        _refuse = new(static refused => refused.Thing);
        rules.AddOperation("refuse", _refuse);
        EntityDefinitions entities = _entities = setup.AddEntities(new EntityOptions { GetStates = definition => definition.Body is not null || definition.Id.Value == "door" ? [_life.WithFull()] : [] });
        setup.AddAmounts();
        setup.AddSpawners(new SpawnerOptions { Entities = entities });
        _levels = setup.AddLevels(entities);
        _triggers = setup.AddTriggers(new TriggerOptions
        {
            Levels = _levels,
            Kinds = new Dictionary<string, Func<WorldView, EntityId, bool>> { ["party"] = (_, who) => GetHour() >= 0 && who == _hero },
        });
        return setup.TryBuild(out _schema!, out IReadOnlyList<ContentProblem> problems) ? [] : problems;
    }

    private void Start(string triggers, float plateWidth = 2)
    {
        IReadOnlyList<ContentProblem> problems = Declare(triggers, plateWidth);
        Assert.IsEmpty(problems, string.Join('\n', problems));
        World world = new(_schema, TicksPerSecond, seed: 1, navigator: CreateNavigator());
        _hero = CreateAt(world, 30);
        _thief = CreateAt(world, -30);
        _levels.Create(world, "cave");
        Take(world);
        Run(2);
        Assert.IsTrue(_world.View.TryFind(new("captain"), out _captain));
        Assert.IsTrue(_world.View.TryFind(new("lever"), out _lever));
    }

    private EntityId CreateAt(World world, float x) => world.Create(new NewEntity
    {
        Body = new CylinderShape(0.3f, 1.8f),
        Place = new NavigationPlace(new Vector3(x, 0, 0)),
        States = [_life.WithFull()],
    });

    private void Take(World world)
    {
        _world = world;
        _world.Events.Listen<Said>(told => _told.Add(told.Event.Who == default ? told.Event.Text : $"{told.Event.Text} {NameOf(told.Event.Who)}"));
        _triggers.Begin(_world);
    }

    private string NameOf(EntityId who) => who == _hero ? "hero" : who == _thief ? "thief" : _world.View.TryFind(new("captain"), out EntityId captain) && who == captain ? "captain" : "nobody";

    private INavigator? CreateNavigator()
    {
        INavigator? navigator = _hasGround ? FlatGround.CreateNavigator() : null;
        navigator?.SetObstacle(1, InTheHole);
        return navigator;
    }

    private void Put(EntityId who, float x)
    {
        _world.PutBodies([new BodyPlacement(who, new NavigationPlace(new Vector3(x, 0, 0)))]);
        Step();
    }

    private void Pull(EntityId by)
    {
        _world.Request(_triggers.Signals, new Signal(_lever, by));
        Step();
    }

    private void Set(string fact, float value)
    {
        _world.SetFact(new SetFact(_names[fact], value));
        Step();
    }

    private void Run(int steps)
    {
        for (; steps > 0; steps--)
        {
            Step();
        }
    }

    // Saves and loads the world after each step.
    private void Step()
    {
        _world.Step();
        _world.Events.Deliver();
        _errors.AddRange(_world.Errors.Select(error => error.ToString()));
        Take(World.Load(_schema, Save(), navigator: CreateNavigator()));
        Assert.IsEmpty(_world.LoadProblems);
    }

    private void AssertTold(params string[] expected)
    {
        Assert.AreSequenceEqual(expected, _told);
        _told.Clear();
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
