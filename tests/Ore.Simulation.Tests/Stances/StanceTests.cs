// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using System.Text.Json;
using Ore.Content;
using Ore.Content.Tests;
using Ore.Navigation;
using Ore.Navigation.DotRecast;
using Ore.Simulation.Abilities;
using Ore.Simulation.Actors;
using Ore.Simulation.Commands;
using Ore.Simulation.Definitions;
using Ore.Simulation.Facts;
using Ore.Simulation.Groups;
using Ore.Simulation.Movement;
using Ore.Simulation.Orders;
using Ore.Simulation.Rules;
using Ore.Simulation.Setup;
using Ore.Simulation.Stances;
using Ore.Simulation.State;

namespace Ore.Simulation.Tests.Stances;

/// <summary>A party of a hero, who leads, and two companions. What a stance gives is a note with a name, and each test saves and loads after each step.</summary>
[TestClass]
public sealed class StanceTests
{
    private static readonly NavigationMesh Floor = NavigationMesh.Build(
        new NavigationGeometry { Vertices = [new(-20, 0, -20), new(-20, 0, 20), new(20, 0, 20), new(20, 0, -20)], Triangles = [0, 1, 2, 0, 2, 3], TriangleLayers = [1, 1] },
        new NavigationMeshSettings());

    private sealed class Hundred : Value<FullLife>
    {
        protected internal override void Describe(in FullLife question, QuestionScope scope) => scope.AddTarget(question.Of);

        protected internal override double GetBase(in FullLife question, WorldView world) => 100;
    }

    private sealed record Note(string Text) : RuleParameters;

    private sealed class NoteRule : Rule<Note>
    {
        protected internal override bool IsLasting(Note parameters) => true;
    }

    private sealed record Writes(string Text) : RuleParameters;

    private sealed class WritesRule : Rule<Writes>, IReactTo<Attached>
    {
        protected internal override bool IsLasting(Writes parameters) => true;

        public void React(RuleContext rule, in Attached happened) => rule.Attach(rule.Owner, new Note(Parameters(rule).Text), Lasts.WithRule);
    }

    private RuleSchema _schema = null!;
    private Life _life = null!;
    private EntityDefinitions _entities = null!;
    private GroupStances _stances = null!;
    private FactNames _facts = null!;
    private GameCommands _commands = null!;
    private Simulation.Abilities.Abilities _abilities = null!;
    private World _world = null!;
    private EntityId _party, _hero, _anna, _bert;

    [TestInitialize]
    public void Start()
    {
        Assert.AreEqual("", string.Join('\n', Build()));
        _world = new World(_schema, ticksPerSecond: 10, seed: 1, navigator: new DotRecastNavigator(Floor)) { ThrowsOnRuleError = true };
        _party = _world.Create(_entities.Make(new DefinitionId("party")));
        (_hero, _anna, _bert) = (Create(0), Create(2), Create(4));
        foreach (EntityId who in (EntityId[])[_hero, _anna, _bert])
        {
            _world.Attach(who, new Member(_party));
        }
        Run();
    }

    [TestMethod]
    public void AChangeReachesTheGroupAndEveryoneButTheLeaderInOneStep()
    {
        Assert.AreEqual("line | own led | own defends | own defends", All());

        Set(_party, "hold");
        Run();
        Assert.AreEqual("circle | own | own holds | own holds", All());
        Assert.AreEqual("hold", _stances.Find(_world.View, _anna)!.Id.Value);

        // The same again begins nothing anew.
        EntityId note = NotesOf(_anna)[1];
        Set(_party, "hold");
        Run();
        Assert.IsTrue(_world.View.Exists(note));
        Assert.AreEqual(new DefinitionId("ore:same-as-present"), _world.Check(_stances.Set, new SetStance(_party, new("hold")))?.Kind);
        Assert.AreEqual(new DefinitionId("stances:not-offered"), _world.Check(_stances.Set, new SetStance(_party, new("secret")))?.Kind);
    }

