// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using Ore.Characters.Equipment;
using Ore.Content;
using Ore.Content.Formulas;
using Ore.Content.Tests;
using Ore.Navigation;
using Ore.Navigation.DotRecast;
using Ore.Physics.Shapes;
using Ore.Simulation.Abilities;
using Ore.Simulation.Actors;
using Ore.Simulation.Amounts;
using Ore.Simulation.Attributes;
using Ore.Simulation.Combat;
using Ore.Simulation.Commands;
using Ore.Simulation.Definitions;
using Ore.Simulation.Facts;
using Ore.Simulation.Groups;
using Ore.Simulation.Items;
using Ore.Simulation.Movement;
using Ore.Simulation.Orders;
using Ore.Simulation.Projectiles;
using Ore.Simulation.Rules;
using Ore.Simulation.Setup;
using Ore.Simulation.Spawning;
using Ore.Simulation.State;
using Ore.Simulation.Statuses;
using Ore.Simulation.Things;
using Ore.Simulation.Volumes;
using Ore.Simulation.Waiting;

namespace Ore.Simulation.Tests.Abilities;

// A floor of 40 m by 40 m, on which the user stands at 0. Everybody has 100 life and 50 mana, and all who are not the user are enemies.
[TestClass]
public sealed partial class AbilityTests
{
    private const string OfChain = "\"targets\": \"enemy\", \"range\": { \"most\": 5 }, \"do\": [{ \"chain\": { \"most\": 3, \"within\": 5, ";

    private const string Blow = """
        "id": "blow", "targets": "enemy", "range": { "most": 1 }, "takesPlace": true, "windUp": 0.3, "recovery": 0.3, "repeats": true,
        "do": [{ "strike": { "harm": [{ "kind": "steel", "least": 10 }] } }]
        """;

    private const string Bolt = """
        "id": "bolt", "targets": "enemy", "range": { "least": 2, "most": "8 + 2 * user.level" }, "costs": { "mana": 20 }, "marks": ["fire"],
        "cooldown": { "seconds": 2, "shared": ["bolts"] }, "windUp": 0.5, "recovery": 0.5, "stoppedBy": ["silenced"],
        "needs": [{ "if": "not target.is_wet", "reason": "wet" }],
        "do": [{ "strike": { "harm": [{ "kind": "fire", "least": "10 * user.level" }] } }, { "attach": { "rule": "note" }, "to": "target" }]
        """;

    private const string Sip = """
        "id": "sip", "targets": "self", "isImmediate": true, "do": [{ "gives": { "mana": 20 }, "to": "user" }]
        """;

    private static readonly NavigationMesh Floor = NavigationMesh.Build(
        new NavigationGeometry
        {
            // No way leads to the other side of the river.
            Vertices =
            [
                new(-20, 0, -20), new(-20, 0, 20), new(20, 0, 20), new(20, 0, -20),
                new(24, 0, -20), new(24, 0, 20), new(40, 0, 20), new(40, 0, -20),
            ],
            Triangles = [0, 1, 2, 0, 2, 3, 4, 5, 6, 4, 6, 7],
            TriangleLayers = [1, 1, 1, 1],
        },
        new NavigationMeshSettings());

    private static readonly StackId Line = new("orders") { IsLine = true };

    private readonly record struct FullMana(EntityId Of);

    private sealed class Hundred(AbilityTests test) : Value<FullLife>
    {
        private readonly AbilityTests _test = test;

        protected internal override void Describe(in FullLife question, QuestionScope scope) => scope.AddTarget(question.Of);

        protected internal override double GetBase(in FullLife question, WorldView world) => _test.Call("full life", 100);
    }

    private sealed class Fifty(AbilityTests test) : Value<FullMana>
    {
        private readonly AbilityTests _test = test;

        protected internal override void Describe(in FullMana question, QuestionScope scope) => scope.AddTarget(question.Of);

        protected internal override double GetBase(in FullMana question, WorldView world) => _test.Call("full mana", 50);
    }

    private sealed record Note : RuleParameters;

    private sealed class NoteRule : Rule<Note>;

    private sealed record Scar : RuleParameters;

    private sealed class ScarRule : Rule<Scar>
    {
        protected internal override Lifetime? GetLifetime(Scar parameters) => Lifetime.UntilRemoved;
    }

    private sealed record Warded : RuleParameters;

    private sealed class WardedRule : Rule<Warded>, IRefuse<Strike>
    {
        private static readonly Refusal Warding = new("only silver harms it") { Kind = new("game:warded") };

        public Refusal? Refuse(RuleAnswer rule, in Strike request, Role role) => role.IsTarget ? Warding : null;
    }

    private sealed record LeavesNothing : RuleParameters;

    private sealed class LeavesNothingRule : Rule<LeavesNothing>, IRefuse<Attach>
    {
        public Refusal? Refuse(RuleAnswer rule, in Attach request, Role role) => role.IsTarget && request.Parameters is LeftBehind ? new Refusal("nothing stays") : null;
    }

    private sealed record Holds(string What) : RuleParameters;

    private sealed class HoldsRule(ConditionKind stunned, ConditionKind silenced) : Rule<Holds>
    {
        private readonly ConditionKind _stunned = stunned;
        private readonly ConditionKind _silenced = silenced;

        protected internal override IEnumerable<Claim> GetClaims(Holds parameters, EntityId owner) =>
            [(parameters.What == "stunned" ? _stunned : _silenced).On(owner)];
    }

    private sealed record Resists : RuleParameters;

    private sealed class ResistsRule : Rule<Resists>, IContribute<HoldResistance>
    {
        public void Contribute(RuleAnswer rule, in HoldResistance question, Role role, Contributions to)
        {
            if (role.IsTarget)
            {
                to.Add(1);
            }
        }
    }

    /// <summary>Does something to its owner as soon as they have paid, or as soon as they begin.</summary>
    private sealed record Curse(string What, bool AtStart = false) : RuleParameters;

    private sealed class CurseRule(Life life) : Rule<Curse>, IReactInRole<AbilityPaid, AsSource>, IReactTo<AbilityStarted>
    {
        private readonly Life _life = life;

        public void ReactInRole(RuleContext rule, in AbilityPaid happened, AsSource role)
        {
            if (!Parameters(rule).AtStart)
            {
                Act(rule);
            }
        }

        public void React(RuleContext rule, in AbilityStarted happened)
        {
            if (Parameters(rule).AtStart)
            {
                Act(rule);
            }
        }

        private void Act(RuleContext rule)
        {
            if (Parameters(rule).What == "killed")
            {
                rule.Request(_life.Kill, new Kill(rule.Owner));
            }
            else if (Parameters(rule).What == "removed")
            {
                rule.Remove(rule.Owner);
            }
            else
            {
                rule.Attach(new Attach(rule.Owner, new Holds("stunned")), out _);
            }
        }
    }

