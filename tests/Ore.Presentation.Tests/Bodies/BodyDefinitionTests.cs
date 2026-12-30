// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Content.Tests;
using Ore.Presentation.Bodies;

namespace Ore.Presentation.Tests.Bodies;

[TestClass]
public sealed class BodyDefinitionTests
{
    [TestMethod]
    public void ABodyWhoseRunIsNotFasterThanItsWalkIsAFault()
    {
        ContentCatalog catalog = new(new MemoryContentFiles
        {
            ["bodies/all.json"] = """
                [
                  { "id": "good", "scene": "a", "height": 1.8, "stances": { "unarmed": { "idle": "i", "walk": { "clip": "w", "speed": 1 }, "run": { "clip": "r", "speed": 5 } } } },
                  { "id": "slow", "scene": "a", "height": 1.8, "stances": { "unarmed": { "idle": "i", "walk": { "clip": "w", "speed": 5 }, "run": { "clip": "r", "speed": 5 } } } },
                  { "id": "early", "inherits": "good", "stances": { "unarmed": { "actions": { "spell": { "clips": [{ "clip": "c", "hitAt": -1 }] } } } } },
                  { "id": "leaper", "inherits": "good", "stances": { "unarmed": { "jump": { "clip": "j", "takeoffAt": 0.5, "landingAt": 0.5 } } } },
                  { "id": "hopper", "inherits": "good", "stances": { "unarmed": { "jump": "hop" } } },
                  { "id": "flat", "scene": "a", "height": 0, "stances": {} },
                  { "id": "dash", "scene": "a", "height": 1.8, "stances": { "unarmed": { "idle": "i", "walk": { "clip": "w", "speed": 1 }, "sprint": { "clip": "s", "speed": 5 } } } }
                ]
                """,
        });
        DefinitionCatalog<BodyDefinition> bodies = catalog.AddDefinitions<BodyDefinition>("bodies", check: BodyDefinition.Check);

        IReadOnlyList<ContentProblem> problems = catalog.Load();

        Assert.IsTrue(problems.Any(problem => problem.Message.Contains("faster than walking")));
        Assert.IsTrue(problems.Any(problem => problem.Message.Contains("higher than 0")));
        Assert.IsTrue(problems.Any(problem => problem.Message.Contains("at least one stance")));
        Assert.Contains("(4,88)", problems.Single(problem => problem.Message.Contains("'c'")).ToString(), "It is told at the kind of action.");
        Assert.Contains("has a run too", problems.Single(problem => problem.ToString().Contains("(8,")).Message);
        Assert.Contains("(5,", problems.Single(problem => problem.Message.Contains("'j'")).ToString());
        Assert.IsTrue(bodies.TryGet(new DefinitionId("hopper"), out BodyDefinition? hopper) && hopper.Stances["unarmed"].Jump == new JumpClip { Clip = "hop" });
        Assert.IsFalse(problems.Any(problem => problem.Path.Contains("good")));
        Assert.IsTrue(bodies.TryGet(new DefinitionId("good"), out BodyDefinition? good) && good.Stances["unarmed"].Run?.Speed == 5);
    }

    [TestMethod]
    public void TheBonesOfAGazeAreNamedAloneOrWithTheirSharesAndTheyAndThoseOfTheArmsAreChecked()
    {
        ContentCatalog catalog = new(new MemoryContentFiles
        {
            ["bodies/all.json"] = """
                [
                  { "id": "good", "scene": "a", "height": 1.8, "stances": { "unarmed": { "idle": "i", "walk": { "clip": "w", "speed": 1 } } },
                    "gaze": { "neck": { "bone": "n", "share": 0.3 }, "head": "h", "eyes": ["l", { "bone": "r", "yawRadians": 0.2 }], "waitSeconds": 0.4 } },
                  { "id": "greedy", "inherits": "good", "gaze": { "head": { "bone": "h", "share": 2 } } },
                  { "id": "owl", "inherits": "good", "gaze": { "head": { "bone": "h", "yawRadians": 4 } } },
                  { "id": "slow", "inherits": "good", "gaze": { "head": "h", "waitSeconds": -1, "lagSeconds": 3, "mostRadiansPerSecond": 0, "letsGoRadians": 3 } },
                  { "id": "stiff", "inherits": "good", "arms": { "left": { "upper": "u", "lower": "u", "hand": "h" } } }
                ]
                """,
        });
        DefinitionCatalog<BodyDefinition> bodies = catalog.AddDefinitions<BodyDefinition>("bodies", check: BodyDefinition.Check);

        IReadOnlyList<ContentProblem> problems = catalog.Load();

        Assert.HasCount(7, problems);
        Assert.Contains("from 0 to 1", problems[0].Message);
        Assert.Contains("half a turn", problems[1].Message);
        Assert.AreSequenceEqual(["$[3].gaze.waitSeconds", "$[3].gaze.lagSeconds", "$[3].gaze.mostRadiansPerSecond", "$[3].gaze.letsGoRadians"], problems.Skip(2).Take(4).Select(static problem => problem.JsonPath));
        Assert.Contains("three bones", problems[6].Message);
        Assert.IsTrue(bodies.TryGet(new DefinitionId("good"), out BodyDefinition? good));
        Assert.AreEqual(new GazeBone { Bone = "n", Share = 0.3f }, good.Gaze!.Neck);
        Assert.AreEqual(new GazeBone { Bone = "h" }, good.Gaze.Head);
        Assert.AreSequenceEqual([new GazeBone { Bone = "l" }, new GazeBone { Bone = "r", YawRadians = 0.2f }], good.Gaze.Eyes);
        Assert.AreEqual((0.4f, 0.25f), (good.Gaze.WaitSeconds, good.Gaze.LagSeconds));
    }

