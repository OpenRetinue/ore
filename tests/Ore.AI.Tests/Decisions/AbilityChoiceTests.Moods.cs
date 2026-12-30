// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.AI.Decisions;
using Ore.AI.Moods;
using Ore.Characters.Equipment;
using Ore.Content;
using Ore.Navigation;
using Ore.Simulation.Abilities;
using Ore.Simulation.Actors;
using Ore.Simulation.Combat;
using Ore.Simulation.Groups;
using Ore.Simulation.Items;
using Ore.Simulation.Movement;
using Ore.Simulation.Rules;
using Ore.Simulation.State;
using Ore.Simulation.Statuses;

namespace Ore.AI.Tests.Decisions;

public sealed partial class AbilityChoiceTests
{
    private const string Slam = """
        "id": "slam", "targets": "enemy", "range": { "most": 8 }, "windUp": 2, "recovery": 1, "repeats": true, "do": [{ "strike": { "harm": [{ "kind": "steel", "least": 1 }] } }]
        """;

    private static readonly string FarJab = Jab.Replace("\"most\": 1", "\"most\": 8", StringComparison.Ordinal);

    private static readonly (string Path, string Json)[] Anger =
    [
        ("moods/anger.json", """[{ "id": "anger", "raisedBy": [{ "on": "threat", "to": "threat" }], "stages": [{ "at": 30, "status": "angry" }], "diminishes": { "factor": 0.7 } }]"""),
        ("statuses/anger.json", """
            [{ "id": "wild" },
             { "id": "angry", "kind": "fixed", "seconds": 2, "again": "keepsStronger", "strength": 1, "gives": { "target": { "rule": "ai:forced-target" } } },
             { "id": "taunted", "kind": "fixed", "seconds": 4, "again": "keepsStronger", "strength": 2, "gives": { "target": { "rule": "ai:forced-target", "interruptsAbility": true } } }]
            """),
    ];

    private const string Taunt = """
        "id": "taunt", "targets": "enemy", "range": { "most": 10 },
        "do": [{ "command": "change_mood", "who": "target", "mood": "anger", "to": 100, "by": "user", "status": "taunted", "diminishesBy": 0.5 }]
        """;

    private readonly HashSet<EntityId> _party = [];
    private readonly HashSet<EntityId> _controlled = [];
    private GameMoods _moods = null!;

    // The second is farther away, so only anger turns the user to them.
    [TestMethod]
    public void AngerTurnsAnActorToWhomeverIsAThreatAndForgetsAllThreatAsItBegins()
    {
        StartWithMood("""
            { "id": "fury", "raisedBy": [{ "on": "threat", "to": "threat" }],
              "stages": [{ "at": 30, "status": "angry", "do": [{ "command": "change_threat", "who": "user", "factor": 0 }] }] }
            """, FarJab);
        EntityId user = CreateWithMood("fury", "jab");
        EntityId first = CreateEnemy(3);
        EntityId second = CreateEnemy(-6);
        Run(1);
        Assert.AreEqual(first, _brains.FindTarget(_world.View, user));

        _world.Attach(user, new Menace(second));
        Run(1.5f);
        Assert.IsTrue(GameStatuses.Has(_world.View, user, new("angry"), second));
        Assert.AreEqual(second, _brains.FindTarget(_world.View, user));

        Run(1);
        Assert.AreEqual((0, 0), LevelAndStage(user));
        Run(2);
        Assert.IsFalse(GameStatuses.Has(_world.View, user, new("angry")));
        Assert.AreEqual(first, _brains.FindTarget(_world.View, user));
    }

    [TestMethod]
    public void ATauntTurnsWhoeverIsAngryAtSomebodyElseAtOnceAndBreaksOffTheirAbility()
    {
        StartWithAnger(Slam, Taunt);
        EntityId user = CreateWithMood("anger", "slam");
        EntityId first = CreateEnemy(3);
        EntityId second = CreateEnemy(-6);
        _world.Attach(user, new Menace(first));
        while (!Abilities.IsUnderWay(_world.View, user))
        {
            Run(0.05f);
        }
        Assert.IsTrue(GameStatuses.Has(_world.View, user, new("angry"), first));

        Assert.IsNull(_abilities.Use(_world, second, _abilities.Find(new("taunt"))!, new(user)));
        Run(0.3f);
        Assert.IsTrue(GameStatuses.Has(_world.View, user, new("taunted"), second));
        Assert.IsFalse(GameStatuses.Has(_world.View, user, new("angry")));
        Run(2.5f);
        Assert.AreEqual(second, Assert.ContainsSingle(_used.Where(static use => use.Ability == "slam")).Target.Who);
        SaveAndLoad();
        Run(2);
        Assert.AreEqual((0, 0), LevelAndStage(user));
        // The anger left 0.7 of each rise, and the taunt half of that.
        _world.Attach(user, new Menace(second));
        Run(0.2f);
        Assert.AreEqual((21, 0), LevelAndStage(user));
    }

