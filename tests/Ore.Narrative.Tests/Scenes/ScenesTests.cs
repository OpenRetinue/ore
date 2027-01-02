// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Globalization;
using System.Numerics;
using Microsoft.Extensions.Logging;
using Ore.AI;
using Ore.AI.Decisions;
using Ore.Content;
using Ore.Content.Tests;
using Ore.Narrative.Scenes;
using Ore.Narrative.Triggers;
using Ore.Navigation;
using Ore.Physics.Shapes;
using Ore.Presentation.Cues;
using Ore.Simulation;
using Ore.Simulation.Abilities;
using Ore.Simulation.Actors;
using Ore.Simulation.Commands;
using Ore.Simulation.Definitions;
using Ore.Simulation.Facts;
using Ore.Simulation.Groups;
using Ore.Simulation.Items;
using Ore.Simulation.Movement;
using Ore.Simulation.Orders;
using Ore.Simulation.Projectiles;
using Ore.Simulation.Ragdolls;
using Ore.Simulation.Regions;
using Ore.Simulation.Rules;
using Ore.Simulation.Setup;
using Ore.Simulation.Staging;
using Ore.Simulation.State;
using Ore.Simulation.Things;
using Ore.Simulation.Triggers;
using Ore.Simulation.Volumes;

namespace Ore.Narrative.Tests.Scenes;

[TestClass]
public sealed partial class ScenesTests : IDisposable
{
    private const int TicksPerSecond = 10;

    // Every kind of step.
    private const string Gate = """
        { "id": "gate", "roles": { "captain": {}, "guard": { "optional": true }, "activator": {} }, "takesControl": "activator", "takesCamera": "activator",
          "steps": [
            { "attach": { "rule": "safe" }, "to": "captain" },
            { "attach": { "rule": "safe" }, "to": "controlled" },
            { "all": [
              { "command": "walk", "who": "captain", "to": "left", "speed": 10 },
              { "steps": [{ "command": "walk", "who": "guard", "to": "right", "speed": 10 }, { "command": "face", "who": "guard", "at": "left" }] }
            ] },
            { "first": [{ "command": "ring", "bell": "lever" }, { "look": "guard", "from": "left", "seconds": 0.3 }] },
            { "signal": "lever", "within": 0.3 },
            { "if": "ready", "then": [{ "command": "say", "text": "yes" }], "else": [{ "command": "say", "text": "no" }] },
            { "until": "ready", "within": 0.3 },
            { "sets": [{ "fact": "ready", "to": true }] }
          ],
          "afterwards": [{ "command": "count_safe" }, { "command": "put", "who": "captain", "at": "left", "after": "skipped" }] }
        """;

    private readonly record struct Said(EntityId World, string Text);

    private sealed record Safe : RuleParameters;

    private sealed class SafeRule : Rule<Safe>;

    private sealed record Steady : RuleParameters;

    private sealed class SteadyRule : Rule<Steady>, IContribute<PushResistance>
    {
        public void Contribute(RuleAnswer rule, in PushResistance question, Role role, Contributions to) => to.Add(1);
    }

    private sealed record Ring : RuleParameters;

    private sealed class RingRule(ScenesTests test) : Rule<Ring>
    {
        private readonly ScenesTests _test = test;

        protected override Refusal? Check(Ring parameters, EntityId owner, WorldView world) => _test._ringIsShut ? new Refusal("it is shut") : null;
    }

    private sealed record StopsOnFact : RuleParameters;

    private sealed class StopsOnFactRule(ScenesTests test) : Rule<StopsOnFact>, IReactTo<FactChanged>
    {
        private readonly ScenesTests _test = test;

        public void React(RuleContext rule, in FactChanged happened) => rule.Request(_test._scenes.Stop, new StopScene(rule.Owner, new("a")));
    }

    private sealed class Hundred : Value<FullLife>
    {
        protected override void Describe(in FullLife question, QuestionScope scope) => scope.AddTarget(question.Of);

        protected override double GetBase(in FullLife question, WorldView world) => 100;
    }