    [TestMethod]
    public void WhoeverLeadsHasNoneOfTheMembersAndTheOneBeforeHasThemAgain()
    {
        _world.SetLeader(new SetLeader(_party, _anna));
        Run();

        Assert.AreEqual("line | own defends | own led | own defends", All());
    }

    [TestMethod]
    public void WhoeverLeavesLosesThemAndWhoeverJoinsHasThePresentOnes()
    {
        Set(_party, "hold");
        Run();
        _world.End(_world.View.GetMembership(_bert));
        Run();
        Assert.AreEqual("own", Of(_bert));

        _world.Attach(_bert, new Member(_party));
        Run();
        Assert.AreEqual("own holds", Of(_bert));
    }

    [TestMethod]
    public void AStanceForOneMemberAloneStaysWithThemWhoeverLeads()
    {
        Set(_hero, "defend");
        Set(_party, "hold");
        Run();
        Assert.AreEqual("circle | own defends | own holds | own holds", All());

        _world.SetLeader(new SetLeader(_party, _anna));
        Run();
        Assert.AreEqual("circle | own defends | own | own holds", All());

        Set(_hero, "");
        Run();
        Assert.AreEqual("circle | own holds | own | own holds", All());
    }

    [TestMethod]
    public void TheDeadHaveTheStanceOfTheDayOnceTheyAreBack()
    {
        _world.Request(_life.Kill, new Kill(_anna));
        Run();
        Set(_party, "hold");
        Run();
        _world.Request(_life.Revive, new Revive(_anna, 1));
        Run();
        Assert.AreEqual("own holds", Of(_anna));

        _world.Request(_life.Kill, new Kill(_anna));
        Run();
        _world.Request(_life.Revive, new Revive(_anna, 1));
        Run();
        Assert.AreEqual("own holds", Of(_anna));
    }

    [TestMethod]
    public void WhoeverIsSummonedHasThoseForTheSummonedAlsoBySomebodySummoned()
    {
        EntityId wolf = Summon(_anna);
        Assert.AreEqual("own with defenders", Of(wolf));
        EntityId pup = Summon(wolf);
        Assert.AreEqual("own with defenders", Of(pup));

        Set(_party, "hold");
        Run();
        Assert.AreEqual(("own", "own"), (Of(wolf), Of(pup)));

        Set(_anna, "defend");
        Run();
        Assert.AreEqual(("own with defenders", "own with defenders"), (Of(wolf), Of(pup)));

        // A stance that says nothing of the summoned gives them what the members have.
        Set(_anna, "mark");
        Run();
        Assert.AreEqual(("own marked", "own marked"), (Of(wolf), Of(pup)));

        _world.End(_world.View.GetMembership(_anna));
        Run();
        Assert.AreEqual(("own", "own"), (Of(wolf), Of(pup)));
    }

    [TestMethod]
    public void AnAbilityCanSetTheStanceOfTheGroupOrOfTheUserAlone()
    {
        Use(_anna, "all_hold");
        Assert.AreEqual("circle | own | own holds | own holds", All());

        Use(_anna, "i_defend");
        Assert.AreEqual("circle | own | own defends | own holds", All());
    }

    [TestMethod]
    public void WhatAStanceGivesIsNotInARecordButTheStanceOfTheMemberIs()
    {
        Assert.IsFalse(_entities.TryTakeRecord(_world.View, _anna, out _));

        Set(_anna, "mark");
        Run();
        Assert.AreEqual("own marked", Of(_anna));
        ThingRecord record = _entities.TakeRecord(_world.View, _anna);
        _world.Remove(_anna);
        _anna = _world.Create(_entities.Make(record, new NavigationPlace(new Vector3(2, 0, 0))));
        Run();
        Assert.AreEqual("own", Of(_anna));

        _world.Attach(_anna, new Member(_party));
        Run();
        Assert.AreEqual("line | own led | own marked | own defends", All());
    }

