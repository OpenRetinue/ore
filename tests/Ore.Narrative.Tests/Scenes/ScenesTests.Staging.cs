// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.AI;
using Ore.AI.Decisions;
using Ore.Content;
using Ore.Narrative.Scenes;
using Ore.Physics.Bepu;
using Ore.Physics.Ragdolls;
using Ore.Presentation.Bodies;
using Ore.Simulation;
using Ore.Simulation.Abilities;
using Ore.Simulation.Actors;
using Ore.Simulation.Combat;
using Ore.Simulation.Ragdolls;
using Ore.Simulation.Rules;
using Ore.Simulation.Staging;
using Ore.Simulation.State;

namespace Ore.Narrative.Tests.Scenes;

/// <content>Blows whose end a scene decides.</content>
public sealed partial class ScenesTests
{
    // The world is another one after each step.
    private readonly List<string> _blows = [];
    private Vector3 _struckAt;
    private IRagdollWorld? _ragdolls;

    private void ListenToBlows(World world)
    {
        world.Events.Listen<StagedEnd>(told => _blows.Add($"{told.Event.Outcome} {told.Event.Kind}"));
        world.Events.Listen<StagedEnd>(told => _struckAt = told.Event.Point);
        world.Events.Listen<AbilityUsed>(told => _blows.Add($"used {told.Event.Ability}"));
        world.Events.Listen<Struck>(_ => _blows.Add("struck"));
        world.Events.Listen<Harmed>(told => _blows.Add($"harmed {told.Event.Outcome.LifeLost}"));
        world.Events.Listen<PropBounced>(_ => _blows.Add("bounced"));
        world.Events.Listen<PropSettled>(_ => _blows.Add("rests"));
        world.Events.Listen<BlowAvoided>(_ => _blows.Add("avoided"));
        world.Events.Listen<Said>(told => _blows.Add(told.Event.Text));
    }

    // The captain knows no ability, and could not strike the hero in play, who is no enemy.
    [TestMethod]
    [DataRow("hit", "", "Hit slashing")]
    [DataRow("missed", ", \"by\": 0.5", "Missed slashing")]
    [DataRow("blocked", "", "Blocked slashing")]
    [DataRow("hit", ", \"harm\": 20", "Hit slashing", "harmed 20")]
    public void AStagedBlowEndsAsWrittenOnItsSecond(string outcome, string more, params string[] expected)
    {
        Start($$"""
            { "id": "a", "roles": { "captain": {}, "activator": {} }, "steps": [{ "timeline": { "seconds": 3, "entries": [
              { "time": 0, "command": "put", "who": "captain", "at": [1, 0, 3] },
              { "effectTime": 1.2, "moment": "blow", "command": "use", "who": "captain", "ability": "slash", "target": "activator", "outcome": "{{outcome}}"{{more}} },
              { "time": "blow", "command": "say", "text": "now" }
            ] } }] }
            """);
        Play("a");
        for (int step = 0; step < 20 && _blows.Count == 0; step++)
        {
            Run(1);
        }

        CollectionAssert.AreEquivalent((string[])[.. expected, "now"], _blows, string.Join(", ", _blows));
        Run(20);
        Assert.HasCount(expected.Length + 1, _blows);
        Assert.IsEmpty(_warnings);
    }

    [TestMethod]
    public void AStagedBlowEndsWhatTheUserHadBegunInAFight()
    {
        Start("""
            { "id": "a", "roles": { "captain": {}, "activator": {} }, "steps": [
              { "command": "use", "who": "captain", "ability": "slash", "target": "activator", "outcome": "hit" }, { "wait": 0.5 }] }
            """);
        EntityId captain = Find("captain");
        _world.Attach(captain, new Sight(30));
        _world.Attach(captain, new KnownAbilities([new(_abilities.Find(new("chant"))!)]));
        _world.Attach(captain, new Brain([new UseAbilities()]));
        Run(20);
        EntityId before = FindChant(captain);
        Assert.IsTrue(Abilities.TryGetProgress(_world.View, captain, out AbilityProgress progress));
        Assert.AreEqual("chant", progress.Ability.Value);

        Play("a");
        RunUntil(() => _told.Contains("a Finished"));
        Assert.Contains("Hit slashing", _blows);
        Assert.IsTrue(_warnings.Concat(_notes).Any(static told => told.Contains("'slash' reaches 1.5 m", StringComparison.Ordinal)));
        Run(20);

        Assert.AreNotEqual(default, FindChant(captain));
        Assert.AreNotEqual(before, FindChant(captain));
    }