    internal sealed class Warnings(List<string> found, List<string>? notes = null, Func<bool>? throws = null) : ILogger<World>
    {
        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => logLevel >= (notes is null ? LogLevel.Warning : LogLevel.Information);

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            if (logLevel == LogLevel.Warning && throws?.Invoke() == true)
            {
                throw new NotSupportedException("a fault of the game");
            }
            if (IsEnabled(logLevel))
            {
                (logLevel >= LogLevel.Warning ? found : notes!).Add(formatter(state, exception));
            }
        }
    }

    private static readonly string[] CanBeHidden = ["captain", "guard", "lever"];

    private readonly List<string> _told = [];
    private readonly List<string> _warnings = [];
    private readonly List<string> _notes = [];
    private readonly HashSet<string> _busy = [];
    private bool _refuseThrows;
    private bool _logThrows;
    private string _timelines = "";
    private string _lights = """
        { "id": "dusk", "sun": { "from": [0, 0, 5], "color": "#ff0000", "strength": 0.5 }, "fog": { "color": "white", "density": 0.02 } }
        """;
    private string _entities = "";
    private string _moreAbilities = "";
    private string _nearest = "captain";
    private string? _yard;
    private string? _cellar;
    private Arrivals? _arrivals;
    private bool _ringIsShut;
    private int _lookups;
    private string _whenOfTrigger = "1 == 1";
    private string? _otherTriggers;
    private string[]? _startedBy;
    private Life _life = null!;
    private Abilities _abilities = null!;
    private FactNames _names = null!;
    private GameCommands _commands = null!;
    private Levels _levels = null!;
    private LevelTriggers _triggers = null!;
    private LevelScenes _scenes = null!;
    private TellOperation<Signal> _signals = null!;
    private RuleSchema _schema = null!;
    private World _world = null!;
    private RegionMap? _map;
    private WorldRegions? _regions;
    private EntityId _hero;
    private EntityId _friend;

    [TestMethod]
    public void ScenesAndTriggersArePreparedWhileTheGameLoads()
    {
        _otherTriggers = """{ "id": "namer", "on": [{ "signal": "lever" }], "do": [{ "command": "name_thing", "thing": "lever" }] }""";
        Assert.IsEmpty(Declare("""{ "id": "a", "steps": [{ "command": "name_thing", "thing": "lever" }] }"""));
        int whileLoading = _lookups;
        Assert.IsGreaterThan(0, whileLoading);

        Start("", declares: false);
        Play("a");
        Run(2);

        Assert.Contains("lever", _told);
        Assert.AreEqual(whileLoading, _lookups);
    }

    [TestMethod]
    public void WrongSceneIsAProblemWithItsLine() =>
        WrongRecords.AssertEachIsAProblem("scenes/all.json", Declare,
        [
            new(""" "steps": [] """, "needs steps"),
            new(""" "afterLoad": "stays", "steps": [{ "wait": 1 }] """, "'stays' is not one of: goesOn, beginsAgain, ends"),
            new(""" "whileAway": "waits", "roles": { "captain": {} }, "takesControl": "captain", "steps": [{ "wait": 1 }] """, "has no 'takesControl', 'takesCamera' or 'emptyStage'"),
            new(""" "whileAway": "waits", "roles": { "captain": {}, "thief": { "what": "man", "at": [0, 0, 0] } }, "steps": [{ "wait": 1 }] """, "has no role with 'what' and 'at'"),
            new(""" "whileAway": "waits", "roles": { "captain": { "optional": true } }, "steps": [{ "wait": 1 }] """, "has a role that is not optional"),
            new(""" "steps": [{ "first": [{ "wait": 1 }], "ifFails": "end" }] """, "'ifFails' does nothing"),
            new(""" "steps": [{ "attach": { "rule": "safe" }, "to": "captain", "retryAfter": 1 }] """, "Only a command, or 'attach' with 'untilMoment', has 'retryAfter'"),
            new(""" "steps": [{ "wait": 1, "until": "ready" }] """, "A step has one of"),
            new(""" "steps": [{ "wait": 1, "who": "guard" }] """, "has no 'who'"),
            new(""" "steps": [{ "if": "ready" }] """, "needs 'then'"),
            new(""" "steps": [{ "if": "ready", "chance": 0.5, "then": [{ "wait": 1 }] }] """, "either 'if' or 'chance'"),
            new(""" "steps": [{ "wait": 1, "ifFails": "put" }] """, "Only the command 'walk'"),
            new(""" "steps": [{ "wait": 1, "chance": 1.5 }] """, "'chance' is from 0 to 1"),
            new(""" "steps": [{ "wait": 1, "chance": "activator.mood" }] """, "'activator' is not one of the roles"),
            new(""" "steps": [{ "all": [{ "command": "sing" }] }] """, "no command 'sing'"),
            new(""" "steps": [{ "timeline": "evning" }] """, "The folder 'timelines' has no definition with the id 'evning'"),
            new(""" "steps": [{ "signal": "levr" }] """, "no thing 'levr'"),
            new(""" "steps": [{ "command": "face", "who": "guard", "at": "left" }] """, "'guard' is given an order"),
            new(""" "steps": [{ "until": "activator.mood > 1" }] """, "'activator' is not one of the roles"),
            new(""" "steps": [{ "attach": { "rule": "safe" }, "to": "controlled" }] """, "no 'takesControl'"),
            new(""" "roles": { "cook": {} }, "steps": [{ "wait": 1 }] """, "'cook' is not a thing"),
            new(""" "takesControl": "guard", "steps": [{ "wait": 1 }] """, "one of the roles, and not optional"),
            new(""" "steps": [{ "look": "left", "seconds": 1 }] """, "no 'takesCamera'"),
            new(""" "roles": { "activator": {} }, "takesCamera": "activator", "steps": [{ "look": [1, 2], "seconds": 1 }] """, "[x, y, z]"),
            new(""" "roles": { "activator": {} }, "takesCamera": "activator", "steps": [{ "look": "left" }] """, "'look' needs 'flight' or 'seconds'"),
            new(""" "roles": { "activator": {} }, "takesCamera": "activator", "steps": [{ "look": "left", "seconds": "activator.mood" }] """, "'seconds' is a number of 0 or more", ".steps[0].seconds"),
            new(""" "roles": { "activator": {} }, "takesCamera": "activator", "steps": [{ "look": "door_view", "from": "left", "seconds": 1 }] """, "says itself from where"),
            new(""" "roles": { "activator": {} }, "takesCamera": "activator", "steps": [{ "look": "left", "flight": { "seconds": 1, "through": ["dor_view"] } }] """, "no shot 'dor_view'"),
            new(""" "roles": { "activator": {} }, "takesCamera": "activator", "steps": [{ "look": "left", "flight": { "seconds": 1, "through": [{ "shot": "door_view", "at": 0.5 }, "door_view", { "shot": "table_view", "at": 0.5 }] } }] """, "'at' is a share"),
            new(""" "roles": { "activator": {} }, "takesCamera": "activator", "steps": [{ "look": "left", "flight": { "seconds": 1, "through": [{ "shot": "door_view", "at": 1 }] } }] """, "'at' is a share"),
            new(""" "roles": { "activator": {} }, "takesCamera": "activator", "steps": [{ "look": "left", "flight": { "seconds": 1, "through": [{ "shot": "door_view", "from": "left" }] } }] """, "either 'shot' or 'from' and 'look'"),
            new(""" "roles": { "activator": {} }, "takesCamera": "activator", "steps": [{ "look": "left", "flight": { "seconds": 1, "through": [{ "look": "rihgt", "from": "left" }] } }] """, "'rihgt' is not one of the roles"),
            new(""" "roles": { "activator": {} }, "takesCamera": "activator", "steps": [{ "look": "door_view", "roll": 5, "seconds": 1 }] """, "'roll' goes with 'from'"),
            new(""" "roles": { "activator": {} }, "takesCamera": "activator", "steps": [{ "look": "left", "from": "right", "seconds": 1, "focus": { "blur": 1 } }] """, "either 'on' or 'meters'"),
            new(""" "roles": { "activator": {} }, "takesCamera": "activator", "steps": [{ "look": "left", "from": "right", "seconds": 1, "focus": { "meters": 2, "blur": 2 } }] """, "'blur' of a 'focus'"),
            new(""" "roles": { "activator": {} }, "takesCamera": "activator", "steps": [{ "look": "left", "from": "right", "seconds": 1, "focus": { "on": "rihgt" } }] """, "'rihgt' is not one of the roles"),
            new(""" "roles": { "activator": {} }, "takesCamera": "activator", "steps": [{ "look": "left", "from": "right", "seconds": 1, "focus": { "on": { "before": "captain", "meters": 2 } } }] """, "none that are found once"),
            new(""" "roles": { "activator": {} }, "takesCamera": "activator", "steps": [{ "look": "left", "from": "right", "flight": { "seconds": 1, "zoom": { "after": 0.5, "seconds": 1 } } }] """, "ends with the flight"),
            new(""" "roles": { "activator": {} }, "takesCamera": "activator", "steps": [{ "look": "left", "from": "right", "flight": { "seconds": 1, "start": { "shot": "door_view", "at": 0.5 } } }] """, "'at' is for the points of 'through'"),
            new(""" "roles": { "activator": {} }, "takesCamera": "activator", "steps": [{ "look": "left", "from": "right", "flight": { "seconds": 1, "start": "dor_view" } }] """, "no shot 'dor_view'"),
            new(""" "roles": { "activator": {} }, "takesCamera": "activator", "steps": [{ "look": { "of": "captain", "forward": 1, "bone": "head" }, "seconds": 1 }] """, "'of' with metres in 'forward'"),
            new(""" "cameraReturns": { "seconds": 1 }, "steps": [{ "wait": 1 }] """, "needs 'takesCamera'"),
            new(""" "steps": [{ "wait": 1, "within": 2 }] """, "can have either 'within'"),
            new(""" "steps": [{ "signal": "lever", "noReport": true }] """, "'noReport' is for a step that waits without a limit"),
            new(""" "roles": { "guard": {} }, "steps": [{ "command": "walk", "who": "guard", "to": "left", "speed": 1, "noReport": true }] """, "'noReport' is for a step that waits without a limit"),
            new(""" "steps": [{ "until": "distance(captain, cook) < 1" }] """, "'cook' is not a role or a thing"),
            new(""" "steps": [{ "until": "distance(captain) < 1" }] """, "needs two ids"),
            new(""" "steps": [{ "until": "distance(captain, point) < 1" }] """, "'point' is not one of the roles"),
            new(""" "steps": [{ "until": "distance(captain, Activator) < 1" }] """, "'activator' is not one of the roles"),
            new(""" "steps": [{ "untilMoment": "x" }] """, "No step says the moment 'x'"),
            new(""" "steps": [{ "command": "hide", "who": ["lever", "nobody"] }] """, "is not a role, a thing of a level or a list of them"),
            new(""" "roles": { "guard": {} }, "steps": [{ "command": "put", "who": "guard", "at": { "before": "captain" } }] """, "'before' with 'meters', 'between'"),
            new(""" "roles": { "guard": {} }, "steps": [{ "command": "put", "who": "guard", "at": { "between": ["captain", "nobody"] } }] """, "'nobody' is not a role or a thing"),
            new(""" "steps": [{ "command": "hide", "who": [] }] """, "is not a role, a thing of a level or a list of them"),
            new(""" "steps": [{ "wait": 1, "while": "ready" }] """, "'while' goes with 'repeat'"),
            new(""" "steps": [{ "all": [{ "if": "ready", "then": [{ "repeat": [{ "wait": 1 }] }], "else": [{ "first": [{ "repeat": [{ "wait": 1 }] }] }] }, { "wait": 1 }] }, { "wait": 1 }] """, "This step never has its turn"),
            new(""" "steps": [{ "repeat": [{ "untilMoment": "x" }], "while": "ready" }, { "moment": "x" }] """, "'x' is said only behind this step"),
            new(""" "steps": [{ "moment": "x" }] """, "No step waits for the moment 'x'"),
            new(""" "steps": [{ "wait": 1, "when": "moment(unsaid)" }] """, "No step of a scene says the moment 'unsaid'"),
            new(""" "steps": [{ "wait": 1, "when": "moment(x)" }] }, { "id": "other", "steps": [{ "moment": "x" }, { "untilMoment": "x" }] """, "No step says the moment 'x'"),
            new(""" "steps": [{ "moment": "x" }, { "wait": 1, "when": "moment(x)" }], "afterwards": [{ "command": "count_safe", "when": "moment(x)" }] """, "No moment is there any more"),
            new(""" "steps": [{ "all": [{ "untilMoment": "x" }, { "wait": 1 }] }, { "all": [{ "moment": "x" }] }] """, "'x' is said only behind this step"),
            new(""" "steps": [{ "moment": "x" }, { "wait": 1, "untilMoment": "x" }] """, "A step has one of"),
            new(""" "steps": [{ "release": "guard" }] """, "'guard' is not one of the roles"),
            new(""" "steps": [{ "release": "controlled" }] """, "'controlled' is held as a whole"),
            new(""" "roles": { "guard": {} }, "steps": [{ "hold": "guard" }] """, "'guard' is held from the start"),
            new(""" "roles": { "guard": {} }, "steps": [{ "command": "walk", "who": "guard", "to": "left", "speed": 1, "seconds": 1 }] """, "either 'speed' or 'seconds'"),
            new(""" "roles": { "guard": {} }, "steps": [{ "command": "animate", "who": "guard", "clip": "wave", "seconds": 1, "times": 2, "loops": true }] """, "'loops' has no 'times'"),
            new(""" "roles": { "guard": {} }, "steps": [{ "command": "animate", "who": "guard", "clip": "wave", "seconds": 1, "loops": true, "keepsPose": true }] """, "without 'keepsPose'"),
            new(""" "roles": { "guard": {} }, "steps": [{ "command": "animate", "who": "guard", "clip": "wave", "seconds": 1, "timeWarp": [[0, 0], [1, 1], [1, 2]] }] """, "the first number rises"),
            new(""" "roles": { "guard": {} }, "steps": [{ "command": "animate", "who": "guard", "clip": "wave", "seconds": 1, "speed": 2, "timeWarp": [[0, 0], [2, 1]] }] """, "goes without 'startAt', 'speed'"),
            new(""" "roles": { "guard": {} }, "steps": [{ "command": "animate", "who": "guard", "clip": "wave", "seconds": 1, "timeWarp": [[0, 0], [2, 1.5]] }] """, "within the 'seconds'"),
            new(""" "roles": { "guard": {} }, "steps": [{ "command": "animate", "who": "guard", "clip": "wave", "seconds": 1, "hitAt": 0.8, "timeWarp": [[0, 0], [2, 0.5]] }] """, "does not come to 'hitAt'"),
            new(""" "roles": { "guard": {} }, "steps": [{ "command": "animate", "who": "guard", "clip": "wave", "seconds": 1, "startAt": 1 }] """, "'startAt' is within"),
            new(""" "roles": { "guard": {} }, "steps": [{ "command": "animate", "who": "guard", "clip": "", "seconds": 1 }] """, "It has a 'clip'"),
            new(""" "roles": { "guard": {} }, "steps": [{ "command": "remove", "who": "guard", "when": "ready" }, { "command": "hide", "who": "guard" }, { "command": "remove", "who": "guard" }, { "command": "show", "who": "guard" }] """, "'guard' is named after"),
            new(""" "roles": { "guard": {} }, "takesControl": "guard", "steps": [{ "command": "remove", "who": "guard" }] """, "'guard' is not taken out"),
            new(""" "roles": { "activator": {} }, "steps": [{ "cameraReturns": { "seconds": 1 } }] """, "'cameraReturns' needs 'takesCamera'"),
            new(""" "roles": { "activator": {} }, "takesCamera": "activator", "steps": [{ "all": [{ "cameraReturns": { "seconds": 0 } }, { "wait": 1 }] }, { "look": "left", "seconds": 1 }] """, "has given the camera back already"),
            new(""" "roles": { "activator": {} }, "takesCamera": "activator", "steps": [{ "repeat": [{ "cameraReturns": { "seconds": 0 } }, { "wait": 1 }] }] """, "has given the camera back already"),
            new(""" "roles": { "activator": {} }, "takesControl": "activator", "steps": [{ "repeat": [{ "release": "activator" }, { "wait": 1 }] }] """, "has given the control back already"),
            new(""" "roles": { "activator": {} }, "takesControl": "activator", "steps": [{ "if": "ready", "then": [{ "release": "activator" }], "else": [{ "release": "activator" }] }, { "attach": { "rule": "safe" }, "to": "controlled" }] """, "has given the control back already"),
            new(""" "roles": { "guard": {} }, "steps": [{ "command": "use", "who": "guard", "ability": "slash", "target": "captain", "outcome": "parried" }] """, "'hit' or 'missed' or 'blocked' or 'stays' or 'returned'"),
            new(""" "roles": { "guard": {} }, "steps": [{ "command": "use", "who": "guard", "ability": "slash", "target": "captain", "harm": 5 }] """, "'use' needs 'outcome'"),
            new(""" "roles": { "guard": {} }, "steps": [{ "command": "use", "who": "guard", "ability": "slash", "target": "captain", "outcome": "missed", "harm": 5 }] """, "Only the 'outcome' 'hit' or 'returned' has 'harm'"),
            new(""" "roles": { "guard": {} }, "steps": [{ "command": "use", "who": "guard", "ability": "slash", "target": "captain", "outcome": "hit", "by": 1 }] """, "Only the 'outcome' 'missed' or 'returned' has 'by'"),
            new(""" "roles": { "guard": {} }, "steps": [{ "command": "use", "who": "guard", "ability": "bolt", "target": "captain", "outcome": "hit" }] """, "'bolt' strikes nobody and shoots nothing"),
            new(""" "roles": { "guard": {} }, "steps": [{ "wait": 1 }], "afterwards": [{ "command": "use", "who": "guard", "ability": "slash", "target": "captain", "outcome": "hit" }] """, "'outcome' of 'use' is only for the steps of a scene"),
            new(""" "roles": { "activator": {} }, "takesControl": "activator", "steps": [{ "release": "activator" }, { "hold": "activator" }] """, "'activator' is not held by a step"),
            new(""" "roles": { "thief": { "what": "man" } }, "steps": [{ "wait": 1 }] """, "has 'what' and 'at'"),
            new(""" "roles": { "guard": { "at": [1, 0, 0] } }, "steps": [{ "wait": 1 }] """, "has 'what' and 'at'"),
            new(""" "roles": { "activator": { "what": "man", "at": [1, 0, 0] } }, "steps": [{ "wait": 1 }] """, "no name for an actor"),
            new(""" "roles": { "guard": { "what": "man", "at": [1, 0, 0] } }, "steps": [{ "wait": 1 }] """, "also a thing of a level"),
            new(""" "roles": { "thief": { "what": "man", "on": "guard" } }, "steps": [{ "wait": 1 }] """, "Only a prop"),
            new(""" "roles": { "ball": { "what": "lever", "on": "guard", "at": [1, 0, 0] } }, "steps": [{ "wait": 1 }] """, "either 'at' or 'on'"),
            new(""" "roles": { "ball": { "what": "lever", "on": "nobody" } }, "steps": [{ "wait": 1 }] """, "'nobody' is not a role"),
            new(""" "roles": { "guard": {}, "blade": { "standsFor": "main_hand", "of": "guard", "what": "lever" } }, "steps": [{ "command": "drop", "who": "blade" }] """, "or else 'standsFor' and 'of'"),
            new(""" "roles": { "blade": { "standsFor": "main_hand", "of": "guard" } }, "steps": [{ "command": "drop", "who": "blade" }] """, "'guard' in 'of' is not one of the roles"),
            new(""" "roles": { "ball": { "what": "lever" } }, "steps": [{ "wait": 1 }] """, "Nothing ever brings the prop 'ball'"),
            new(""" "roles": { "guard": {}, "ball": { "what": "lever", "on": "guard" } }, "steps": [{ "command": "walk", "who": "guard", "to": "ball" }] """, "'ball' is a prop, which the command"),
            new(""" "roles": { "activator": {}, "ball": { "what": "lever", "on": "activator" } }, "takesCamera": "activator", "steps": [{ "look": "ball", "seconds": 1 }] """, "'ball' is a prop, and has neither"),
            new(""" "roles": { "guard": {} }, "steps": [{ "command": "bring", "who": "guard", "to": "captain" }] """, "'guard' is no prop"),
            new(""" "roles": { "ball": { "what": "lever" } }, "steps": [{ "command": "bring", "who": "ball", "to": { "of": "captain" } }] """, "'of' with 'bone'"),
            new(""" "roles": { "ball": { "what": "lever" } }, "steps": [{ "command": "bring", "who": "ball" }] """, "needs 'to' or 'scale'"),
            new(""" "roles": { "ball": { "what": "lever" } }, "steps": [{ "command": "bring", "who": "ball", "to": "captain", "outcome": "hit" }] """, "needs 'seconds' above 0"),
            new(""" "roles": { "ball": { "what": "lever" } }, "steps": [{ "command": "bring", "who": "ball", "to": [1, 0, 0], "seconds": 1, "outcome": "hit" }] """, "'to' is somebody"),
            new(""" "roles": { "ball": { "what": "lever" } }, "steps": [{ "command": "bring", "who": "ball", "to": "captain", "seconds": 1, "harm": 5 }] """, "only the 'outcome' 'hit' has 'harm'"),
            new(""" "roles": { "ball": { "what": "lever" } }, "steps": [{ "command": "bring", "who": "ball", "to": "captain", "seconds": 1, "outcome": "returned" }] """, "bring it back"),
            new(""" "roles": { "guard": {} }, "steps": [{ "command": "use", "who": "guard", "ability": "throw", "target": "captain", "outcome": "hit", "to": "guard" }] """, "'returned' has 'to' and 'backSeconds'"),
            new(""" "roles": { "guard": {} }, "steps": [{ "command": "use", "who": "guard", "ability": "throw", "target": "captain", "outcome": "stays" }] """, "needs the prop"),
            new(""" "roles": { "guard": {}, "ball": { "what": "lever" } }, "steps": [{ "command": "use", "who": "guard", "ability": "slash", "target": "captain", "outcome": "stays", "as": "ball" }] """, "shoots nothing that stays or comes back"),
            new(""" "roles": { "thief": { "what": "man", "at": [1, 0, 0] } }, "perActivator": true, "steps": [{ "wait": 1 }] """, "no 'perActivator'"),
            new(""" "roles": { "thief": { "what": "man", "at": [1, 0, 0] } }, "takesCamera": "thief", "steps": [{ "wait": 1 }] """, "no player has their camera"),
            new(""" "roles": { "thief": { "what": "man", "at": [1, 0, 0] } }, "steps": [{ "wait": 1 }], "afterwards": [{ "command": "hide", "who": "thief" }] """, "gone when it is over"),
            new(""" "steps": [{ "command": "play", "scene": "there", "origin": [1, 0, 0] }] }, { "id": "there", "steps": [{ "wait": 1 }] """, "The scene 'there' has no 'origin'"),
            new(""" "steps": [{ "command": "play", "scene": "here", "facing": 1 }] }, { "id": "here", "origin": {}, "steps": [{ "wait": 1 }] """, "'facing' goes with 'origin'"),
            new(""" "emptyStage": { "at": [1, 0, 0] }, "steps": [{ "wait": 1 }] """, "'at' and 'within' go together"),
        ]);

    [TestMethod]
    public void RoleThatStartsASceneAndIsNotAddedIsAProblem()
    {
        _startedBy = ["activator", "speakr"];

        ContentProblem problem = Assert.ContainsSingle(Declare("""{ "id": "a", "steps": [{ "wait": 1 }] }"""));

        Assert.Contains("'speakr'", problem.Message);
    }

    [TestMethod]
    public void StepsFollowEachOtherAndTheRestIsDoneAfterwards()
    {
        Start(Gate);
        Play("gate");
        Run(1);
        Assert.AreEqual(3, CountSafe());
        Run(60);

        AssertTold("no", "0 safe", "gate Finished");
        Assert.AreEqual(0, CountSafe());
        Assert.AreEqual(-5, X("captain"), 0.1f);
        Assert.AreEqual(5, X("guard"), 0.1f);
        Assert.HasCount(2, _warnings);
        Assert.Contains("steps[4]: it took too long", _warnings[0]);
        Assert.Contains("steps[6]: it took too long", _warnings[1]);
    }

    // However and whenever it ends, everybody is free and what comes afterwards is done once.
    [TestMethod]
    [TestCategory("Slow")]
    [DataRow("skip", "gate Skipped")]
    [DataRow("stop", "gate BrokenOff")]
    [DataRow("kill captain", "gate BrokenOff")]
    [DataRow("remove hero", "gate BrokenOff")]
    [DataRow("take away captain", "gate BrokenOff")]
    [DataRow("kill guard", "gate Finished")]
    [DataRow("stop", "gate BrokenOff", false, DisplayName = "stop in a world that was not loaded since the scene began")]
    public void EachEndAtEachStepFreesEverybodyAndDoesWhatFollowsOnce(string how, string told, bool isLoaded = true)
    {
        Start(Gate);
        Play("gate");
        List<byte[]> saves = [];
        for (int steps = 1; steps < 16; steps++)
        {
            Run(1);
            saves.Add(Save());
        }
        Assert.IsEmpty(_told.Where(static text => text != "no"));
        for (int steps = 1; steps < 16; steps++)
        {
            _told.Clear();
            _warnings.Clear();
            if (isLoaded)
            {
                Take(Load(saves[steps - 1]));
            }
            else
            {
                Start(Gate, declares: false);
                Play("gate");
                for (int step = 0; step < steps; step++)
                {
                    _world.Step();
                    _world.Events.Deliver();
                }
            }
            switch (how)
            {
                case "skip":
                    _world.Request(_scenes.Skip, new SkipScene(_world.Entity, new("gate")));
                    break;
                case "stop":
                    _world.Request(_scenes.Stop, new StopScene(_world.Entity, new("gate")));
                    break;
                case "kill captain" or "kill guard":
                    _world.Request(_life.Kill, new Kill(Find(how[5..])));
                    break;
                case "remove hero":
                    _world.Remove(_hero);
                    break;
                case "take away captain":
                    _world.Leave(Find("captain"));
                    break;
            }
            if (how == "kill guard")
            {
                RunUntil(() => _told.Contains(told));
                Run(9);
            }
            Run(1);

            Assert.AreSequenceEqual(["0 safe", told], _told.Where(static text => text != "no"), $"step {steps}");
            Assert.AreEqual(0, CountSafe());
            Assert.IsTrue(how != "skip" || MathF.Abs(X("captain") + 5) < 0.1f);
            List<EntityId> left = [];
            _world.View.FindRules(_world.Entity, left);
            Assert.IsEmpty(left);
            Assert.IsFalse(_scenes.TryGetCamera(_world.View, _friend, out _));
            foreach (EntityId who in new[] { _hero, _friend, Find("captain"), Find("guard") }.Where(_world.Exists))
            {
                Assert.IsEmpty(_world.View.GetClaims(who, _scenes.Holds).ToArray());
            }
            Assert.AreEqual(1, _scenes.CountOf(_world.View, new("gate")));
        }
    }

    [TestMethod]
    public void SceneIsTheSameHoweverTheCaseOfItsIdIsWritten()
    {
        Start("""{ "id": "gate_opens", "times": 1, "roles": { "captain": { "held": false } }, "steps": [{ "wait": 0.5 }] }""");
        Play("Gate_Opens");
        Run(2);
        Assert.AreEqual(LevelScenes.IsOnAlready, _world.Check(new Attach(_world.Entity, new PlayScene(new("gate_opens")))));

        Run(8);

        Assert.AreEqual(1, _scenes.CountOf(_world.View, new("gate_opens")));
        Assert.AreEqual(LevelScenes.HasHappened, _world.Check(new Attach(_world.Entity, new PlayScene(new("gate_opens")))));
    }

    [TestMethod]
    public void RunningScenesShowTheirStepsAndForWhomTheyWait()
    {
        Start("""
            { "id": "a", "roles": { "captain": {} }, "steps": [
              { "wait": 0.5 }, { "all": [{ "command": "walk", "who": "captain", "to": "left", "speed": 1 }, { "signal": "lever" }] }] },
            { "id": "b", "roles": { "captain": {} }, "waits": 9, "steps": [{ "wait": 1 }] }
            """);
        Play("a");
        Play("b");
        Run(8);

        List<RunningScene> found = [];
        _scenes.FindRunning(_world.View, found);
        Assert.HasCount(2, found);
        Assert.AreEqual(Find("captain"), found[0].Cast["captain"]);
        Assert.AreSequenceEqual(["steps[1]", "steps[1].all[0]", "steps[1].all[1]"], found[0].Lines.Select(static line => line.Place));
        Assert.AreEqual("walk", found[0].Lines[1].Step.Command);
        Assert.IsLessThan(_world.Tick, found[0].Lines[1].Since);
        Assert.IsNull(found[0].WaitsFor);
        Assert.Contains("'captain' is in another scene", found[1].WaitsFor!.Reason);

        _world.Request(_life.Kill, new Kill(Find("captain")));
        Run(1);
        AssertTold("a BrokenOff");
        // That somebody has died is no mistake.
        Assert.IsEmpty(_warnings);
    }

    [TestMethod]
    public void TriggerWhoseSceneLacksSomebodyDeadIsNoMistake()
    {
        Start("""{ "id": "by_trigger", "times": 1, "roles": { "captain": {} }, "steps": [{ "wait": 1 }] }""");
        Run(2);
        _world.Request(_life.Kill, new Kill(Find("captain")));
        Pull();
        Run(2);
        Assert.IsFalse(LevelScenes.IsOn(_world.View, new("by_trigger")));
        Assert.IsEmpty(_warnings);

        _world.Request(_life.Revive, new Revive(Find("captain"), 1));
        Run(1);
        Pull();
        Run(1);
        Assert.IsTrue(LevelScenes.IsOn(_world.View, new("by_trigger")));
        Pull();
        Run(15);
        Assert.IsFalse(LevelScenes.IsOn(_world.View, new("by_trigger")));
        Pull();
        Run(1);
        Assert.IsEmpty(_warnings);
    }

    [TestMethod]
    public void ConditionAsksHowFarTwoAreFromEachOther()
    {
        Start("""
            { "id": "a", "roles": { "captain": {}, "activator": {} }, "steps": [
              { "if": "not (distance(guard, left) < 5)", "then": [{ "command": "say", "text": "far" }], "else": [{ "command": "say", "text": "gone" }] },
              { "first": [{ "command": "walk", "who": "captain", "to": "right", "speed": 2 }, { "until": "distance(captain, \"Activator\") < 8" }] }] }
            """);
        Play("a");
        Run(2);
        AssertTold("far");
        Run(20);
        AssertTold("a Finished");
        Assert.AreEqual(-MathF.Sqrt(55), X("captain"), 0.5f);

        _world.Remove(Find("guard"));
        Play("a");
        Run(2);
        AssertTold("gone", "a Finished");
    }

    [TestMethod]
    public void StepWithAChanceIsDrawnOnceWhenItsTurnComes()
    {
        Start($$"""
            { "id": "a", "roles": { "activator": {} }, "steps": [
              { "command": "say", "text": "never", "chance": "activator.mood" }, { "steps": [{ "command": "say", "text": "never" }], "chance": 0 },
              { "chance": 0, "then": [{ "command": "say", "text": "never" }], "else": [{ "command": "say", "text": "else" }] },
              {{string.Join(", ", Enumerable.Repeat("""{ "command": "say", "text": "x", "chance": 0.4 }""", 100))}}] },
            { "id": "b", "steps": [{ "command": "ring", "bell": "lever", "chance": 0.5, "retryAfter": 0.1, "retries": 20, "ifFails": "end" }] }
            """);
        Play("a");
        Run(20);
        Assert.AreEqual("else", _told[0]);
        Assert.AreEqual("a Finished", _told[^1]);
        Assert.IsInRange(25, 55, _told.Count(static told => told == "x"));
        Assert.HasCount(_told.Count(static told => told == "x") + 2, _told);
        _told.Clear();

        _ringIsShut = true;
        HashSet<string> ends = [];
        for (int play = 0; play < 10 && ends.Count < 2; play++)
        {
            Play("b");
            Run(24);
            ends.Add(Assert.ContainsSingle(_told));
            _told.Clear();
        }

        Assert.HasCount(2, ends);
    }

    // Each line starts others and leads back to the one before without any time.
    [TestMethod]
    [DataRow("all")]
    [DataRow("first")]
    public void StepsInsideOfEachOtherThatTakeNoTimeAreAllDone(string inner)
    {
        string steps = """{ "command": "say", "text": "x" }""";
        for (int depth = 0; depth < 12; depth++)
        {
            string part = $$"""{ "steps": [{ "command": "say", "text": "x" }, {{steps}}, { "command": "say", "text": "x" }] }""";
            steps = $$"""{ "{{(depth % 2 == 0 ? inner : "all")}}": [{{part}}] }""";
        }
        Start($$"""{ "id": "a", "steps": [{{steps}}] }""");
        Play("a");
        Run(40);

        Assert.HasCount(26, _told);
        Assert.AreEqual("a Finished", _told[^1]);
    }

    [TestMethod]
    public void FactsOfAStepDoNotUndoWhatIsDoneAfterwards()
    {
        Start("""{ "id": "a", "steps": [{ "sets": [{ "fact": "ready", "to": true }, { "fact": "late", "to": true }] }], "afterwards": [{ "sets": [{ "fact": "late", "to": false }] }] }""");
        _world.Attach(_world.Entity, new StopsOnFact());
        Play("a");
        Run(3);

        Assert.AreEqual(0, _world.View.GetFact(_names["late"]));
    }

    [TestMethod]
    public void NextStepSeesAllThatFollowsFromTheOneBefore()
    {
        Start("""
            { "id": "b", "roles": { "captain": {} }, "steps": [{ "attach": { "rule": "safe" }, "to": "captain" }, { "command": "count_safe" }] },
            { "id": "a", "steps": [{ "sets": [{ "fact": "ready", "to": true }] }, { "command": "say", "text": "too late" }] }
            """);
        Play("b");
        Run(3);
        AssertTold("1 safe", "b Finished");

        _world.Attach(_world.Entity, new StopsOnFact());
        Play("a");
        Run(3);
        AssertTold("a BrokenOff");
    }

    // The last of them falls on each place where a line may have to wait for the next step of the world.
    [TestMethod]
    [TestCategory("Slow")]
    public void ManyStepsThatTakeNoTimeAreAllDone()
    {
        Start(string.Join(',', Enumerable.Range(1, 40).Select(static count =>
            $$"""{ "id": "a{{count}}", "steps": [{{string.Join(',', Enumerable.Range(0, count).Select(number => $$"""{ "command": "say", "text": "{{number}}" }"""))}}] }""")));
        for (int count = 1; count <= 40; count++)
        {
            Play($"a{count}");
            Run(6);

            Assert.HasCount(count + 1, _told);
            _told.Clear();
        }
    }

    private IReadOnlyList<ContentProblem> Declare(string scenes)
    {
        GameSetup setup = new(new MemoryContentFiles
        {
            ["facts/all.json"] = """[{ "id": "ready", "type": "flag" }, { "id": "late", "type": "flag" }, { "id": "fallen", "type": "number" }, { "id": "mood", "type": "number", "of": "actor" }]""",
            ["entities/all.json"] = $$"""[{{_entities}}{ "id": "man", "body": { "radius": 0.3, "height": 1.8 } }, { "id": "lever" }, { "id": "sword", "isItem": true, "marks": ["blade"], "takes": { "hand": 1 }{{_swordFalls}} }, { "id": "knight", "body": { "radius": 0.3, "height": 1.8 }, "equipment": "hands", "holds": [{ "item": "sword", "worn": true }] }, { "id": "dart", "projectile": { "speed": 10, "seconds": 3, "radius": 0.05, "gravity": 2 } }]""",
            ["skeletons/all.json"] = """
                [{ "id": "man", "massKilograms": 70, "bones": [
                   { "name": "hips", "radiusMeters": 0.12, "lengthMeters": 0.2, "restPosition": [0, 1, 0] },
                   { "name": "spine", "parent": "hips", "radiusMeters": 0.15, "lengthMeters": 0.3, "restPosition": [0, 0.25, 0], "swingRadians": 0.4 },
                   { "name": "leg", "parent": "hips", "radiusMeters": 0.07, "lengthMeters": 0.7, "restPosition": [0, 0, 0], "restOrientation": [0, 0, 1, 0], "swingRadians": 1 }] }]
                """,
            ["poses/all.json"] = $$"""[{ "id": "man", "skeleton": "man", "stands": "stand", "clips": { "stand": "{{WithLegAt(0)}}", "walk": "{{WithLegAt(LegOfStride)}}" } }]""",
            ["equipment/all.json"] = """[{ "id": "hands", "slots": { "main_hand": "hand", "off_hand": "hand" } }]""",
            ["pieces/hall.json"] = """[{ "id": "hall", "min": [-40, 0, -10], "max": [40, 6, 10] }]""",
            ["pieces/yard.json"] = _yard ?? "[]",
            ["pieces/cellar.json"] = _cellar ?? "[]",
            ["arrivals/all.json"] = "[]",
            ["levels/cave.json"] = $$"""
                [
                  { "id": "captain", "what": "{{_captain}}", "at": [-10, 0, 0] },
                  { "id": "guard", "what": "man", "at": [10, 0, 0] },
                  { "id": "lever", "what": "lever", "at": [0, 0, 5] },
                  { "id": "left", "volume": { "shape": { "kind": "box", "size": [1, 1, 1], "facing": 0 } }, "at": [-5, 0, 0] },
                  { "id": "right", "volume": { "shape": { "kind": "box", "size": [1, 1, 1], "facing": 0 } }, "at": [5, 0, 0] },
                  { "id": "far", "volume": { "shape": { "kind": "box", "size": [1, 1, 1], "facing": 0 } }, "at": [0, 0, -5] }
                ]
                """,
            ["abilities/all.json"] = $$"""
                [{{_moreAbilities}}{ "id": "zap", "marks": ["quick"], "targets": "enemy", "range": { "most": 30 }, "cooldown": { "seconds": 1 }, "do": [{ "attach": { "rule": "safe" }, "to": "user" }] },
                { "id": "bolt", "targets": "enemy", "range": { "most": 30 }, "windUp": 0.3, "do": [{ "attach": { "rule": "safe" }, "to": "user" }] },
                { "id": "chant", "targets": "enemy", "range": { "most": 30 }, "windUp": 60, "do": [{ "attach": { "rule": "safe" }, "to": "user" }] },
                { "id": "throw", "targets": "enemy", "range": { "most": 30 }, "windUp": 0.4, "do": [{ "shoot": { "what": "dart" } }], "onHit": [{ "strike": { "harm": [{ "kind": "piercing", "least": 5, "most": 5 }] } }] },
                { "id": "slash", "targets": "enemy", "range": { "most": 1.5 }, "windUp": 0.4, "recovery": 0.3, "do": [{ "strike": { "harm": [{ "kind": "slashing", "least": 5, "most": 5 }] } }] },
                { "id": "answer", "on": "harmed", "targets": "self", "windUp": 0.2, "do": [{ "attach": { "rule": "safe" }, "to": "user" }] }]
                """,
            ["timelines/all.json"] = $"[{_timelines}]",
            ["shots/all.json"] = """
                [
                  { "id": "door_view", "from": [0, 2, 0], "look": [0, 2, 10], "fieldOfView": 60 },
                  { "id": "table_view", "from": [10, 2, 0], "look": [20, 2, 0], "fieldOfView": 40 },
                  { "id": "tilted_view", "from": [10, 2, 0], "look": [20, 2, 0], "roll": 10 }
                ]
                """,
            ["lights/all.json"] = $"[{_lights}]",
            ["scenes/all.json"] = $"[\n{scenes}]",
            ["triggers/all.json"] = _otherTriggers is { } others ? $"[\n{others}]" : scenes.Contains("by_trigger", StringComparison.Ordinal)
                ? $$"""[{ "id": "lever_plays", "when": "{{_whenOfTrigger}}", "on": [{ "signal": "lever" }], "do": [{ "command": "play", "scene": "by_trigger" }] }]""" : "[]",
        });
        RuleSchemaBuilder rules = setup.Rules;
        _life = rules.AddLife(new Hundred());
        BodyMovement movement = rules.AddMovement(new MovementOptions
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
        ActorOrders orders = rules.AddOrders(new OrderOptions { Line = new StackId("orders") { IsLine = true }, GetSpeed = static (_, _) => 10 });
        setup.AddOrderCommands(orders);
        setup.AddHiding(movement);
        setup.AddSounds();
        setup.AddCameraShakes();
        rules.AddGroups(new GroupOptions());
        rules.AddVolumes(new VolumeOptions());
        _names = setup.Facts;
        _commands = setup.Commands;
        _signals = setup.Signals;
        _map = _yard is null ? null : setup.AddPieces();
        _arrivals = _map is null ? null : setup.AddArrivals(_map);
        rules.AddRule("safe", 1, new SafeRule());
        rules.AddRule("steady", 1, new SteadyRule());
        rules.AddRule("ring", 1, new RingRule(this));
        rules.AddRule("stops-on-fact", 1, new StopsOnFactRule(this));
        TellOperation<Said> say = new(static said => said.World);
        rules.AddOperation("say", say);
        setup.Commands.Add("say", [CommandParameter.Text("text")], say, static call => new Said(call.World.Entity, call.GetText("text")));
        setup.Commands.Add("count_safe", [], say, call => new Said(call.World.Entity, $"{CountSafe(call.World)} safe"));
        setup.Commands.Add("count_walks", [], say, call => new Said(call.World.Entity, $"{CountWalks(call.World)} walks"));
        setup.Commands.Add("name_thing", [CommandParameter.Definition("thing", id =>
        {
            _lookups++;
            return _levels.Find(id);
        })], say, call => new Said(call.World.Entity, call.GetDefinition<PlacedThing>("thing").Id.Value));
        setup.Commands.Add("ring", [CommandParameter.Somebody("bell")], static call => new Attach(call["bell"], new Ring()), waits: true);
        setup.Commands.Add("glide", [CommandParameter.Actor("who"), CommandParameter.Somebody("goal")], static call => new Attach(call["who"], new MoveTo(new Walk(new NavigationPlace(call.World.TryGetPosition(call["goal"], out Vector3 goal) ? goal : default), 1))), waits: true);
        setup.Commands.AddMovement("glide", "who", "goal", MovementKind.InItsOwnTime);
        EntityDefinitions entities = setup.AddEntities(new EntityOptions { GetStates = definition => definition.Body is null ? [] : [_life.WithFull()] });
        rules.AddItems(new ItemOptions());
        setup.AddEquipment(entities);
        _entityDefinitions = entities;
        setup.AddBelonging(entities);
        _levels = setup.AddLevels(entities);
        rules.AddProjectiles(new ProjectileOptions());
        setup.AddClocks();
        _abilities = setup.AddAbilities(new AbilityOptions
        {
            Life = _life,
            Orders = orders,
            Entities = entities,
            Actions = new StackId("actions") { IsLine = true },
            GetSpeed = static (_, _) => 4,
            TargetKinds = new Dictionary<string, Func<WorldView, EntityId, EntityId, bool>> { ["enemy"] = AreHostile },
        });
        _props = setup.AddStaging();
        rules.AddClaim("stunned", new ClaimOptions { HoldsTarget = true });
        setup.AddRagdolls(clipOf: static (world, who, lengths) => world.TryGetWalk(who, out _) ? new("walk", 0, 1, Repeats: true) : null);
        setup.AddKnockDown("stunned");
        setup.Commands.Add("kill", [CommandParameter.Actor("who")], _life.Kill, static call => new Kill(call["who"]));
        setup.AddBrain(new BrainOptions
        {
            Life = _life,
            Awareness = rules.AddAwareness(new AwarenessOptions { Life = _life, CanNotice = AreHostile }),
            Orders = orders,
            IsHostile = AreHostile,
            Abilities = _abilities,
        });
        _triggers = setup.AddTriggers(new TriggerOptions { Levels = _levels });
        _scenes = setup.AddScenes(new SceneOptions
        {
            Levels = _levels,
            StartedBy = _startedBy,
            Roles = new Dictionary<string, Func<WorldView, EntityId, EntityId>> { ["nearest"] = (_, _) => Find(_nearest), ["spot"] = (_, who) => Find(who == _hero ? "left" : who == _friend ? "right" : "far") },
            Refuse = (world, who) => !world.TryGetName(who, out DefinitionId name) || !_busy.Contains(name.Value) ? null
                : _refuseThrows ? throw new NotSupportedException("a fault of the game") : new Refusal("busy") { Kind = new("test:busy") },
        });
        return setup.TryBuild(out _schema!, out IReadOnlyList<ContentProblem> problems) ? [] : problems;
    }

    private static bool AreHostile(WorldView world, EntityId one, EntityId other) =>
        world.TryGetName(one, out DefinitionId name) && world.TryGetName(other, out DefinitionId its)
            && ((name.Value, its.Value) is ("captain", "guard") or ("guard", "captain"));

    private void Start(string scenes, bool declares = true)
    {
        if (declares)
        {
            IReadOnlyList<ContentProblem> problems = Declare(scenes);
            Assert.IsEmpty(problems, string.Join('\n', problems));
        }
        World world = new(_schema, TicksPerSecond, seed: 1, navigator: FlatGround.CreateNavigator(), physics: new(_ground, Ragdolls: _ragdolls), logger: new Warnings(_warnings, _notes, ThrowsNow));
        EntityId group = world.Create(new NewEntity { IsGroup = true });
        _hero = CreateAt(world, 0, group);
        _friend = CreateAt(world, 2, group);
        _levels.Create(world, "cave");
        _triggers.Begin(world);
        Take(world);
        Run(1);
    }

    private EntityId CreateAt(World world, float x, EntityId group) => world.Create(new NewEntity
    {
        Body = new CylinderShape(0.3f, 1.8f),
        Place = new NavigationPlace(new Vector3(x, 0, 3)),
        States = [_life.WithFull()],
        Rules = [new Member(group)],
    });

    public void Dispose()
    {
        _regions?.Dispose();
        _ragdolls?.Dispose();
        _ground?.Dispose();
    }

    private void Take(World world)
    {
        _world = world;
        TakeRegions();
        new CueEvents(
            new Presentation.Cues.Cues([]),
            who => world.View.TryGetPlace(who, out NavigationPlace place) ? place.Position : null,
            static (_, _) => default,
            (moment, choice) => _told.Add($"{choice.Sound!.Name}{(world.View.TryGetName(moment.Who, out DefinitionId name) ? $" of {name}" : "")}{(moment.Place is { } at ? $" at {at.X:0} {at.Z:0}" : "")}{(choice.Sound is { Volume: not 1 } or { Pitch: not 1 } ? $" {choice.Sound.Volume} {choice.Sound.Pitch}" : "")}")).Attach(world);
        _world.Events.Listen<EnteredVolume>(_ => _entered++);
        ListenToBlows(world);
        _world.Events.Listen<Said>(told => _told.Add(told.Event.Text));
        _world.Events.Listen<CameraShaken>(told => _told.Add(string.Create(CultureInfo.InvariantCulture,
            $"shaken {told.Event.Strength} {told.Event.Seconds} s{(told.Event.Point is { } from ? $" at {from.X:0} {from.Z:0}" : "")}{(told.Event.Reach is { } reach ? $" within {reach}" : "")}{(told.Event is { Swells: { } swells } shaken ? $" in full to {shaken.InnerReach} of {shaken.MeasuredFrom} by {shaken.Move} of {shaken.Axes} {swells} times" : "")}")));
        _world.Events.Listen<CameraReturned>(told => _told.Add($"camera back in {told.Event.Flight?.Seconds ?? 0} s"));
        _world.Events.Listen<SceneEnded>(told => _told.Add($"{told.Event.Scene} {told.Event.How}"));
    }

    private World Load(byte[] save) => World.Load(_schema, save, navigator: FlatGround.CreateNavigator(), physics: new(_ground, Ragdolls: _ragdolls), logger: new Warnings(_warnings, _notes, ThrowsNow));

    private bool ThrowsNow()
    {
        bool throws = _logThrows;
        _logThrows = false;
        return throws;
    }

    private void Play(string scene) => Play(scene, _hero);

    private void Play(string scene, EntityId activator) => _world.Attach(_world.Entity, new PlayScene(new(scene)) { Activator = activator });

    private void Pull() => _world.Request(_signals, new Signal(Find("lever"), _hero));

    private EntityId Find(string name) => _world.View.TryFind(new(name), out EntityId found) ? found : default;

    private float X(string name) => _world.View.GetPlace(Find(name)).Position.X;

    private EntityId GroupOfHero() => _world.View.TryGetGroup(_hero, out EntityId group) ? group : default;

    private static int CountWalks(WorldView world)
    {
        List<EntityId> rules = [];
        world.FindRules<MoveTo>(rules);
        return rules.Count;
    }

    private int CountSafe() => CountSafe(_world.View);

    private static int CountSafe(WorldView world)
    {
        List<EntityId> rules = [];
        world.FindRules<Safe>(rules);
        return rules.Count;
    }

    private void Run(int steps)
    {
        for (; steps > 0; steps--)
        {
            StepRegions();
            _world.Step();
            _world.Events.Deliver();
            Assert.IsEmpty(_world.Errors, string.Join('\n', _world.Errors));
            Take(Load(Save()));
        }
    }

    private void RunUntil(Func<bool> isSo)
    {
        for (int steps = 0; !isSo(); steps++)
        {
            Assert.IsLessThan(10 * TicksPerSecond, steps, "It never came.");
            Run(1);
        }
    }

    private void AssertTold(params string[] expected)
    {
        Assert.AreSequenceEqual(expected, _told);
        _told.Clear();
    }

    private byte[] Save() => Save(_world);

    private static byte[] Save(World world)
    {
        StateSnapshot snapshot = world.CreateSnapshot();
        world.CopyTo(snapshot);
        return snapshot.ToJson();
    }
}