    // The friend is 12 m away, so news of them takes 0.9 s. The threat of whom the user attacks falls as the mood begins, which hastens nothing.
    [TestMethod]
    [DataRow("friendDied", 1000, false, false)]
    [DataRow("threat", 5, false, false)]
    [DataRow("threat", 5, false, true, DisplayName = "threat, and it renews what another gave")]
    [DataRow("threat", 5, true, false, DisplayName = "threat, by a blow on themselves")]
    public void AMoodThatNewsOfAFriendBringsToItsLimitTurnsAnActorAsLateAsTheNews(string raisedBy, int harm, bool isStruck, bool isRenewed)
    {
        _moreFiles.Add(("statuses/more.json", """[{ "id": "drawn", "gives": { "target": { "rule": "ai:forced-target", "interruptsAbility": true } } }]"""));
        StartWithMood($$"""
            { "id": "fury", "raisedBy": [{ "on": "{{raisedBy}}", "to": 100 }],
              "stages": [{ "at": 30, "status": "drawn", "do": [{ "command": "change_threat", "who": "user", "factor": 0 }] }] }
            """, Slam);
        Brain brain = new([new UseAbilities { Within = 8 }]) { Period = 1000, NewsDelay = new() { SecondsPerMeter = 0.1f, MostSeconds = 1 } };
        EntityId user = Create(0, 0, [new Sight(15), new KnownAbilities([new(_abilities.Find(new("slam"))!)]), brain]);
        EntityId friend = Create(-12, 0, [new Sight(1)]);
        EntityId group = _world.Create(new NewEntity { IsGroup = true, Rules = [new SharedAwareness(1)] });
        _world.Attach(user, new Member(group));
        _world.Attach(friend, new Member(group));
        EntityId first = CreateEnemy(3);
        EntityId second = CreateEnemy(-6);
        _world.Attach(user, new Menace(first));
        Run(1);
        _world.Attach(user, Feels("fury"));
        if (isRenewed)
        {
            _world.Attach(new Attach(user, new ActiveStatus(new DefinitionReference<StatusDefinition>(_statuses[new("drawn")]))) { Source = first });
            Run(0.1f);
        }
        Assert.AreEqual(first, _brains.FindTarget(_world.View, user));

        _world.Request(_life.Harm, new Harm(isStruck ? user : friend, harm) { Source = second });
        Run(0.1f);
        Assert.IsTrue(GameStatuses.Has(_world.View, user, new("drawn"), second));
        Run(0.6f);
        Assert.AreEqual(isStruck ? second : first, _brains.FindTarget(_world.View, user));
        Run(0.5f);
        Assert.AreEqual(second, _brains.FindTarget(_world.View, user));
    }

    [TestMethod]
    public void WhoeverKillsFeelsItTowardsTheDead()
    {
        StartWithMood("""{ "id": "triumph", "raisedBy": [{ "on": "kills", "to": 100 }], "stages": [{ "at": 100, "status": "wild" }] }""");
        EntityId user = CreateWithMood("triumph");
        EntityId other = CreateEnemy(3);
        _world.Request(_life.Harm, new Harm(other, 5) { Source = user });
        Run(0.1f);
        Assert.AreEqual((0, 0), LevelAndStage(user));
        _world.Request(_life.Harm, new Harm(other, 200) { Source = user });
        Run(0.1f);
        Assert.IsTrue(GameStatuses.Has(_world.View, user, new("wild"), other));
    }

    [TestMethod]
    public void AStageThatIsReachedBeginsAlsoIfAnEventThatRaisesNothingComesInTheSameStep()
    {
        StartWithMood("""{ "id": "dread", "perSecond": 100, "stages": [{ "at": 100, "status": "wild" }] }""");
        EntityId user = CreateWithMood("dread");
        for (int step = 0; step < 30; step++)
        {
            _world.Request(_moods.ControlChanged, new ControlChanged(user));
            _world.Step();
        }
        Assert.AreEqual((100, 1), LevelAndStage(user));
    }