    [TestMethod]
    public void AGroupNeedsAStanceAndOnlyAGroupHasThem()
    {
        IReadOnlyList<ContentProblem> problems = Build("""
            , { "id": "none", "isGroup": true, "rules": { "stances": { "rule": "stances:offered", "of": [] } } },
              { "id": "loner", "rules": { "stances": { "rule": "stances:offered", "of": ["hold"] } } }
            """);

        Assert.AreEqual(
            "a group has at least one stance / Only a group has stances, and this is no group.",
            string.Join(" / ", problems.Select(static problem => problem.Message).Order(StringComparer.Ordinal).Reverse()));
    }

    [TestMethod]
    public void APackChoosesTheFirstStanceThatFitsAndComesBackToAnotherWithTime()
    {
        (EntityId pack, EntityId[] members) = StartPack("cautious", 4);
        Assert.AreEqual("defend", _stances.Find(_world.View, pack)!.Id.Value);

        _world.Request(_life.Kill, new Kill(members[1]));
        Run(2);
        Assert.AreEqual("mark", _stances.Find(_world.View, pack)!.Id.Value);
        _world.Remove(members[1]);
        Run(45);
        Assert.AreEqual("defend", _stances.Find(_world.View, pack)!.Id.Value);

        // Two of four, of whom one is gone from the world.
        _world.Request(_life.Kill, new Kill(members[2]));
        Run(50);
        Assert.AreEqual("hold", _stances.Find(_world.View, pack)!.Id.Value);
        _world.Request(_life.Revive, new Revive(members[2], 1));
        Run(2);
        Assert.AreEqual("defend", _stances.Find(_world.View, pack)!.Id.Value);
    }

    [TestMethod]
    public void AFactOfTheGroupAndASortOfMemberChangeTheChoiceAtOnce()
    {
        (EntityId pack, EntityId[] members) = StartPack("led", 2);
        Assert.AreEqual("defend", _stances.Find(_world.View, pack)!.Id.Value);

        Use(members[1], "alarm_all");
        Assert.AreEqual("hold", _stances.Find(_world.View, pack)!.Id.Value);

        _world.SetFact(new SetFact(_facts["alarm"], 0, pack));
        EntityId boss = _world.Create(_entities.Make(new DefinitionId("boss"), new NavigationPlace(new Vector3(8, 0, 0))));
        Run(2);
        Assert.IsTrue(_world.View.TryGetGroup(boss, out EntityId joined) && joined == pack);
        Assert.AreEqual("mark", _stances.Find(_world.View, pack)!.Id.Value);
        _world.Request(_life.Kill, new Kill(boss));
        Run(2);
        Assert.AreEqual("defend", _stances.Find(_world.View, pack)!.Id.Value);
    }

    [TestMethod]
    public void ADrawnStanceStaysUntilTheMembersChange()
    {
        (EntityId pack, EntityId[] members) = StartPack("moody", 12);
        HashSet<string> drawn = [];
        foreach (EntityId member in members[..10])
        {
            string before = _stances.Find(_world.View, pack)!.Id.Value;
            for (int second = 0; second < (drawn.Count == 0 ? 5 : 1); second++)
            {
                Run(10);
                Assert.AreEqual(before, _stances.Find(_world.View, pack)!.Id.Value);
            }
            drawn.Add(before);
            _world.End(_world.View.GetMembership(member));
            Run(2);
        }
        Assert.HasCount(2, drawn);
    }

    [TestMethod]
    public void ADrawnStanceComesBackAfterAnotherWasSetFromOutside()
    {
        (EntityId pack, _) = StartPack("moody", 4);
        string drawn = _stances.Find(_world.View, pack)!.Id.Value;
        _world.Request(_stances.Set, new SetStance(pack, new(drawn == "hold" ? "mark" : "hold")));
        Run(1);
        Assert.AreNotEqual(drawn, _stances.Find(_world.View, pack)!.Id.Value);
        Run(15);
        Assert.AreEqual(drawn, _stances.Find(_world.View, pack)!.Id.Value);
    }