    [TestMethod]
    public void ABodyIsExactlyOneOfDeadDownThrownActingOrMovingInThatOrder()
    {
        BodyAction action = new(new DefinitionId("blow"), 0.3f, 0, 0.5f, 0.1f);

        Assert.AreEqual(BodyPose.Dead, new BodyReading(BodyCondition.Dead, action, 0.5f).Pose);
        Assert.AreEqual(BodyPose.Down, new BodyReading(BodyCondition.Down, action, 0.5f).Pose);
        Assert.AreEqual(BodyPose.Thrown, new BodyReading(BodyCondition.Up, action, 0.5f).Pose);
        Assert.AreEqual(BodyPose.Acting, new BodyReading(BodyCondition.Up, action).Pose);
        Assert.AreEqual(BodyPose.Moving, new BodyReading(BodyCondition.Up).Pose);
    }

    [TestMethod]
    public void AStanceIsFoundByTheMarksOfWhatIsHeldInTheOrderOfTheDefinitionAndTheOneWithoutMarksIsTheLastResort()
    {
        BodyStance Stance(params string[] marks) => new()
        {
            Marks = [.. marks.Select(mark => new DefinitionId(mark))],
            Idle = "i",
            Walk = new() { Clip = "w", Speed = 1 },
            Run = new() { Clip = "r", Speed = 5 },
        };
        BodyDefinition body = new()
        {
            Id = new("body"),
            Scene = "a",
            Height = 1.8f,
            Stances = new OrderedDictionary<string, BodyStance> { ["bare"] = Stance(), ["sword"] = Stance("sword"), ["bow"] = Stance("bow") },
        };
        HeldThing Thing(string mark) => new(new DefinitionId("thing"), [new DefinitionId(mark)]);

        Assert.AreEqual("bare", body.FindStance(null));
        Assert.AreEqual("bare", body.FindStance([Thing("shield")]));
        Assert.AreEqual("bow", body.FindStance([Thing("bow")]));
        Assert.AreEqual("sword", body.FindStance([Thing("bow"), Thing("sword")]));
        Assert.IsTrue(BodyDefinition.Check(body with { Stances = new OrderedDictionary<string, BodyStance> { ["sword"] = Stance("sword") } }).Any());
        Assert.IsTrue(BodyDefinition.Check(body with { Stances = new OrderedDictionary<string, BodyStance> { ["bare"] = Stance() with { Sprint = new() { Clip = "sprint", Speed = 0.1f } } } }).Any());
        Assert.IsTrue(BodyDefinition.Check(body with { Stances = new OrderedDictionary<string, BodyStance> { ["bare"] = Stance() with { Walk = new() { Clip = "walk", Speed = 1, StepsAt = [0.5f, 0.2f] } } } }).Any());
        Assert.IsFalse(BodyDefinition.Check(body).Any());
    }

    [TestMethod]
    [DataRow(0f, 0.2f, 0)]
    [DataRow(0.2f, 0.25f, 1)]
    [DataRow(0.25f, 0.3f, 0)]
    [DataRow(0.2f, 0.8f, 2)]
    [DataRow(0.9f, 0.1f, 0)]
    [DataRow(0.7f, 0.3f, 2)]
    public void AFootThatComesDownIsCountedOnceAlsoWhereTheClipBeginsAgain(float before, float now, int expected)
    {
        ClipSpeed walk = new() { Clip = "walk", Speed = 1, StepsAt = [0.5f, 1.5f] };
        Assert.AreEqual(expected, walk.CountSteps(clipSeconds: 2, before, now));
    }
}