    // The friend stands in its way, and the hero walks on while it flies.
    [TestMethod]
    [DataRow("hit", "Hit piercing", false)]
    [DataRow("missed", "Missed piercing", true)]
    [DataRow("blocked", "Blocked piercing", true)]
    public void AStagedShotArrivesAsWrittenOnItsSecondWhereverTheTargetIs(string outcome, string expected, bool fliesOn)
    {
        Start($$"""
            { "id": "a", "roles": { "captain": {}, "activator": {} }, "steps": [{ "timeline": { "seconds": 6, "entries": [
              { "time": 0, "command": "put", "who": "captain", "at": [9, 0, 3] },
              { "time": 1, "command": "walk", "who": "activator", "to": "left", "speed": 2 },
              { "effectTime": 2.5, "moment": "shot", "command": "use", "who": "captain", "ability": "throw", "target": "activator", "outcome": "{{outcome}}" },
              { "time": "shot", "command": "say", "text": "now" }
            ] } }] }
            """);
        Play("a");
        for (int step = 0; step < 40 && _blows.Count == 0; step++)
        {
            Run(1);
        }

        CollectionAssert.AreEquivalent((string[])[expected, "now"], _blows, string.Join(", ", _blows));
        Assert.IsLessThan(0.7f, ((_struckAt - _world.View.GetPlace(_hero).Position) with { Y = 0 }).Length());
        List<StagedShotInFlight> flying = [];
        StagedShots.Find(_world.View, flying);
        Assert.HasCount(fliesOn ? 1 : 0, flying);
        Run(45);
        StagedShots.Find(_world.View, flying);
        Assert.IsEmpty(flying);
        Assert.HasCount(2, _blows);
        Assert.IsEmpty(_warnings);
    }

    // The captain is the enemy of the guard, and the hero is that of nobody.
    [TestMethod]
    public void AShotFromAPlaceSetsATriggerOffWithWhomItHasStruck()
    {
        _moreAbilities = """
            { "id": "statue", "targets": "enemy", "range": { "most": 30 }, "do": [{ "shoot": { "what": "dart", "from": "right" } }],
              "onHit": [{ "command": "signal", "thing": "lever", "by": "target" }] },
            """;
        _otherTriggers = """{ "id": "struck", "on": [{ "signal": "lever" }], "do": [{ "attach": { "rule": "safe" }, "to": "activator" }] }""";
        Start("""{ "id": "a", "steps": [{ "wait": 1 }] }""");
        Assert.IsNull(_abilities.Use(_world, Find("captain"), _abilities.Find(new("statue"))!, new(Find("guard")), isOnce: true));
        Run(30);

        Assert.IsTrue(_world.View.TryFindRule(Find("guard"), out _, out Safe? _));
    }

    // The shot comes from a volume at x 5 toward the hero at x 0, and not from the captain at x -10.
    [TestMethod]
    public void AStagedShotLeavesThePlaceOfItsAbility()
    {
        _moreAbilities = """
            { "id": "statue", "targets": "enemy", "range": { "most": 30 }, "do": [{ "shoot": { "what": "dart", "from": "right" } }], "onHit": [{ "strike": { "harm": [{ "least": 5 }] } }] },
            """;
        Start("""
            { "id": "a", "roles": { "captain": {}, "activator": {} }, "steps": [
              { "command": "use", "who": "captain", "ability": "statue", "target": "activator", "outcome": "hit" }, { "wait": 2 }] }
            """);
        Play("a");
        List<StagedShotInFlight> flying = [];
        RunUntil(() =>
        {
            StagedShots.Find(_world.View, flying);
            return flying.Count > 0;
        });

        Assert.IsGreaterThan(2, flying[0].Position.X);
    }

