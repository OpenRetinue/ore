// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Content;
using Ore.Narrative.Scenes;
using Ore.Presentation.Bodies;
using Ore.Presentation.Scenes;
using Ore.Simulation;

namespace Ore.Narrative.Tests.Scenes;

/// <content>The lamps of scenes.</content>
public sealed partial class ScenesTests
{
    [TestMethod]
    [DataRow("""{ "lamp": { "name": "", "at": "captain" } }""", "'name' is not empty")]
    [DataRow("""{ "lamp": { "name": "glow", "at": "captain", "range": 0 } }""", "'range' is above 0")]
    [DataRow("""{ "lamp": { "name": "glow", "strength": 2 } }""", "Without 'at' the lamp goes out")]
    [DataRow("""{ "lamp": { "name": "glow", "at": "lef" } }""", "'lef' is not one of the roles or a thing")]
    [DataRow("""{ "lamp": { "name": "glow", "at": { "of": "captain", "when": "hit" } } }""", "'when' is for the entries of a timeline")]
    public void WhatIsWrongInALampIsToldAtLoad(string step, string expected)
    {
        IReadOnlyList<ContentProblem> problems = Declare($$"""{ "id": "a", "roles": { "captain": {} }, "steps": [{{step}}] }""");

        Assert.Contains(problem => problem.Message.Contains(expected, StringComparison.Ordinal), problems, string.Join('\n', problems));
    }

    // The third step begins while the second is under way. A view that has seen nothing of what came before shows the same after a load.
    [TestMethod]
    [DoNotParallelize]
    public void ALampGoesFromWhatIsSeenToWhatTheNextStepSays()
    {
        Start("""
            { "id": "a", "roles": { "captain": {}, "arrow": { "what": "dart", "on": "captain" } }, "steps": [{ "timeline": { "seconds": 9, "entries": [
              { "time": 0, "lamp": { "name": "glow", "at": [4, 1, 0], "color": "#ff0000", "strength": 2, "range": 4, "seconds": 1 } },
              { "time": 0, "lamp": { "name": "other", "at": "arrow" } },
              { "time": 0, "lamp": { "name": "between", "at": { "between": ["arrow", [1, 2, 3]], "share": 0.25 } } },
              { "time": 0, "lamp": { "name": "unseen", "at": { "between": ["arrow", "captain"] } } },
              { "time": 2, "lamp": { "name": "glow", "at": [8, 1, 0], "strength": 4, "range": 8, "castsShadows": true, "seconds": 1 } },
              { "time": 2.5, "lamp": { "name": "glow", "at": [6, 3, 0], "seconds": 1 } },
              { "effectTime": 5, "lamp": { "name": "glow", "seconds": 1 } },
              { "time": 6, "lamp": { "name": "glow", "at": [0, 9, 0], "seconds": 1 } }] } }] }
            """);
        Play("a");
        Run(1);
        List<SceneLamp> steps = [];
        while (steps.Count == 0)
        {
            Run(1);
            _scenes.FindLamps(_world.View, steps);
        }
        long began = steps[0].Since;

        AssertGlow(5, new(4, 1, 0), 1, 4);
        Assert.AreEqual(Vector3.UnitX, Glow().Color);
        AssertGlow(15, new(4, 1, 0), 2, 4);
        AssertGlow(24, new(5.6f, 1, 0), 2.8f, 5.6f);
        Assert.IsTrue(Glow().CastsShadows);
        AssertGlow(30, new(6, 2, 0), 2, 5.5f);
        Take(Load(Save()));
        AssertGlow(30, new(6, 2, 0), 2, 5.5f);
        AssertGlow(45, new(6, 3, 0), 0.5f, 5);
        AssertGlow(55, new(6, 3, 0), 0, 5);
        AssertGlow(65, new(0, 9, 0), 0.5f, 5);
        LampsView view = NewLampsView();
        List<LampLight> found = [];
        Assert.AreEqual(0, Allocations.WhenWarm(() => view.Follow(_world.View, found, 0.1f)));
        Assert.AreEqual(WhereAPropIsDrawn, found.Single(static one => one.Name == "other").Position);
        Assert.AreEqual(Vector3.Lerp(WhereAPropIsDrawn, new(1, 2, 3), 0.25f), found.Single(static one => one.Name == "between").Position);
        Assert.DoesNotContain(static one => one.Name == "unseen", found);

        LampLight Glow()
        {
            List<LampLight> all = [];
            NewLampsView().Follow(_world.View, all, 0.1f);
            return all.Single(static one => one.Name == "glow");
        }

        void AssertGlow(int ticks, Vector3 at, float strength, float range)
        {
            Run((int)(began + ticks - _world.Tick));
            LampLight glow = Glow();
            Assert.AreEqual(0, Vector3.Distance(at, glow.Position), 1e-3f, $"{ticks}: {glow}");
            Assert.AreEqual(strength, glow.Strength, 1e-3f, $"{ticks}: {glow}");
            Assert.AreEqual(range, glow.Range, 1e-3f, $"{ticks}: {glow}");
        }
    }

    [TestMethod]
    public void ALampOfASceneThatIsOverGoesOutBesideThatOfTheNextRun()
    {
        Start("""
            { "id": "a", "skippable": true, "roles": { "captain": {} }, "steps": [{ "lamp": { "name": "glow", "at": [1, 0, 0], "strength": 2 } }, { "wait": 9 }] },
            { "id": "b", "steps": [{ "lamp": { "name": "glow", "at": [2, 0, 0] } }, { "wait": 9 }] }
            """);
        LampsView view = NewLampsView();
        List<LampLight> found = [];
        Play("a");
        Play("b");
        Run(3);
        view.Follow(_world.View, found, 0.1f);
        Assert.AreSequenceEqual([1f, 2f], found.Select(static one => one.Position.X).Order());

        _world.Request(_scenes.Skip, new SkipScene(_world.Entity, new("a"), _hero));
        Run(2);
        Play("a");
        Run(3);
        view.Follow(_world.View, found, 0.25f);
        Assert.AreSequenceEqual([(1f, 1f), (1f, 2f), (2f, 1f)], found.Select(static one => (one.Position.X, one.Strength)).Order());
        view.Follow(_world.View, found, 0.25f);
        Assert.HasCount(2, found);
    }

    private static readonly Vector3 WhereAPropIsDrawn = new(3, 4, 5);

    private LampsView NewLampsView() => new(new ScenesView(_scenes, static (_, _) => null), target => target.Point ?? (target.Who == Find("arrow") ? WhereAPropIsDrawn : null));
}