    [TestMethod]
    public void AStageThatWasRefusedIsTriedAgainByTheNextEventAlsoAtTheHighestLevel()
    {
        StartWithMood("""{ "id": "grudge", "raisedBy": [{ "on": "harmed", "to": 100 }], "stages": [{ "at": 100, "status": "angry" }] }""");
        EntityId user = CreateWithMood("grudge");
        EntityId first = CreateEnemy(3);
        EntityId second = CreateEnemy(-3);
        Run(0.1f);
        _world.Attach(new Attach(user, new ActiveStatus(new DefinitionReference<StatusDefinition>(_statuses[new("taunted")]))) { Source = first });
        Run(0.1f);
        _world.Request(_life.Harm, new Harm(user, 1) { Source = first });
        Run(5);
        Assert.AreEqual((100, 0), LevelAndStage(user));
        _world.Request(_life.Harm, new Harm(user, 1) { Source = second });
        Run(0.2f);
        Assert.IsTrue(GameStatuses.Has(_world.View, user, new("angry"), second));
    }

    [TestMethod]
    public void AnEventSaysHowItsStageGoesAndLaterOnesCountLessUntilTheActorWasCalm()
    {
        StartWithMood("""
            { "id": "grudge", "raisedBy": [{ "on": "threat", "if": "threat > 50", "add": 40 }, { "on": "harmed", "to": 100, "status": "taunted", "diminishesBy": 1 }],
              "stages": [{ "at": 30, "status": "angry" }], "diminishes": { "factor": 0.5, "seconds": 10 } }
            """);
        EntityId user = CreateWithMood("grudge");
        EntityId other = CreateEnemy(3);
        Run(0.1f);
        _world.Request(_life.Harm, new Harm(user, 5) { Source = other });
        Run(0.2f);
        Assert.IsTrue(GameStatuses.Has(_world.View, user, new("taunted"), other));

        Run(5);
        Anger(40);
        Run(3);
        Anger(20);
        Run(10);
        // They count in full again.
        Anger(60);

        void Anger(int level)
        {
            _world.Attach(user, new Menace(other));
            Run(0.2f);
            Assert.AreEqual((level, level > 30 ? 1 : 0), LevelAndStage(user));
            Assert.AreEqual(level > 30, GameStatuses.Has(_world.View, user, new("angry")));
        }
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void ATargetThatNeedsSightCountsOnlyWhileItIsSeen(bool needsSight)
    {
        _moreFiles.Add(("statuses/more.json", $$"""[{ "id": "drawn", "gives": { "target": { "rule": "ai:forced-target", "interruptsAbility": true, "needsSight": {{(needsSight ? "true" : "false")}} } } }]"""));
        StartWithMood("""{ "id": "fury", "raisedBy": [{ "on": "harmed", "to": 100 }], "stages": [{ "at": 30, "status": "drawn", "do": [{ "command": "change_threat", "who": "user", "factor": 0 }] }] }""", FarJab);
        EntityId user = Create(0, 0, [.. MakeRules(new UseAbilities { Within = 20 }, "jab"), Feels("fury")]);
        EntityId first = CreateEnemy(3);
        EntityId second = CreateEnemy(-18);
        Run(0.5f);
        _world.Request(_life.Harm, new Harm(user, 5) { Source = second });
        Run(1);
        Assert.AreEqual(needsSight ? first : second, _brains.FindTarget(_world.View, user));
    }

    [TestMethod]
    public void AStatusCanMakeAnActorPreferWhoeverIsNearToTheGreatestThreat()
    {
        _moreFiles.Add(("statuses/more.json", """[{ "id": "enraged", "seconds": 2, "gives": { "near": { "rule": "ai:target-bonus", "add": 1, "when": "distance < 4" } } }]"""));
        Start(FarJab);
        EntityId user = Create(0, 0, MakeRules(new UseAbilities { Within = 8 }, "jab"));
        EntityId near = CreateEnemy(3);
        EntityId threat = CreateEnemy(-6);
        Run(0.2f);
        _world.Attach(user, new Menace(threat));
        Run(1.5f);
        Assert.AreEqual(threat, _brains.FindTarget(_world.View, user));
        _world.Attach(user, new ActiveStatus(new DefinitionReference<StatusDefinition>(_statuses[new("enraged")])));
        Run(1.5f);
        Assert.AreEqual(near, _brains.FindTarget(_world.View, user));
        Run(2);
        Assert.AreEqual(threat, _brains.FindTarget(_world.View, user));
    }

    [TestMethod]
    public void SuspicionClimbsWhileSomebodyIsInSightAndSinksOnceTheyAreGone()
    {
        StartWithExample("A guard who grows suspicious");
        EntityId guard = Create(0, 0, [new Sight(15), new KnownAbilities([new(_abilities.Find(new("thrust"))!)]), Feels("suspicion"), new Brain([new FollowOrdersOnly()])]);
        EntityId other = CreateEnemy(6);
        Run(1);
        Assert.AreEqual("suspicious", Held());
        SaveAndLoad();
        Run(1);
        Assert.AreEqual("suspicious", Held());
        // They go to look.
        Assert.IsGreaterThan(1.5f, _world.View.GetPlace(guard).Position.X);
        Assert.IsEmpty(_used);
        Run(2);
        Assert.AreEqual("alarmed", Held());
        Assert.IsNotEmpty(_used);

        _world.Request(_life.Kill, new Kill(other));
        Run(5);
        Assert.AreEqual("alarmed", Held());
        Run(2);
        Assert.AreEqual("suspicious", Held());
        Run(4);
        Assert.AreEqual("", Held());

        string Held() => GameStatuses.Has(_world.View, guard, new("suspicious")) ? "suspicious" : GameStatuses.Has(_world.View, guard, new("alarmed")) ? "alarmed" : "";
    }

    // Without a lower limit the stage ends below the upper one, and with one that no level reaches it stays.
    [TestMethod]
    [DataRow("(1 - life_share) / (1 - life_share)", 0, DisplayName = "no number")]
    [DataRow("0 - 1 / (1 - life_share)", 1, DisplayName = "below every level")]
    public void AStageWhoseLowerLimitIsNotFiniteEndsByItsUpperOneOrNever(string until, int stage)
    {
        StartWithMood($$"""
            { "id": "fury", "perSecond": -20, "raisedBy": [{ "on": "threat", "to": "threat" }], "stages": [{ "at": 30, "until": "{{until}}", "status": "wild" }] }
            """, Jab);
        EntityId user = Create(0, 0, [new Sight(15), Feels("fury")]);
        _world.Attach(user, new Menace(CreateEnemy(6)));
        Run(1);
        Assert.AreEqual(1, LevelAndStage(user).Stage);
        Run(1);
        Assert.AreEqual(stage, LevelAndStage(user).Stage);
    }

    [TestMethod]
    public void SuspicionClimbsWhileAnotherIsInSightOnceTheFirstIsGone()
    {
        StartWithExample("A guard who grows suspicious");
        OpenWithWall(null);
        EntityId guard = Create(0, 0, [new Sight(15), Feels("suspicion"), new Brain([new FollowOrdersOnly()])]);
        _ = CreateEnemy(6);
        _ = CreateEnemy(-8);
        Run(1);
        _wallAt.X = 3;
        Run(5);
        Assert.IsTrue(GameStatuses.Has(_world.View, guard, new("alarmed")));
    }

    [TestMethod]
    public void OfTheMoodsOfOneKindOnlyTheOneOfTheHighestRankHoldsAStage()
    {
        _moreFiles.Add(("statuses/more.json", """[{ "id": "scared" }, { "id": "glad" }]"""));
        StartWithMood("""
            { "id": "rage", "kind": "passion", "stages": [{ "at": 50, "status": "wild" }] },
            { "id": "joy", "kind": "passion", "stages": [{ "at": 50, "status": "glad" }] },
            { "id": "fear", "kind": "passion", "rank": 1, "stages": [{ "at": 50, "status": "scared" }] }
            """);
        EntityId user = Create(0, 0, [Feels("rage"), Feels("joy"), Feels("fear")]);
        Run(0.1f);
        Change("rage", 100, "wild");
        Change("joy", 100, "wild");
        Change("fear", 100, "scared");
        Change("joy", -100, "scared");
        SaveAndLoad();
        Change("fear", -100, "wild");
        Change("rage", -100, "");

        void Change(string mood, double by, string expected)
        {
            _world.Request(_moods.Change, new ChangeMood(user, new(mood)) { Add = by });
            Run(0.3f);
            Assert.AreEqual(expected, Has("wild") + Has("glad") + Has("scared"), $"{mood} by {by}");
        }

        string Has(string status) => GameStatuses.Has(_world.View, user, new(status)) ? status : "";
    }

    [TestMethod]
    public void AMoodOfAWornItemHearsOfFriendsAndGoesBeforeALowerOneOfItsWearer()
    {
        _moreFiles.Add(("statuses/more.json", """[{ "id": "scared" }]"""));
        StartWithMood("""
            { "id": "fear", "kind": "temper", "raisedBy": [{ "on": "friendDied", "to": 100 }], "stages": [{ "at": 50, "status": "scared" }] },
            { "id": "rage", "kind": "temper", "rank": 1, "raisedBy": [{ "on": "friendDied", "to": 100 }], "stages": [{ "at": 50, "status": "wild" }] }
            """);
        EntityId user = Create(0, 0, [Feels("fear")]);
        EntityId bare = Create(1, 0, []);
        EntityId friend = Create(2, 0, []);
        EntityId helm = _world.Create(new NewEntity { Item = new NewItem(user, SlotSet.Of(0)), Rules = [Feels("rage")] });
        _world.Create(new NewEntity { Item = new NewItem(bare, SlotSet.Of(0)), Rules = [Feels("rage")] });
        Join([user, bare, friend]);
        Run(0.1f);
        _world.Request(_life.Kill, new Kill(friend));
        Run(0.3f);

        Assert.AreEqual((true, false), (Has(user, "wild"), Has(user, "scared")));
        Assert.IsTrue(Has(bare, "wild"));
        List<PresentMood> found = [];
        GameMoods.Find(_world.View, user, found);
        Assert.AreSequenceEqual([("fear", 0), ("rage", 1)], found.Select(static mood => (mood.Definition.Id.ToString(), mood.Stage)));

        _world.MoveItems(new MoveItems([new ItemMove(helm, user, user)]));
        Run(0.3f);
        Assert.AreEqual((false, true), (Has(user, "wild"), Has(user, "scared")));

        bool Has(EntityId who, string status) => GameStatuses.Has(_world.View, who, new(status));
    }

    [TestMethod]
    public void WhoeverAPlayerControlsFeelsNothingAndTheDeadAreCalm()
    {
        StartWithMood("""
            { "id": "fury", "feltBy": "companions", "raisedBy": [{ "on": "harmed", "to": 100 }], "stages": [{ "at": 30, "status": "wild" }] },
            { "id": "rage", "raisedBy": [{ "on": "harmed", "to": 100 }], "stages": [{ "at": 30, "status": "wild" }] }
            """);
        EntityId companion = CreateWithMood("fury");
        EntityId foe = Create(3, 0, [Feels("rage")]);
        EntityId member = Create(5, 0, [Feels("rage")]);
        _party.UnionWith([companion, member]);
        Run(0.1f);
        foreach (EntityId one in new[] { companion, foe, member })
        {
            _world.Request(_life.Harm, new Harm(one, 5));
        }
        Run(0.1f);
        Assert.AreEqual((true, true, false), (IsWild(companion), IsWild(foe), IsWild(member)));

        _controlled.Add(companion);
        _world.Request(_moods.ControlChanged, new ControlChanged(companion));
        _world.Request(_life.Kill, new Kill(foe));
        Run(0.2f);
        Assert.IsFalse(IsWild(companion));
        _world.Request(_life.Harm, new Harm(companion, 5));
        _world.Request(_life.Revive, new Revive(foe, 1));
        Run(0.2f);
        Assert.AreEqual((false, false), (IsWild(companion), IsWild(foe)));

        bool IsWild(EntityId who) => GameStatuses.Has(_world.View, who, new("wild"));
    }

    private void StartWithExample(string title, params string[] abilities)
    {
        _moreFiles.AddRange(HowToPageTests.Answers[title].Where(static file => !file.Path.StartsWith("entities/", StringComparison.Ordinal)));
        Start(abilities);
    }

    private void StartWithMood(string mood, params string[] abilities)
    {
        _moreFiles.Add(("moods/more.json", $"[{mood}]"));
        StartWithAnger(abilities);
    }

    private void StartWithAnger(params string[] abilities)
    {
        _moreFiles.AddRange(Anger);
        Start(abilities);
    }

    private EntityId CreateWithMood(string mood, params string[] abilities) => Create(0, 0, [.. MakeRules(new UseAbilities { Within = 8 }, abilities), Feels(mood)]);

    private FeelsMood Feels(string mood) => new(new DefinitionReference<MoodDefinition>(_moods.Find(new(mood))!));

    private (double Level, int Stage) LevelAndStage(EntityId who)
    {
        List<PresentMood> found = [];
        GameMoods.Find(_world.View, who, found);
        PresentMood mood = Assert.ContainsSingle(found);
        return (Math.Round(mood.Level, 3), mood.Stage);
    }
}