    private readonly List<string> _told = [];
    private string _moreEntities = "";
    private bool _throwsOnError = true;
    private bool _fails;
    private string _moreStatuses = "";
    private bool _spawns;
    private Func<WorldView, EntityId, EntityId, bool>? _meets;
    private readonly HashSet<(EntityId, EntityId)> _peaces = [];
    private string? _attributes;
    private float _switchSeconds;
    private float _spareRange = 0.8f;
    private float _spareShare;
    private float? _halfWidth;
    private float _level = 2;
    private readonly HashSet<EntityId> _crates = [];
    private readonly HashSet<EntityId> _led = [];
    private BlowSteps? _steps;
    private double _attackLimit = double.PositiveInfinity;
    private OrderOptions _orderOptions = new() { Line = Line };
    private bool _stunEndsSteps;
    private readonly List<ChainSetOff> _setOffs = [];
    private readonly List<ChainArrived> _arrivals = [];
    private string _contentAmounts = """[{ "id": "focus", "most": 10 }]""";
    private RuleSchema _schema = null!;
    private Life _life = null!;
    private FactNames _names = null!;
    private ConditionKind _stunned = null!;
    private EntityDefinitions _entities = null!;
    private Hands _hands = null!;
    private bool _isArmed;
    private readonly List<StrikeRefused> _refusedBlows = [];
    private readonly List<Died> _deaths = [];
    private string? _startedAt;
    private bool _hasClocks = true;
    private bool _hasMechanisms;
    private bool _leavesCreated;
    private Func<NewEntity, NewEntity>? _changesCreated;
    private readonly List<double> _blows = [];
    private readonly List<Vector3> _pushes = [];
    private Amount _mana = null!;
    private FlagKind _made = null!;
    private Simulation.Abilities.Abilities _abilities = null!;
    private GameStatuses _statuses = null!;
    private World _world = null!;
    private WorldPhysics? _physics;
    private EntityId _user;
    private EntityId _enemy;

    private WorldView View => _world.View;

    private double Mana => View.Get(_user, _mana);

    private double EnemyLife => View.Get(_enemy, _life);

    [TestMethod]
    public void WrongAbilityIsAProblem() => AssertEachIsAProblem(
        [
            new(""" "targets": [] """, "for nobody"),
            new(""" "targets": "foe", "range": { "most": 5 } """, "no kind of target 'foe'"),
            new(""" "targets": "enemy" """, "needs a range"),
            new(""" "targets": "self", "refuses": "point" """, "a 'point' is nobody"),
            new(""" "targets": "self", "do": [{ "attach": { "rule": "note" }, "to": "held" }] """, "'held' is only for somebody or a place that a command names"),
            new(""" "targets": "self", "needs": [{ "if": "held.power > 1", "reason": "weak" }] """, "'held' is only for somebody"),
            new(""" "targets": "self", "isImmediate": true, "windUp": 0.2 """, "without 'windUp'"),
            new(""" "targets": "enemy", "range": { "most": 5 }, "isImmediate": true, "takesPlace": true """, "without 'takesPlace'"),
            new(""" "targets": "self", "usableWhileHeld": true """, "only with 'isImmediate'"),
            new(""" "targets": "enemy", "range": { "most": "target.level" } """, "only the 'user'"),
            new(""" "targets": "enemy", "range": { "most": 5, "spare": -1 } """, "not below 0"),
            new(""" "targets": "enemy", "range": { "most": 5, "least": -1 } """, "not below 0"),
            new(""" "targets": "enemy", "range": { "most": 5, "spare": "target.level" } """, "only the 'user'"),
            new(""" "targets": "enemy", "range": { "most": 5, "settlesAt": 1.5 } """, "a share of the wind-up"),
            new(""" "targets": "self", "moveEndsUntil": -0.5 """, "a share of the wind-up"),
            new(""" "targets": "self", "moveEndsUntil": 0.5, "moveEnds": false """, "no 'moveEndsUntil'"),
            new(""" "targets": "self", "costs": { "rage": 5 } """, "no amount 'rage'"),
            new(""" "targets": "self", "stoppedBy": ["rooted"] """, "no condition 'rooted'"),
            new(""" "targets": "self", "repeats": true """, "every step"),
            new(""" "targets": "point", "range": { "most": 5 }, "do": [{ "strike": { "harm": [{ "kind": "fire", "least": 5 }] } }] """, "only for points"),
            new(""" "targets": "self", "do": [{ "strike": {} }] """, "GetWeapon"),
            new(""" "targets": "self", "do": [{ "strike": { "harm": [{ "least": 5, "most": -1 }] } }] """, "not below 0"),
            new(""" "targets": "self", "do": [{ "strike": { "harm": [{ "least": 1 }, { "least": 1 }, { "least": 1 }, { "least": 1 }, { "least": 1 }, { "least": 1 }, { "least": 1 }, { "least": 1 }, { "least": 1 }] } }] """, "at most 8"),
            new(""" "targets": "self", "leaves": { "create": "wolf", "seconds": -1 } """, "not below 0"),
            new(""" "targets": "self", "leaves": { "create": "wolf", "after": -1, "until": [] } """, "not below 0"),
            new(""" "targets": "self", "ai": { "reaches": 2 } """, "'area'"),
            new(""" "targets": "self", "do": [{ "gives": { "life": 5 }, "to": "user" }] """, "no amount 'life'"),
            new(""" "targets": "self", "do": [{ "gives": { "mana": 5 } }] """, "'to'"),
            new(""" "targets": "self", "do": [{ "harms": { "amount": 5 }, "to": "user" }] """, "'harms' needs 'over'"),
            new(""" "targets": "self", "do": [{ "harms": { "amount": 5 }, "to": "user", "over": 3, "again": "extends" }] """, "'extends'"),
            new(""" "targets": "self", "do": [{ "harms": { "amount": 5 }, "to": "user", "over": 3, "again": "joins" }] """, "'joins'"),
            new(""" "targets": "self", "on": "hit" """, "'hit'"),
            new(""" "targets": "self", "on": "emptied" """, "need 'of'"),
            new(""" "targets": "self", "on": "struck", "of": "mana" """, "'on' of 'emptied'"),
            new(""" "targets": "self", "on": "filled", "of": "rage" """, "no amount 'rage'"),
            new(""" "targets": "self", "on": ["struck", "emptied"], "of": "mana", "do": [{ "gives": { "mana": "harm.done" }, "to": "user" }] """, "'strikes' or 'kills'"),
            new(""" "targets": "self", "chance": 0.5 """, "'on'"),
            new(""" "targets": "self", "on": "struck", "chance": 1.5 """, "from 0 to 1"),
            new(""" "targets": "self", "ai": { "weight": -1 } """, "not below 0"),
            new(""" "targets": "self", "do": [{ "strike": { "harm": [{ "least": 5 }], "hitChance": 2 } }] """, "from 0 to 1"),
            new(""" "targets": "enemy", "range": { "most": "5 + distance" }, "do": [{ "strike": { "harm": [{ "least": 5 }] } }] """, "without a target"),
            new(""" "targets": "self", "do": [{ "strike": { "harm": [{ "least": 5, "chance": -0.1 }] } }] """, "from 0 to 1"),
            new(""" "targets": "point", "range": { "most": 5 }, "leaves": { "create": "wolf", "seconds": "target.level" } """, "without a target"),
            new($$""" {{OfChain}}"counts": "enemy", "seconds": 1, "speed": 5, "do": [{ "gives": { "mana": 1 }, "to": "target" }] } }] """, "'seconds' or 'speed'"),
            new($$""" {{OfChain}}"counts": "enemy", "do": [{ "shoot": { "what": "ball" } }] } }], "onHit": [{ "gives": { "mana": 1 }, "to": "user" }] """, "shot in a 'chain'"),
            new(""" "targets": "self", "do": [{ "area": { "sphere": 5, "counts": "self", "do": [{ "chain": { "most": 3, "within": 5, "counts": "self", "do": [{ "gives": { "mana": 1 }, "to": "user" }] } }] } }] """, "neither in an 'area'"),
            new(""" "targets": "self", "do": [{ "chain": { "most": 33, "within": 5, "counts": "self", "do": [{ "gives": { "mana": 1 }, "to": "user" }] } }] """, "from 1 to 32"),
            new(""" "targets": "self", "do": [{ "gives": { "mana": "turn" }, "to": "user" }] """, "only within a 'chain'"),
            new(""" "targets": "enemy", "range": { "most": 5 }, "on": "struck", "runsIn": { "speed": 5, "to": 1 } """, "does not walk"),
            new(""" "targets": "self", "do": [{ "gives": { "mana": "harm.done" }, "to": "user" }] """, "'strikes' or 'kills'"),
            new(""" "targets": "self", "on": "dies", "do": [{ "gives": { "mana": "harm.life_lost" }, "to": "user" }] """, "'strikes' or 'kills'"),
            new(""" "targets": "self", "on": "struck", "windUp": "harm.done" """, "'strikes' or 'kills'"),
            new(""" "targets": "self", "on": "struck", "do": [{ "area": { "sphere": "harm.done", "counts": "enemy", "do": [{ "attach": { "rule": "note" }, "to": "target" }] } }] """, "size of an area"),
        ],
        static members => members.Contains("\"do\"", StringComparison.Ordinal) ? members : $$"""{{members}}, "do": [{ "attach": { "rule": "note" }, "to": "user" }] """);