    // From x 9 to a ward 1 m before the hero, who stands at x 0, and back or on to the friend.
    [TestMethod]
    [DataRow("", 8.6f)]
    [DataRow(", \"to\": \"guard\"", 5.6f)]
    public void AShotThatIsReturnedTurnsAndStrikesWhoeverLoosedItOrSomebodyElse(string to, float x)
    {
        Start($$"""
            { "id": "a", "roles": { "captain": {}, "guard": {}, "activator": {} }, "steps": [{ "timeline": { "seconds": 6, "entries": [
              { "time": 0, "command": "put", "who": "captain", "at": [9, 0, 3] },
              { "time": 0, "command": "put", "who": "guard", "at": [6, 0, 3] },
              { "effectTime": 2, "command": "use", "who": "captain", "ability": "throw", "target": "activator", "outcome": "returned", "by": 1, "backSeconds": 0.5, "harm": 20{{to}} }
            ] } }] }
            """);
        Play("a");
        List<StagedShotInFlight> flying = [];
        HashSet<EntityId> shots = [];
        RunUntil(() => _blows.Count > 0);
        Assert.AreSequenceEqual(["Returned piercing"], _blows);
        Assert.AreEqual(1.4f, _struckAt.X, 0.15f);
        for (int step = 0; step < 4; step++)
        {
            StagedShots.Find(_world.View, flying);
            Assert.AreEqual(1.4f + ((x - 1.4f) * step / 5), Assert.ContainsSingle(flying).Position.X, 0.2f);
            shots.Add(flying[0].Id);
            Run(1);
        }
        Assert.HasCount(1, shots);
        Assert.HasCount(1, _blows);
        Run(1);

        CollectionAssert.AreEquivalent((string[])["Returned piercing", "Hit piercing", "harmed 20"], _blows, string.Join(", ", _blows));
        Assert.AreEqual(x, _struckAt.X, 0.15f);
        StagedShots.Find(_world.View, flying);
        Assert.IsEmpty(flying);
        Assert.IsEmpty(_warnings);
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void AShotOutlivesWhoeverLoosedItButNotItsScene(bool endsScene)
    {
        Start("""
            { "id": "a", "roles": { "captain": {}, "activator": {} }, "steps": [{ "all": [
              { "command": "use", "who": "captain", "ability": "throw", "target": "activator", "outcome": "hit", "harm": 200 },
              { "steps": [{ "wait": 0.5 }, { "release": "captain" }, { "wait": 5 }] }] }] }
            """);
        Play("a");
        List<StagedShotInFlight> flying = [];
        RunUntil(() =>
        {
            StagedShots.Find(_world.View, flying);
            return flying.Count > 0;
        });
        if (endsScene)
        {
            _world.Request(_scenes.Stop, new StopScene(_world.Entity, new("a")));
        }
        else
        {
            Run(2);
            _world.Request(_life.Kill, new Kill(Find("captain")));
        }
        Run(1);
        StagedShots.Find(_world.View, flying);
        Assert.HasCount(endsScene ? 0 : 1, flying);
        Run(20);

        CollectionAssert.AreEqual((string[])(endsScene ? [] : ["Hit piercing", "harmed 100"]), _blows, string.Join(", ", _blows));
    }

    [TestMethod]
    public void SomebodyIsKnockedDownOnTheSecondWhateverTheyResistAndStandsUpAgain()
    {
        Start("""
            { "id": "a", "roles": { "captain": {} }, "steps": [{ "timeline": { "seconds": 6, "entries": [{ "time": 0.5, "command": "knock_down", "who": "captain", "from": "left", "metres": 2, "downSeconds": 1.6 }] } }, { "wait": 5 }] }
            """);
        EntityId captain = Find("captain");
        _world.Attach(captain, new Steady());
        Play("a");
        Run(5);
        Assert.IsFalse(_world.View.TryGetRagdoll(captain, out _));
        Run(18);
        Assert.IsTrue(_world.View.TryGetRagdoll(captain, out _));
        Assert.AreEqual((BodyPose.Thrown, 1f), (new WorldBodyReader(_life).Read(_world.View, captain).Pose, new WorldBodyReader(_life).Read(_world.View, captain).Flight));
        Run(5);

        Assert.IsFalse(_world.View.TryGetRagdoll(captain, out _));
        Assert.AreEqual(-12, X("captain"), 0.1f);
        Assert.IsEmpty(_blows);
    }

    // The captain stands at x -10 and is thrown from x -5.
    [TestMethod]
    [DataRow("""{ "time": 1.5, "command": "knock_down", "who": "captain", "from": [-5, 0, 0], "metres": 2 }, { "time": 1.5, "command": "kill", "who": "captain" }""")]
    [DataRow("""{ "effectTime": 1.5, "moment": "blow", "command": "use", "who": "activator", "ability": "slash", "target": "captain", "outcome": "hit", "harm": 1000 }, { "time": "blow", "command": "knock_down", "who": "captain", "from": [-5, 0, 0], "metres": 2 }""")]
    public void WhoeverIsKilledAsTheyAreKnockedDownFliesAllTheSameAndStaysDown(string entries)
    {
        LetTheCaptainHaveBones(settleSeconds: 2);
        Start($$"""
            { "id": "a", "roles": { "captain": { "optional": true }, "activator": {} }, "steps": [{ "timeline": { "seconds": 3, "entries": [
              { "time": 0, "command": "put", "who": "activator", "at": [-9, 0, 0] }, {{entries}}
            ] } }] }
            """);
        EntityId captain = Find("captain");
        Play("a");
        RunUntil(() => _world.View.IsDead(captain));
        Assert.AreEqual(-10, X("captain"), 0.05f, "nothing moves them before the bones do");
        Run(3 * TicksPerSecond);

        Assert.IsTrue(_world.View.IsRagdoll(captain));
        Assert.AreEqual(-12, X("captain"), 0.5f);
        Assert.IsEmpty(_warnings);
    }

    // Whoever dies would lie still after a second, and is in the air for longer.
    [TestMethod]
    [DataRow(true, false)]
    [DataRow(true, true)]
    [DataRow(false, false)]
    public void WhoeverIsKnockedUpRisesAsFarAsWrittenAndLandsAtTheSameTimeWithBonesAndWithout(bool hasBones, bool dies)
    {
        if (hasBones)
        {
            LetTheCaptainHaveBones(settleSeconds: 1);
        }
        Start($$"""
            { "id": "a", "roles": { "captain": { "optional": true } }, "steps": [{ "timeline": { "seconds": 3, "entries": [
              { "time": 0.5, "command": "knock_down", "who": "captain", "from": [-5, 0, 0], "metres": 2, "height": 2 }{{(dies ? """, { "time": 0.5, "command": "kill", "who": "captain" }""" : "")}}
            ] } }] }
            """);
        EntityId captain = Find("captain");
        Play("a");
        Run(5);
        BonePose[] bones = new BonePose[RagdollMotion.MostBones];
        (float top, int last) = (0, 0);
        for (int step = 1; step <= 2 * TicksPerSecond; step++)
        {
            Run(1);
            float risen = _world.View.TryReadBones(captain, bones, out _) ? bones[0].Position.Y - 1 : _world.View.GetPlace(captain).Position.Y;
            top = MathF.Max(top, risen);
            last = risen > 0.1f ? step : last;
        }

        Assert.AreEqual(hasBones, _world.View.IsRagdoll(captain));
        Assert.AreEqual(2, top, 0.1f);
        Assert.AreEqual(1.3f, last / (float)TicksPerSecond, 0.11f);
        Assert.AreEqual(-12, X("captain"), 0.8f);
        Assert.IsEmpty(_warnings);
    }

    [TestMethod]
    [DataRow("knock", "")]
    [DataRow("knock, kill", """, { "time": 0.5, "command": "kill", "who": "captain" }""")]
    public void WhoeverIsKnockedDownAsTheyWalkFallsOnFromTheirStride(string what, string kill)
    {
        LetTheCaptainHaveBones(settleSeconds: 2);
        Start($$"""
            { "id": "a", "roles": { "captain": { "optional": true } }, "steps": [{ "timeline": { "seconds": 3, "entries": [
              { "time": 0, "command": "walk", "who": "captain", "to": "left", "speed": 2 },
              { "time": 0.5, "command": "knock_down", "who": "captain", "from": [-5, 0, 0], "metres": 2 }{{kill}}
            ] } }] }
            """);
        EntityId captain = Find("captain");
        Play("a");
        RunUntil(() => _world.View.IsRagdoll(captain));

        BonePose[] bones = new BonePose[RagdollMotion.MostBones];
        Assert.IsTrue(_world.View.TryReadBones(captain, bones, out _));
        Vector3 leg = Vector3.Transform(Vector3.UnitY, Quaternion.Conjugate(bones[0].Orientation) * bones[2].Orientation);
        Assert.AreEqual(LegOfStride, MathF.Atan2(MathF.Abs(leg.Z), -leg.Y), 0.05f, what);
        Assert.AreEqual(kill.Length > 0, _world.View.IsDead(captain));
    }

    // From hanging down, in radians.
    private const float LegOfStride = 0.7f;

    private static string WithLegAt(float radians) => ClipPoses.ToText(
        [new(Vector3.UnitY, Quaternion.Identity), new(default, Quaternion.Identity), new(default, Quaternion.CreateFromAxisAngle(Vector3.UnitX, radians) * new Quaternion(0, 0, 1, 0))], 3);

    [TestMethod]
    public void AThrowHasAHeightOrATime()
    {
        IReadOnlyList<ContentProblem> problems = Declare("""{ "id": "a", "roles": { "captain": {} }, "steps": [{ "command": "knock_down", "who": "captain", "from": "left", "height": 2, "seconds": 1 }] }""");

        Assert.Contains("'height' or 'seconds'", Assert.ContainsSingle(problems).Message);
    }

    private void LetTheCaptainHaveBones(float settleSeconds)
    {
        _captain = "soldier";
        _entities = $$"""{ "id": "soldier", "body": { "radius": 0.3, "height": 1.8 }, "death": { "kind": "ragdoll", "skeleton": "man", "settleSeconds": {{settleSeconds}} } }, """;
        _ground = new();
        _ground.Add(1, [new(-20, 0, -20), new(-20, 0, 20), new(20, 0, 20), new(20, 0, -20)], [0, 1, 2, 0, 2, 3], default, Quaternion.Identity);
        _ragdolls = new BepuRagdollProvider().Create(_ground);
    }
}