    [TestMethod]
    [DataRow(0)]
    [DataRow(80)]
    public void TheTimeSinceAFallGoesOnInAnotherWorld(int steps)
    {
        (EntityId pack, EntityId[] members) = StartPack("cautious", 4);
        Run(20);
        _world.Request(_life.Kill, new Kill(members[1]));
        Run(20);
        ThingRecord record = _entities.TakeRecord(_world.View, pack);
        _world = new World(_schema, ticksPerSecond: 10, seed: 1, navigator: new DotRecastNavigator(Floor)) { ThrowsOnRuleError = true };
        Run(steps);
        pack = _world.Create(_entities.Make(record));
        foreach (float x in (float[])[0, 2, 4])
        {
            _world.Attach(Create(x), new Member(pack));
        }
        Run(5);
        Assert.AreEqual("mark", _stances.Find(_world.View, pack)!.Id.Value);
        Run(15);
        Assert.AreEqual("defend", _stances.Find(_world.View, pack)!.Id.Value);
    }

    [TestMethod]
    public void WhoeverIsMadeAgainFindsTheirPackAndWhoeverLeftItIsNotBroughtBack()
    {
        (EntityId pack, EntityId[] members) = StartPack("led", 3);
        Assert.IsTrue(_world.View.TryGetName(pack, out DefinitionId name) && name.Value == "led_pack");

        _world.Attach(members[2], new Member(_party));
        Run(15);
        Assert.IsTrue(_world.View.TryGetGroup(members[2], out EntityId group) && group == _party);
        _world.End(_world.View.GetMembership(members[1]));
        Run(15);
        Assert.IsFalse(_world.View.TryGetGroup(members[1], out _));

        ThingRecord record = _entities.TakeRecord(_world.View, members[0]);
        _world.Remove(members[0]);
        Run(2);
        Assert.IsFalse(_world.View.Exists(pack));
        EntityId again = _world.Create(_entities.Make(record, new NavigationPlace(new Vector3(-8, 0, 6))));
        Run(2);
        Assert.IsTrue(_world.View.TryGetGroup(again, out EntityId made) && _world.View.TryGetName(made, out DefinitionId same) && same == name);
    }

    [TestMethod]
    public void AChoiceIsCheckedWithTheGroupAndTheStancesThatItOffers()
    {
        IReadOnlyList<ContentProblem> problems = Build("""
            , { "id": "torn", "isGroup": true, "rules": { "stances": { "rule": "stances:offered", "of": ["hold"] }, "chosen": { "rule": "stances:chosen", "from": [{ "stance": "defend" }] } } },
              { "id": "open", "isGroup": true, "rules": { "stances": { "rule": "stances:offered", "of": ["hold"] }, "chosen": { "rule": "stances:chosen", "from": [{ "stance": "hold", "when": "members_up > 1" }] } } },
              { "id": "lost", "rules": { "pack": { "rule": "groups:belongs", "to": "some", "what": "person" } } }
            """);

        string all = string.Join(" / ", problems.Select(static problem => problem.Message));
        Assert.HasCount(3, problems, all);
        Assert.Contains("does not offer the stance 'defend'", all);
        Assert.Contains("so that one always fits", all);
        Assert.Contains("'person' is no group", all);
    }

    [TestMethod]
    public void CommandsForFactsAreCheckedWhenTheyAreRead()
    {
        Assert.IsNull(_commands.Check("set_group_fact", ["user", "alarm", "true"]));
        Assert.Contains("is not a value of 'alarm'", _commands.Check("set_group_fact", ["user", "alarm", "loud"])!);
        Assert.Contains("needs either 'to' or 'add'", _commands.Check("set_group_fact", ["user", "alarm"])!);
        Assert.Contains("is no number", _commands.Check("set_group_fact", ["user", "alarm", null, "1"])!);
        Assert.Contains("'sets' changes one of the world", _commands.Check("set_fact", ["user", "bells", "1"])!);
    }