    [TestMethod]
    public void CooldownWithoutClocksIsAProblem()
    {
        _hasClocks = false;

        ContentProblem problem = Assert.ContainsSingle(Build("""
            "id": "a", "targets": "self", "cooldown": { "seconds": 1 }, "do": [{ "attach": { "rule": "note" }, "to": "user" }]
            """));

        Assert.AreEqual("$[0].cooldown", problem.JsonPath);
        Assert.Contains("AddClocks", problem.Message);
    }

    [TestMethod]
    public void AmountThatTheGameGivesTooIsAProblem()
    {
        _contentAmounts = """[{ "id": "Mana", "most": 10 }]""";

        ContentProblem problem = Assert.ContainsSingle(Build(Bolt));

        Assert.AreEqual(("amounts/all.json", "$[0].id"), (problem.Path, problem.JsonPath));
    }

    // The limit only goes down.
    [TestMethod]
    [DoNotParallelize]
    public void LoadingAWorldAllocatesLittle()
    {
        Start(4, Bolt);
        byte[] save = Save();
        Load();

        Assert.IsLessThan(400_000, Allocations.During(() => Load()));

        World Load() => World.Load(_schema, save, navigator: new DotRecastNavigator(Floor));
    }

    [TestMethod]
    public void OnlyTheirGroupReachesWhoeverIsHiddenAndNoTarget()
    {
        Start(enemyAt: 8, Fireball, Bolt, """
            "id": "fog", "targets": "point", "range": { "most": 15 }, "do": [{ "area": { "sphere": 2, "counts": "enemy", "do": [{ "attach": { "rule": "note" }, "to": "target" }] } }]
            """);
        EntityId other = Create(10);
        EntityId friend = Create(12);
        EntityId group = _world.Create(new NewEntity { IsGroup = true });
        _world.Attach(_enemy, new Member(group));
        _world.Attach(friend, new Member(group));
        _world.Attach(_user, new Member(_world.Create(new NewEntity { IsGroup = true })));
        Use("bolt");
        Run(2);
        _world.Attach(_enemy, new Hidden { Targetable = false });
        Run(1);
        AssertTold("started bolt", "ended bolt: Failed", "refused bolt: ore:gone");
        Assert.AreEqual(Refusal.NotTargetable.Kind, Check("bolt", new(_enemy))!.Kind);
        Assert.AreEqual(Refusal.Gone.Kind, View.Check(new Attach(_user, new Approach(_enemy, 1, 3)))!.Kind);

        // It flies through them and bursts beside them.
        Assert.IsNull(_abilities.Use(_world, _user, Find("fireball"), new(new NavigationPlace(new Vector3(10, 0, 0)))));
        BlowNumbers blow = new([new HarmRange(new("steel"), 10, 10)]);
        _world.Request(_life.Strike, new Strike(_enemy, _user, blow));
        Run(12);
        Assert.AreEqual(80, View.Get(other, _life), 5);
        Assert.AreEqual(100, EnemyLife);
        Assert.IsNull(_abilities.Use(_world, _user, Find("fog"), new(new NavigationPlace(new Vector3(9, 0, 0)))));
        Run(2);
        Assert.IsTrue(Has(other, typeof(Note)));
        Assert.IsFalse(Has(_enemy, typeof(Note)));

        _world.Request(_life.Strike, new Strike(_enemy, friend, blow));
        Assert.IsNull(_abilities.Check(View, friend, Find("bolt"), new(_enemy)));
        Run(1);
        Assert.AreEqual(90, EnemyLife);

        _world.Attach(_enemy, new Show());
        Run(1);
        Assert.IsNull(Use("bolt"));
        RunUntil("harmed by bolt");
        Assert.AreEqual(70, EnemyLife);
    }

    [TestMethod]
    [DataRow("", 10)]
    [DataRow(", \"beat\": 0.1", 2)]
    public void WhatAnAbilityCostsIsBackAfterAsManyBeatsAsItTakes(string beat, int steps)
    {
        _contentAmounts = $$"""[{ "id": "stamina", "most": 2, "regains": 10{{beat}} }]""";
        _moreEntities = """{ "id": "runner", "body": { "radius": 0.4, "height": 1.8 }, "amounts": ["stamina"] }, """;
        Start(enemyAt: 5, """ "id": "dash", "targets": "self", "costs": { "stamina": 2 }, "isCosmetic": true """);
        _user = _world.Create(_entities.Make(new DefinitionId("runner"), new NavigationPlace(new Vector3(0, 0, 4))));
        Run(3);
        Assert.IsNull(_abilities.Use(_world, _user, Find("dash"), new(_user)));
        RunUntil("used dash");

        int waited = 0;
        for (; Check("dash", new(_user)) is { } why; waited++)
        {
            Assert.AreEqual(AbilityReasons.TooExpensive, why.Kind);
            Run(1);
        }
        Assert.AreEqual(steps, waited);
    }

