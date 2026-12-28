// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Content;
using Ore.Narrative.Scenes;
using Ore.Presentation.Scenes;
using Ore.Simulation;
using Ore.Simulation.State;

namespace Ore.Narrative.Tests.Scenes;

/// <content>The scripts that scenes have on their people.</content>
public sealed partial class ScenesTests
{
    [TestMethod]
    [DataRow("""{ "script": { "who": "captain", "name": "" } }""", "'name' is not empty")]
    [DataRow("""{ "script": { "who": "captain", "name": "sink", "weight": 2 } }""", "'weight' is from 0 to 1")]
    [DataRow("""{ "script": { "who": "gate", "name": "sink" } }""", "'gate' is not one of the roles that the scene holds")]
    [DataRow("""{ "script": { "who": "captain", "name": "sink", "places": { "target": "lef" } } }""", "'lef' is not one of the roles or a thing")]
    [DataRow("""{ "script": { "who": "captain", "name": "sink", "places": { "target": { "of": "captain", "when": "hit" } } } }""", "'when' is for the entries of a timeline")]
    [DataRow("""{ "script": { "who": "captain", "name": "sink" } }, { "script": { "who": "captain", "name": "shake" } }""", "nobody has two")]
    public void WhatIsWrongInAScriptIsToldAtLoad(string steps, string expected)
    {
        IReadOnlyList<ContentProblem> problems = Declare($$"""{ "id": "a", "roles": { "captain": {} }, "steps": [{{steps}}] }""");

        Assert.Contains(problem => problem.Message.Contains(expected, StringComparison.Ordinal), problems, string.Join('\n', problems));
    }

    // Each second of the scene is 10 ticks. A view that has seen nothing of what came before finds the same after a load.
    [TestMethod]
    [DoNotParallelize]
    public void AScriptIsToldOfEachStepWithItsNameAlsoAfterALoadAndBeginsAnewOnceItsWeightHasComeTo0()
    {
        Start("""
            { "id": "a", "roles": { "captain": {}, "arrow": { "what": "dart", "on": "captain" } }, "steps": [{ "cast": { "hero": "captain" }, "timeline": { "seconds": 9, "entries": [
              { "time": 0, "moment": "hit", "script": { "who": "hero", "name": "slide", "parameters": { "depth": 0.5 }, "places": { "ball": "arrow", "from": [1, 2, 3] }, "seconds": 1 } },
              { "time": 2, "script": { "who": "hero", "name": "slide", "parameters": { "act": "throw" }, "places": { "from": { "between": ["arrow", [1, 2, 3]], "share": 0.25 }, "stood": { "of": "hero", "when": "hit" } } } },
              { "time": 4, "script": { "who": "hero", "name": "slide", "weight": 0, "seconds": 1 } },
              { "time": 7, "script": { "who": "hero", "name": "slide" } }] } }] }
            """);
        Play("a");
        List<SceneScript> told = [];
        while (told.Count == 0)
        {
            Run(1);
            _scenes.FindScripts(_world.View, told);
        }
        long began = told[0].Since;

        RunningScript first = See(5)!;
        Assert.AreEqual((0.5f, 0.5f, 1), (first.Weight, first.Seconds, first.Steps.Count));
        Assert.AreEqual((WhereAPropIsDrawn, new Vector3(1, 2, 3), null), (first.FindPlace("ball"), first.FindPlace("from"), first.FindPlace("to")));

        See(24);
        Take(Load(Save()));
        RunningScript loaded = See(25)!;
        Assert.AreEqual((1f, 2.5f), (loaded.Weight, loaded.Seconds));
        Assert.AreSequenceEqual([(0, 2.5f, "depth"), (1, 0.5f, "act")], loaded.Steps.Select(static step => (step.Number, step.SecondsAgo, step.Parameters.Keys.Single())));
        Assert.AreEqual((WhereAPropIsDrawn, Vector3.Lerp(WhereAPropIsDrawn, new(1, 2, 3), 0.25f)), (loaded.FindPlace("ball"), loaded.FindPlace("from")));
        Assert.AreEqual(_world.View.TryGetPosition(Find("captain"), out Vector3 stands) ? stands + new Vector3(0, 0.9f, 0) : null, loaded.FindPlace("stood"));

        ScriptsView view = NewScriptsView();
        List<RunningScript> found = [];
        view.Follow(_world.View, found, 0.02f, 0);
        RunningScript seen = found.Single();
        List<float> seconds = [seen.Seconds];
        for (int picture = 1; picture < 10; picture++)
        {
            if (picture == 5)
            {
                Run(1);
            }
            view.Follow(_world.View, found, 0.02f, picture % 5 / 5f);
            seconds.Add(seen.Seconds);
        }
        Assert.IsTrue(seconds.Zip(seconds.Skip(1)).All(static pair => MathF.Abs(pair.Second - pair.First - 0.02f) < 1e-3f), string.Join(' ', seconds));
        Assert.AreEqual(seen.Seconds, seen.Steps[0].SecondsAgo);
        Assert.AreEqual(0, Allocations.WhenWarm(() => view.Follow(_world.View, found, 0.02f)));

        Assert.AreEqual(0.5f, See(45)!.Weight, 1e-3f);
        Assert.IsNull(See(55));
        view.Follow(_world.View, found, 0.02f);
        Assert.IsTrue(seen.HasEnded);
        Assert.IsEmpty(found);
        Assert.AreEqual((1f, 0.5f, 1), (See(75)!.Weight, See(75)!.Seconds, See(75)!.Steps.Count));

        RunningScript? See(int ticks)
        {
            Run((int)(began + ticks - _world.Tick));
            List<RunningScript> all = [];
            NewScriptsView().Follow(_world.View, all, 0.1f);
            return all.SingleOrDefault();
        }
    }

    [TestMethod]
    public void AScriptGoesSoftlyWithItsSceneAndASceneRemembersOnlyItsLastSteps()
    {
        Start("""
            { "id": "a", "roles": { "captain": {} }, "steps": [{ "repeat": [{ "script": { "who": "captain", "name": "shake", "seconds": 0.1 } }, { "wait": 0.1 }] }] }
            """);
        ScriptsView view = NewScriptsView();
        List<RunningScript> found = [];
        Play("a");
        Run(100);
        view.Follow(_world.View, found, 0.1f);
        RunningScript shake = found.Single();
        Assert.AreEqual((1f, StepScript.MostStepsKept), (shake.Weight, shake.Steps.Count));
        Assert.IsGreaterThan(8, shake.Seconds);
        float before = shake.Seconds;

        _world.Request(_scenes.Stop, new StopScene(_world.Entity, new("a")));
        Run(2);
        view.Follow(_world.View, found, 0.25f);
        Assert.AreEqual((0.5f, before + 0.25f), (shake.Weight, shake.Seconds));
        view.Follow(_world.View, found, 0.25f);
        Assert.IsEmpty(found);
        Assert.IsTrue(shake.HasEnded);
    }

    private ScriptsView NewScriptsView() => new(new ScenesView(_scenes, static (_, _) => null), target => target.Point ?? (target.Who == Find("arrow") ? WhereAPropIsDrawn : null));
}