    [TestMethod]
    public void TheCommandSetFactChangesAFactOfWhomItNames()
    {
        Use(_anna, "burst");
        Use(_anna, "burst");
        Assert.AreEqual(4, _world.View.GetFact(_facts["bursts"], _anna));
        Assert.AreEqual(0, _world.View.GetFact(_facts["bursts"], _bert));
    }

    // All come in one step, and the first makes the group.
    private (EntityId Pack, EntityId[] Members) StartPack(string what, int count)
    {
        EntityId[] members = [.. Enumerable.Range(0, count).Select(index =>
        {
            NewEntity member = _entities.Make(new DefinitionId("person"), new NavigationPlace(new Vector3(index - 8, 0, 6)));
            return _world.Create(member with { Rules = [.. member.Rules, new BelongsTo(new($"{what}_pack"), new(_entities.Find(new(what))!))] });
        })];
        Run(2);
        Assert.IsTrue(_world.View.TryGetGroup(members[0], out EntityId pack));
        foreach (EntityId member in members)
        {
            Assert.IsTrue(_world.View.TryGetGroup(member, out EntityId group) && group == pack);
        }
        return (pack, members);
    }

    private IReadOnlyList<ContentProblem> Build(string moreEntities = "")
    {
        GameSetup setup = new(new MemoryContentFiles
        {
            ["stances/all.json"] = """
                [{ "id": "defend", "group": { "places": { "rule": "note", "text": "line" } }, "members": { "brain": { "rule": "note", "text": "defends" } },
                   "leader": { "brain": { "rule": "note", "text": "led" } }, "summoned": { "brain": { "rule": "note", "text": "with defenders" } } },
                 { "id": "hold", "inherits": "defend", "group": { "places": { "text": "circle" } }, "members": { "brain": { "text": "holds" } },
                   "leader": { "brain": null }, "summoned": { "brain": null } },
                 { "id": "mark", "members": { "note": { "rule": "writes", "text": "marked" } } },
                 { "id": "secret" }]
                """,
            ["entities/all.json"] = $$"""
                [{ "id": "party", "isGroup": true, "rules": { "stances": { "rule": "stances:offered", "of": ["defend", "hold", "mark"] } } },
                 { "id": "person", "body": { "radius": 0.4, "height": 1.8 }, "rules": { "own": { "rule": "note", "text": "own" } } },
                 { "id": "boss", "inherits": "person", "marks": ["boss"], "rules": { "pack": { "rule": "groups:belongs", "to": "led_pack", "what": "led" } } },
                 { "id": "pack", "isGroup": true, "rules": { "stances": { "rule": "stances:offered", "of": ["defend", "hold", "mark"] } } },
                 { "id": "cautious", "inherits": "pack", "rules": { "chosen": { "rule": "stances:chosen", "from": [
                     { "stance": "mark", "when": "seconds_since_fall < 3" }, { "stance": "hold", "when": "fallen_share >= 0.5" }, { "stance": "defend" }] } } },
                 { "id": "led", "inherits": "pack", "rules": { "chosen": { "rule": "stances:chosen", "from": [
                     { "stance": "hold", "when": "owner.alarm" }, { "stance": "mark", "members": [{ "if": "has_mark(boss)" }] }, { "stance": "defend" }] } } },
                 { "id": "moody", "inherits": "pack", "rules": { "chosen": { "rule": "stances:chosen", "from": [
                     { "stance": "hold", "weight": 1 }, { "stance": "mark", "weight": 1 }, { "stance": "defend" }] } } }{{moreEntities}}]
                """,
            ["facts/all.json"] = """[{ "id": "alarm", "type": "flag", "of": "actor" }, { "id": "bursts", "type": "number", "of": "actor" }, { "id": "bells", "type": "number" }]""",
            ["abilities/all.json"] = """
                [{ "id": "summon", "targets": "self", "leaves": { "create": "person", "until": [] } },
                 { "id": "all_hold", "targets": "self", "do": [{ "command": "stance", "who": "user", "to": "hold" }] },
                 { "id": "alarm_all", "targets": "self", "do": [{ "command": "set_group_fact", "who": "user", "fact": "alarm", "to": true }] },
                 { "id": "burst", "targets": "self", "do": [{ "command": "set_fact", "who": "user", "fact": "bursts", "add": 2 }] },
                 { "id": "i_defend", "targets": "self", "do": [{ "command": "stance", "who": "user", "to": "defend", "alone": true }] }]
                """,
        });
        _facts = setup.Facts;
        _commands = setup.Commands;
        RuleSchemaBuilder rules = setup.Rules;
        rules.AddRule("note", 1, new NoteRule());
        rules.AddRule("writes", 1, new WritesRule());
        _life = rules.AddLife(new Hundred());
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
        ActorOrders orders = rules.AddOrders(new OrderOptions { Line = new StackId("orders") { IsLine = true } });
        rules.AddGroups(new GroupOptions());
        _stances = setup.AddStances();
        _entities = setup.AddEntities(new EntityOptions { GetStates = made => made.Body is null ? [] : [_life.WithFull()] });
        setup.AddBelonging(_entities);
        _abilities = setup.AddAbilities(new AbilityOptions
        {
            Life = _life,
            Orders = orders,
            Entities = _entities,
            Actions = new StackId("actions") { IsLine = true },
            GetSpeed = static (_, _) => 3,
        });
        setup.TryBuild(out RuleSchema? schema, out IReadOnlyList<ContentProblem> problems);
        _schema = schema!;
        return problems;
    }