    [TestMethod]
    public void EachReasonHasItsKindAndItsNumber()
    {
        Start(enemyAt: 5, Bolt, """ "id": "hail", "targets": ["enemy", "point"], "range": { "most": 5 }, "costs": { "mana": 60 }, "cooldown": { "seconds": 1, "shared": ["bolts"] }, "do": [{ "attach": { "rule": "note" }, "to": "user" }] """);
        Assert.AreEqual(AbilityReasons.WrongTarget, Check("bolt", new(_user))!.Kind);
        Assert.AreEqual(AbilityReasons.WrongTarget, Check("bolt", new(new NavigationPlace(new Vector3(3, 0, 0))))!.Kind);
        Refusal expensive = Check("hail", new(_enemy))!;
        Assert.AreEqual((AbilityReasons.TooExpensive, 60, new DefinitionId("mana")), (expensive.Kind, expensive.Number, expensive.Of));
        // The one who asks is a button, which knows no target.
        Assert.IsNull(Check("bolt", null));
        EntityId silence = _world.Attach(_user, new Holds("silenced"));
        Assert.AreEqual(AbilityReasons.CannotAct, Check("bolt", null)!.Kind);
        _world.End(silence);
        EntityId stun = _world.Attach(_user, new Holds("stunned"));
        Assert.AreEqual(AbilityReasons.CannotAct, Check("bolt", null)!.Kind);
        _world.End(stun);

        Use("bolt");
        Run(6);
        foreach (string name in (string[])["bolt", "hail"])
        {
            Refusal waits = Check(name, null)!;
            Assert.AreEqual(AbilityReasons.CoolingDown, waits.Kind);
            Assert.AreEqual(2, waits.Number!.Value, 0.15);
        }
        _world.PutBodies([new BodyPlacement(_enemy, new(new Vector3(1.5f, 0, 0)))]);
        Run(20);
        Assert.AreEqual(AbilityReasons.TooNear, Check("bolt", new(_enemy))!.Kind);
        _world.Request(_life.Kill, new Kill(_enemy));
        Run(1);
        Assert.AreEqual(AbilityReasons.WrongTarget, Check("bolt", new(_enemy))!.Kind);
    }

    [TestMethod]
    public void EffectCanLetSomebodyElseUseAnAbilityOnce()
    {
        Start(enemyAt: 2, Blow, """ "id": "taunt", "targets": "enemy", "range": { "most": 5 }, "do": [{ "command": "use", "who": "target", "ability": "blow", "target": "user" }] """);
        Use("taunt");
        Run(30);
        Assert.AreEqual(90, View.Get(_user, _life));
        Assert.IsFalse(Has(_enemy, typeof(UseAbility)));
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void HarmEndsItOnlyIfItSaysSo(bool isBlow)
    {
        Start(enemyAt: 5, Bolt, Bolt.Replace("\"id\": \"bolt\"", "\"id\": \"prayer\", \"harmEnds\": true", StringComparison.Ordinal));
        foreach ((string name, string end) in (ReadOnlySpan<(string, string)>)[("prayer", "Failed"), ("bolt", "Finished")])
        {
            Use(name);
            Run(3);
            if (isBlow)
            {
                _world.Request(_life.Strike, new Strike(_user, _enemy, new BlowNumbers([new HarmRange(default, 5, 5)])));
            }
            else
            {
                _world.Request(_life.Harm, new Harm(_user, 5) { Source = _enemy });
            }
            Run(12);
            Assert.Contains($"ended {name}: {end}", _told);
        }
    }

    [TestMethod]
    public void TheAbilitiesOfSomebodyCountAsChangedWhenTheyLearnOrUseOneAlone()
    {
        Start(enemyAt: 5, Bolt);
        ChangeAspect abilities = _schema.ChangeAspects.Abilities;
        uint before = View.GetRevision(_user, abilities);

        _world.Attach(_user, new KnownAbilities([new(Find("bolt"))]));
        _world.Land();
        uint learned = View.GetRevision(_user, abilities);
        _world.Request(_life.Harm, new Harm(_user, 1));
        _world.Land();

        Assert.AreNotEqual(before, learned);
        Assert.AreEqual(learned, View.GetRevision(_user, abilities));
        // Without the save and load of Run, which begins the numbers anew.
        void Wait(int steps)
        {
            for (; steps > 0; steps--)
            {
                _world.Step();
            }
        }
        Use("bolt");
        Wait(1);
        Assert.AreNotEqual(learned, View.GetRevision(_user, abilities));
        Wait(12);
        uint used = View.GetRevision(_user, abilities);
        Wait(15);
        Assert.AreNotEqual(used, View.GetRevision(_user, abilities), "the cooldown ended");
    }

    [TestMethod]
    public void RulesChangeTheNumbersOfThoseTheyMeanWithALeastShare()
    {
        Start(enemyAt: 5, Blow, Bolt, Fireball);
        AbilityDefinition bolt = Find("bolt");
        _world.Attach(_user, new KnownAbilities([new(bolt), new(Find("blow"))]));
        _world.Attach(_user, new ChangeAbilities(AbilityNumbers.Cost) { Marks = [new("fire")], Share = -0.5 });
        _world.Attach(_user, new ChangeAbilities(AbilityNumbers.Range) { Marks = [new("ice")], Add = 10 });
        _world.Attach(_user, new ChangeAbilities(AbilityNumbers.Area) { Add = 1 });
        _world.Land();
        Assert.AreEqual((4f, null), (_abilities.GetAreaRadius(View, _user, Find("fireball")), _abilities.GetAreaRadius(View, _user, bolt)));
        Assert.AreEqual(("mana", 10d, AbilityHolder.User), Assert.ContainsSingle(_abilities.GetCosts(View, _user, bolt)));
        Assert.AreEqual(12f, _abilities.GetRange(View, _user, bolt));
        _world.Attach(_user, new ChangeAbilities(AbilityNumbers.Cost) { Factor = 0 });
        _world.Land();
        Assert.AreEqual(("mana", 4d, AbilityHolder.User), Assert.ContainsSingle(_abilities.GetCosts(View, _user, bolt)));
        List<AbilityDefinition> known = [];
        Simulation.Abilities.Abilities.FindKnown(View, _user, known);
        Assert.AreSequenceEqual(["bolt", "blow"], known.Select(static ability => ability.Id.ToString()));
    }

    [TestMethod]
    public void ACostAndACooldownBelowNothingAreNothing()
    {
        Start(enemyAt: 5, """
            "id": "shout", "targets": "self", "costs": { "mana": "10 - 10 * user.level" }, "cooldown": { "seconds": "10 - 10 * user.level" }, "do": [{ "attach": { "rule": "note" }, "to": "user" }]
            """);
        AbilityDefinition shout = Find("shout");
        Assert.AreEqual((0d, 0f), (Assert.ContainsSingle(_abilities.GetCosts(View, _user, shout)).Cost, _abilities.GetCooldown(View, _user, shout)));
    }

    [TestMethod]
    public void KnownAbilitySaysWhoGivesIt()
    {
        Start(enemyAt: 5, Blow, Bolt);
        _world.Attach(_user, new KnownAbilities([new(Find("blow"))]));
        KnownAbilities ofItem = new([new(Find("bolt")), new(Find("blow"))]);
        EntityId staff = _world.Create(new NewEntity { Item = new NewItem(_user, SlotSet.Of(0)), Rules = [ofItem] });
        _world.Create(new NewEntity { Item = new NewItem(_user), Rules = [ofItem] });
        _world.Land();
        List<KnownAbility> known = [];
        Simulation.Abilities.Abilities.FindKnown(View, _user, known);
        Assert.AreSequenceEqual([new(Find("blow"), _user), new(Find("bolt"), staff), new(Find("blow"), staff)], known);
    }

    [TestMethod]
    public void OrderThatBreaksOffAWindUpIsCarriedOut()
    {
        Start(enemyAt: 2, Blow, Blow.Replace("\"id\": \"blow\"", "\"id\": \"kick\"", StringComparison.Ordinal));
        Use("blow");
        RunUntil("started blow");
        _world.Attach(_user, Simulation.Abilities.Abilities.MakeOrder(Find("kick"), new(_enemy)));
        RunUntil("used kick");
        Assert.AreSequenceEqual(["started blow", "ended blow: Cancelled", "started kick", "used kick"], _told.Take(4));
    }

    [TestMethod]
    public void CostCanAskWhatTheUserHolds()
    {
        Start(enemyAt: 5, """ "id": "one", "targets": "self", "isCosmetic": true, "costs": { "mana": "user.holds(ring) ? 5 : 10" } """, """ "id": "two", "inherits": "one", "costs": { "mana": { "amount": "user.holds(bow) ? 7 : 10" } } """);
        Assert.AreEqual(10, Assert.ContainsSingle(_abilities.GetCosts(_world.View, _user, Find("one"))).Cost);
        Assert.Contains("'rinng'", Assert.ContainsSingle(Build(""" "id": "one", "targets": "self", "isCosmetic": true, "costs": { "mana": "user.holds(rinng) ? 5 : 10" } """)).Message);
    }

    [TestMethod]
    public void GroupPaysAndWaitsTogether()
    {
        Start(enemyAt: 2, """
            "id": "rally", "targets": "self", "costs": { "mana": { "amount": 20, "of": "group" } }, "cooldown": { "seconds": 1, "of": "group" },
            "do": [{ "attach": { "rule": "note" }, "to": "user" }]
            """);
        AbilityDefinition rally = Find("rally");
        Assert.AreEqual(AbilityReasons.TooExpensive, _abilities.Use(_world, _user, rally, new(_user))!.Kind);

        EntityId group = _world.Create(new NewEntity { IsGroup = true, States = [_mana.WithValue(30)] });
        _world.Attach(_user, new Member(group));
        _world.Attach(_enemy, new Member(group));
        _world.Land();
        Assert.IsNull(_abilities.Use(_world, _user, rally, new(_user)));
        Run(2);
        AssertTold("started rally", "used rally");
        Assert.AreEqual((10d, 50d), (View.Get(group, _mana), Mana));
        Assert.AreEqual(AbilityReasons.CoolingDown, _abilities.Use(_world, _enemy, rally, new(_enemy))!.Kind);
        Run(12);
        Assert.AreEqual(AbilityReasons.TooExpensive, _abilities.Use(_world, _enemy, rally, new(_enemy))!.Kind);
    }

    [TestMethod]
    public void EachWorldKeepsItsOwnWeighingsSinceTwoMayStepOnTwoThreads()
    {
        Start(enemyAt: 2, Blow);
        AbilityDefinition blow = Find("blow");
        World other = new(_schema, ticksPerSecond: 10, seed: 1, navigator: new DotRecastNavigator(Floor));
        AbilityWeighing first = _abilities.WeighTargets(View, _user, blow);
        first.Dispose();
        using AbilityWeighing elsewhere = _abilities.WeighTargets(other.View, _user, blow);
        Assert.AreNotSame(first, elsewhere);
        using AbilityWeighing again = _abilities.WeighTargets(View, _user, blow);
        Assert.AreSame(first, again);
    }

    [TestMethod]
    public void TwoWorldsOfOneSetOfRulesStepOnTwoThreads()
    {
        const int Kinds = 8;
        _moreStatuses = string.Concat(Enumerable.Range(0, Kinds).Select(static kind => $$"""{ "id": "slow_{{kind}}", "values": { "by": "source.power" } }, """));
        string gives = string.Join(", ", Enumerable.Range(0, Kinds).Select(static kind => $$"""{ "attach": { "rule": "statuses:active", "status": "slow_{{kind}}" }, "to": "user" }"""));
        for (int round = 0; round < 5; round++)
        {
            Assert.IsEmpty(Build($""" "id": "slows", "targets": "self", "do": [{gives}] """));
            using Barrier together = new(2);
            Exception?[] faults = new Exception?[2];
            int[] given = new int[2];
            Thread[] threads = [.. Enumerable.Range(0, 2).Select(index => new Thread(() => faults[index] = Record(() => given[index] = StepWith(together))))];
            Array.ForEach(threads, static thread => thread.Start());
            Array.ForEach(threads, static thread => thread.Join());
            Assert.IsNull(faults[0] ?? faults[1], $"round {round}");
            CollectionAssert.AreEqual(new[] { Kinds, Kinds }, given);
        }

        int StepWith(Barrier together)
        {
            World world = new(_schema, ticksPerSecond: 10, seed: 1) { ThrowsOnRuleError = true };
            EntityId user = world.Create(new NewEntity { States = [_life.WithFull(), _mana.WithFull()], Body = new CylinderShape(0.4f, 1.8f) });
            world.Land();
            Assert.IsNull(_abilities.Use(world, user, Find("slows"), new(user)));
            Assert.IsTrue(together.SignalAndWait(TimeSpan.FromSeconds(10)));
            for (int step = 0; step < 3; step++)
            {
                world.Step();
            }
            List<PresentStatus> found = [];
            GameStatuses.Find(world.View, user, found);
            return found.Count;
        }

        static Exception? Record(Action act)
        {
            try
            {
                act();
                return null;
            }
            catch (Exception exception)
            {
                return exception;
            }
        }
    }

    [TestMethod]
    public void WhoeverJoinedFirstGoesOnIfTwoOfAGroupAreOnTheirWay()
    {
        Start(enemyAt: 9, Blow.Replace("\"windUp\"", "\"ai\": { \"apart\": 0 }, \"windUp\"", StringComparison.Ordinal));
        EntityId second = Create(-3);
        EntityId group = _world.Create(new NewEntity { IsGroup = true });
        _world.Attach(_user, new Member(group));
        _world.Attach(second, new Member(group));
        _world.Land();
        AbilityDefinition blow = Find("blow");
        Assert.IsNull(_abilities.Use(_world, _user, blow, new(_enemy)));
        Assert.IsNull(_abilities.Use(_world, second, blow, new(_enemy)));
        _world.Land();
        Assert.IsNull(_abilities.Weigh(View, _user, blow, new(_enemy), out _));
        Assert.AreEqual(AbilityReasons.NoUse, _abilities.Weigh(View, second, blow, new(_enemy), out _)!.Kind);
    }

    [TestMethod]
    public void AbilityGivesAndTakesAmounts()
    {
        Start(enemyAt: 2, """
            "id": "drain", "targets": "enemy", "range": { "most": 5 },
            "do": [{ "gives": { "mana": "-10 * user.level" }, "to": "target" }, { "gives": { "mana": "5 * target.level" }, "to": "user" }]
            """);
        // Whoever is full gets no more.
        _world.ChangeAmount(new(_user, _mana, 5));
        _world.ChangeAmount(new(_user, _mana, -30));
        Use("drain");
        Run(1);
        Assert.AreEqual((35, 30), (Mana, View.Get(_enemy, _mana)));
    }

    [TestMethod]
    [DoNotParallelize]
    public void StatusHasAllForAButtonAlsoAfterASave()
    {
        Start(enemyAt: 5, Bolt, Courage);
        AbilityDefinition courage = Find("courage");
        Assert.IsFalse(_abilities.GetStatus(View, _user, courage).IsOn);
        _abilities.Use(_world, _user, courage, new(_user));
        Run(4);
        AbilityStatus on = _abilities.GetStatus(View, _user, courage);
        Assert.AreEqual((true, true, 5f, 0), (on.IsOn, on.CanBeUsed, on.Cooldown!.Value.Of, on.Costs.Count));
        Assert.IsTrue(on.Cooldown.Value.Seconds is > 4 and < 5);

        _world.ChangeAmount(new(_user, _mana, -10));
        Run(1);
        Assert.AreEqual(10, Mana);
        AbilityStatus bolt = _abilities.GetStatus(View, _user, Find("bolt"));
        Assert.AreEqual((AbilityReasons.TooExpensive, false, null), (bolt.Why!.Kind, bolt.CanBeUsed, bolt.Cooldown));
        Assert.AreEqual(20, Assert.ContainsSingle(bolt.Costs).Cost);

        List<(string Name, double Cost, AbilityHolder Of)> costs = [("mana", 1, AbilityHolder.User)];
        AbilityStatus same = _abilities.GetStatus(View, _user, Find("bolt"), costs);
        Assert.AreEqual((bolt.Why.Kind, 20), (same.Why!.Kind, Assert.ContainsSingle(same.Costs).Cost));
        _world.ChangeAmount(new(_user, _mana, 20));
        Run(1);
        (WorldView view, AbilityDefinition ability) = (View, Find("bolt"));
        Assert.AreEqual(0, Allocations.WhenWarm(() => _abilities.GetStatus(view, _user, ability, costs)));
    }

    [TestMethod]
    public void AmountOfTheContentCanBeSpent() =>
        Assert.IsEmpty(Build(""" "id": "aim", "targets": "self", "costs": { "focus": 5 }, "do": [{ "gives": { "focus": 2 }, "to": "user" }] """));

    private void Strike(EntityId target, EntityId source, double harm = 1) =>
        _world.Request(_life.Strike, new Strike(target, source, new BlowNumbers([new HarmRange(default, harm, harm)])));

    private Condition ParseCondition(string text) => Parse<Condition>(text);

    private T Parse<T>(string text)
    {
        JsonSerializerOptions options = new() { TypeInfoResolver = new DefaultJsonTypeInfoResolver() };
        foreach (JsonConverter converter in _names.CreateConverters())
        {
            options.Converters.Add(converter);
        }
        return JsonSerializer.Deserialize<T>(JsonSerializer.Serialize(text), options)!;
    }

    [TestMethod]
    [DataRow("self", """ "do": [{ "attach": { "rule": "statuses:active", "status": "blessing" }, "to": "target" }] """)]
    [DataRow("self", """ "do": [{ "attach": { "rule": "statuses:active", "status": "blessing" }, "to": "user" }] """)]
    [DataRow("self", """ "leaves": { "attach": { "rule": "statuses:active", "status": "blessing" }, "to": "user", "seconds": 5 } """)]
    [DataRow("self", """ "do": [{ "command": "give_status", "who": "user", "status": "blessing" }] """)]
    [DataRow("enemy", """ "do": [{ "command": "give_status", "who": "target", "status": "blessing" }] """)]
    public void WhoeverUsesAnAbilityIsTheSourceOfWhatItGivesAlsoToThemselves(string targets, string does)
    {
        Start(enemyAt: 2, $$""" "id": "bless", "targets": "{{targets}}", "range": { "most": 5 }, {{does}} """);
        EntityId gets = targets == "self" ? _user : _enemy;
        Assert.IsNull(_abilities.Use(_world, _user, Find("bless"), new(gets)));
        Run(3);

        List<PresentStatus> found = [];
        GameStatuses.Find(View, gets, found);
        PresentStatus blessing = Assert.ContainsSingle(found);
        List<StatusDose> doses = [];
        GameStatuses.FindDoses(View, blessing.Use, doses);
        Assert.AreEqual((_user, 12.0), (blessing.Source, Assert.ContainsSingle(doses).Amount));
    }

    private void AssertEachIsAProblem(WrongRecord[] abilities, Func<string, string>? write = null) =>
        WrongRecords.AssertEachIsAProblem("abilities/all.json", records => Build(records[1..^1]), abilities, write);

    private IReadOnlyList<ContentProblem> Build(params string[] abilities)
    {
        MemoryContentFiles files = new()
        {
            ["abilities/all.json"] = $"[\n{string.Join(',', abilities.Select(static one => $"{{{one}}}"))}]",
            ["amounts/all.json"] = _contentAmounts,
            ["statuses/all.json"] = $"[{_moreStatuses}" + """{ "id": "blessing", "values": { "might": "2 + source.power" }, "gives": { "heals": { "rule": "ore:heal-over-time", "amount": "value(might)" } } }]""",
            ["equipment/all.json"] = """
                [{ "id": "human", "slots": { "main": "hand", "off": "hand", "other_main": "hand", "other_off": "hand", "claw_1": "hand", "claw_2": "hand", "claw_3": "hand", "claw_4": "hand" },
                   "sets": [["main", "off"], ["other_main", "other_off"], ["claw_1", "claw_2", "claw_3", "claw_4"]] }]
                """,
            ["items/hands.json"] = """
                { "hands": "hand", "grips": ["blade", "maul", "shield"], "strikes": ["blade", "maul"], "fallback": "unarmed",
                  "stances": [{ "off": "shield", "stance": "guard" }, { "main": "blade", "off": "blade", "stance": "dual" }, { "main": "maul", "off": "empty", "stance": "heavy" }] }
                """,
            ["entities/all.json"] = $$"""
                [{{_moreEntities}}{ "id": "ball", "projectile": { "speed": 20, "seconds": 2, "radius": 0.2 } },
                 { "id": "archer", "body": { "radius": 0.4, "height": 1.8 }, "equipment": "human", "holds": [{ "item": "ring", "slots": ["main"] }, { "item": "bow", "slots": ["off"] }] },
                 { "id": "bow", "isItem": true, "takes": { "hand": 1 } },
                 { "id": "ring", "isItem": true, "takes": { "hand": 1 }, "needs": [{ "if": "1 > 2", "reason": "weak" }], "rules": { "bonus": { "rule": "ore:harm-bonus", "share": 5 } } },
                 { "id": "fighter", "body": { "radius": 0.4, "height": 1.8 }, "equipment": "human", "holds": [{ "item": "sword", "slots": ["main"] }, { "item": "dagger", "slots": ["off"] },
                   { "item": "axe", "slots": ["other_main"] }, { "item": "shield", "slots": ["other_off"] }] },
                 { "id": "spider", "body": { "radius": 0.4, "height": 1.8 }, "equipment": "human", "holds": [{ "item": "sword", "slots": ["claw_1"] }, { "item": "dagger", "slots": ["claw_2"] },
                   { "item": "axe", "slots": ["claw_3"] }, { "item": "knife", "slots": ["claw_4"] }] },
                 { "id": "knife", "isItem": true, "takes": { "hand": 1 }, "marks": ["blade"] },
                 { "id": "giant", "body": { "radius": 0.4, "height": 1.8 }, "equipment": "human", "holds": [{ "item": "maul", "worn": true }] },
                 { "id": "sword", "isItem": true, "takes": { "hand": 1 }, "marks": ["blade"] }, { "id": "dagger", "isItem": true, "takes": { "hand": 1 }, "marks": ["blade"] },
                 { "id": "axe", "isItem": true, "takes": { "hand": 1 }, "marks": ["blade"] }, { "id": "shield", "isItem": true, "takes": { "hand": 1 }, "marks": ["shield"] }, { "id": "maul", "isItem": true, "takes": { "hand": 2 }, "marks": ["maul"] },
                 { "id": "wolf", "body": { "radius": 0.4, "height": 1 } },
                 { "id": "aura", "volume": { "shape": { "kind": "sphere", "size": [6, 6, 6], "facing": 0 } } }]
                """,
        };
        if (_attributes is not null)
        {
            files["attributes/all.json"] = _attributes;
        }
        GameSetup setup = new(files);
        if (_attributes is not null)
        {
            setup.AddAttributes();
        }
        setup.Facts.AddName(new GameName("user.level", FormulaType.Number, _ => Call("level", _level)));
        setup.Facts.AddActorNumber("power", (_, who) => Call("power", who == _user ? 10 : 1, share: 0.2));
        setup.Facts.AddActorNumber("breaks", (_, who) => _crates.Contains(who) ? 1 : 0);
        setup.Facts.AddActorFlag("is_led", (_, who) => _led.Contains(who));
        setup.Facts.AddName(new GameName("pace", FormulaType.Number, static _ => 2));
        setup.Facts.AddName(new GameName("target.level", FormulaType.Number, _ => Call("target level", 3, share: 0.2)));
        setup.Facts.AddName(new GameName("target.is_wet", FormulaType.Flag, _ => Call("wet", 0)));
        RuleSchemaBuilder rules = setup.Rules;
        rules.AddVolumes(new VolumeOptions());
        rules.AddProjectiles(new ProjectileOptions { Meets = _calls is null ? _meets : (_, _, _) => Call("meets", true) });
        _made = rules.States.AddFlag("made");
        rules.AddItems(new ItemOptions { SwitchSeconds = (_, _) => Call("switch", _switchSeconds, share: 0.2) });
        _life = rules.AddLife(new Hundred(this), steps: _steps);
        setup.AddHarmBonuses(_life);
        setup.AddLifeEffects(_life);
        _statuses = setup.AddStatuses();
        _names = setup.Facts;
        _mana = rules.AddAmount("mana", new Fifty(this), static who => new FullMana(who));
        if (_manaPerSecond is { } rate)
        {
            rules.AddRegaining(_mana, new ManaRate(rate), pauseSeconds: 5);
        }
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
            AgentTypes = [new() { Radius = 0.4f, Height = 1.8f, StandingLayers = 1, PathLayers = 1 }],
        });
        ActorOrders orders = rules.AddOrders(_orderOptions with { AttackLimit = (_, _) => Call("attack limit", _attackLimit, share: 0.1) });
        if (_hasClocks)
        {
            setup.AddClocks();
        }
        rules.AddGroups(new GroupOptions());
        rules.AddControl();
        setup.AddAmounts();
        ConditionKind stunned = rules.AddClaim("stunned", new ClaimOptions { HoldsTarget = true, EndsSteps = _stunEndsSteps });
        ConditionKind silenced = rules.AddClaim("silenced");
        _stunned = stunned;
        ConditionKind asleep = rules.AddClaim("asleep", new ClaimOptions { HoldsTarget = true, NewOrders = NewOrdersWhileHeld.TakenForLater });
        setup.AddHolds(stunned, asleep);
        setup.AddHiding();
        if (_hasMechanisms)
        {
            setup.AddMechanisms();
        }
        rules.AddRule("resists", 1, new ResistsRule());
        rules.AddRule("absorbs", 1, new AbsorbsRule());
        rules.AddRule("note", 1, new NoteRule());
        rules.AddRule("slays", 1, new SlaysRule(_life));
        rules.AddRule("vanishes", 1, new VanishesRule());
        rules.AddRule("scar", 1, new ScarRule());
        rules.AddRule("warded", 1, new WardedRule());
        rules.AddRule("leaves-nothing", 1, new LeavesNothingRule());
        rules.AddRule("holds", 1, new HoldsRule(stunned, silenced));
        rules.AddRule("commands", 1, new CommandsRule());
        rules.AddRule("curse", 1, new CurseRule(_life));
        rules.AddRule("gives-way", 1, new GivesWayRule());
        setup.Commands.Add("fails", [CommandParameter.Somebody("who")], static _ => Fail());
        _entities = setup.AddEntities(new EntityOptions { GetStates = made => made.Body is null ? [] : [_life.WithFull()] });
        if (_spawns)
        {
            setup.AddSpawners(new SpawnerOptions { Entities = _entities });
        }
        setup.AddEquipment(_entities);
        _hands = setup.AddHands(_entities);
        _abilities = setup.AddAbilities(new AbilityOptions
        {
            GetWeapon = _isArmed ? (world, who, index) => Call("weapon", GetWeapon(world, who, index), share: 0.4) : null,
            GetShotStart = _calls is null ? null : (world, who) => Call("shot start", world.GetPlace(who).Position + new Vector3(0, 1.4f, 0)),
            Life = _life,
            Orders = orders,
            Entities = _entities,
            Actions = new StackId("actions") { IsLine = true },
            ChangeCreated = _changesCreated is { } change ? (_, _, made) => change(made) : _leavesCreated ? null : (_, _, made) => _fails ? throw new NotSupportedException("a fault of the game")
                : Call("created", made with { States = [.. made.States, _made.AsValue()], Rules = [.. made.Rules, new Note()] }),
            GetSpeed = (_, _) => Call("speed", 3f, share: 0.2),
            TargetKinds = new Dictionary<string, Func<WorldView, EntityId, EntityId, bool>>
            {
                ["enemy"] = (_, user, target) => Call("enemy", user != target && !_crates.Contains(target) && !_peaces.Contains((user, target))),
                ["fragile"] = (_, user, target) => _fails ? throw new NotSupportedException("a fault of the game") : user != target,
                ["breakable"] = (_, _, target) => _crates.Contains(target),
            },
            Amounts = new Dictionary<string, Amount> { ["mana"] = _mana },
            Conditions = [silenced, asleep],
            SpareRange = _spareRange,
            SpareShare = _spareShare,
            GetHalfWidth = _halfWidth is { } width ? (_, _) => Call("half width", width, share: 0.2) : null,
        });
        _waits = setup.AddWaitOrders(orders, _abilities, _statuses, new() { Conditions = [stunned] });
        setup.TryBuild(out _schema!, out IReadOnlyList<ContentProblem> problems);
        return problems;
    }

    private static PutBodies Fail() => throw new NotSupportedException("a fault of the game");

    private void Start(float enemyAt, params string[] abilities)
    {
        IReadOnlyList<ContentProblem> problems = Build(abilities);
        Assert.IsEmpty(problems, string.Join('\n', problems));
        Take(new World(_schema, ticksPerSecond: 10, seed: 1, navigator: new DotRecastNavigator(Floor), physics: _physics));
        _user = Create(0);
        _enemy = Create(enemyAt);
        Run(1);
    }

    private EntityId Create(float x, float facing = 0, float z = 0) => _world.Create(new NewEntity
    {
        States = [_life.WithFull(), _mana.WithFull()],
        Body = new CylinderShape(0.4f, 1.8f),
        Place = new(new Vector3(x, 0, z)),
        Facing = facing,
    });

    private void Take(World world)
    {
        _world = world;
        _world.ThrowsOnRuleError = _throwsOnError;
        _world.Events.Listen<AbilityStarted>(told => _told.Add($"started {told.Event.Ability}"));
        _world.Events.Listen<AbilityStarted>(told => _startedAt = told.Event.AttachmentPoint?.Name);
        _world.Events.Listen<AbilityUsed>(told => _told.Add($"used {told.Event.Ability}"));
        _world.Events.Listen<AbilityMissed>(told => _told.Add($"missed {told.Event.Ability}: {told.Event.Why.Kind}"));
        _world.Events.Listen<AbilityEnded>(told => _told.Add($"ended {told.Event.Ability}: {told.Event.Reason}"));
        _world.Events.Listen<AbilityRefused>(told => _told.Add($"refused {told.Event.Ability}: {told.Event.Why.Kind}"));
        _world.Events.Listen<SetChosen>(told => _told.Add($"set {told.Event.After}"));
        _world.Events.Listen<ChainSetOff>(told => _setOffs.Add(told.Event));
        _world.Events.Listen<ChainArrived>(told => _arrivals.Add(told.Event));
        _world.Events.Listen<AbilityTelegraphed>(told => _signs.Add(told.Event));
        _world.Events.Listen<Died>(told => _deaths.Add(told.Event));
        _world.Events.Listen<Ended>(told => _ends[told.Rule] = told.Event);
        _world.Events.Listen<Intercepted>(NoteIntercepted);
        _world.Events.Listen<ProjectileDeflected>(told =>
        {
            if (told.Target == told.Event.By && View.IsVolume(told.Event.By))
            {
                _turnedByDomes.Add((told.Event.By, told.Event.Point));
            }
        });
        _world.Events.Listen<ProjectileHit>(told =>
        {
            // The one struck and the target are told too.
            if (told.Target == told.Event.Projectile)
            {
                _hitByShots.Add(told.Event.Body);
            }
        });
        _world.Events.Listen<StrikeRefused>(told => _refusedBlows.Add(told.Event));
        _world.Events.Listen<Struck>(told => _blows.Add(told.Event.Outcome.Left));
        _world.Events.Listen<Struck>(told => _pushes.Add(told.Event.Outcome.Push));
        _world.Events.Listen<Struck>(told => _told.Add($"harmed by {told.Event.Outcome.Context.Ability}"));
    }

    // Saves and loads the world after each step. A listener that a test adds is gone with the world of before, so add it in Take.
    private void Run(int steps)
    {
        for (; steps > 0; steps--)
        {
            _world.Step();
            _world.Events.Deliver();
            Take(World.Load(_schema, Save(), navigator: new DotRecastNavigator(Floor), physics: _physics));
        }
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

    private void RunUntil(string told)
    {
        for (int steps = 0; !_told.Contains(told); steps++)
        {
            Assert.IsLessThan(100, steps, $"'{told}' did not come after: {string.Join(", ", _told)}");
            Run(1);
        }
    }

    private AbilityDefinition Find(string name) => _abilities.Find(new(name))!;

    private Refusal? Check(string name, AbilityTarget? target)
    {
        _world.Land();
        return _abilities.Check(View, _user, Find(name), target);
    }

    private Refusal? Use(string name, bool isOnce = false)
    {
        _world.Land();
        Refusal? why = _abilities.Use(_world, _user, Find(name), new(_enemy), isOnce);
        _world.Land();
        return why;
    }

    private EntityId[] FindMade()
    {
        List<EntityId> found = [];
        View.FindWith(_made, found);
        return [.. found];
    }

    private OrderReply Order(PlayerOrders orders, string name, AbilityTarget target, OrderPress press = OrderPress.Pressed) =>
        orders.Give(_abilities.UseOrder, _user, new AbilityOrder(Find(name), target) { InPlace = true }, new OrderGiving(Press: press));

    private void Walk() => _world.Attach(_user, new MoveTo(new Walk(new NavigationPlace(new Vector3(0, 0, -8)), 3)));

    private bool Has(EntityId who, Type rule)
    {
        List<EntityId> rules = [];
        View.FindRules(who, rules);
        return rules.Exists(one => View.GetParameters(one).GetType() == rule);
    }

    private void AssertTold(params string[] expected)
    {
        Assert.AreSequenceEqual(expected, _told);
        _told.Clear();
    }
}