    private EntityId Create(float x) => _world.Create(_entities.Make(new DefinitionId("person"), new NavigationPlace(new Vector3(x, 0, 0))));

    private void Set(EntityId who, string stance) => _world.Request(_stances.Set, new SetStance(who, stance.Length == 0 ? default : new(stance)));

    private void Use(EntityId user, string ability)
    {
        Assert.IsNull(_abilities.Use(_world, user, _abilities.Find(new(ability))!, new(user)));
        Run(3);
    }

    private EntityId Summon(EntityId user)
    {
        List<EntityId> before = [.. FindMade()];
        Use(user, "summon");
        return Assert.ContainsSingle(FindMade().Except(before));
    }

    private List<EntityId> FindMade()
    {
        List<EntityId> made = [];
        Simulation.Abilities.AbilityOrigins.FindMade(_world.View, made);
        return made;
    }

    private List<EntityId> NotesOf(EntityId who)
    {
        List<EntityId> rules = [];
        _world.View.FindRules(who, rules);
        return [.. rules.Where(rule => _world.View.GetParameters(rule) is Note)];
    }

    private string Of(EntityId who) => string.Join(' ', NotesOf(who).Select(rule => ((Note)_world.View.GetParameters(rule)).Text));

    private string All() => string.Join(" | ", new[] { _party, _hero, _anna, _bert }.Select(Of));

    private void Run(int steps = 1)
    {
        for (; steps > 0; steps--)
        {
            _world.Step();
            StateSnapshot snapshot = _world.CreateSnapshot();
            _world.CopyTo(snapshot);
            using MemoryStream json = new();
            using (Utf8JsonWriter writer = new(json))
            {
                snapshot.Write(writer);
            }
            _world = World.Load(_schema, json.ToArray(), navigator: new DotRecastNavigator(Floor));
            _world.ThrowsOnRuleError = true;
            Assert.IsEmpty(_world.LoadProblems);
        }
    }
}
