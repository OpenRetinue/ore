// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Content;
using Ore.Narrative.Scenes;
using Ore.Navigation;
using Ore.Presentation.Scenes;
using Ore.Simulation.Movement;
using Ore.Simulation.Orders;
using Ore.Simulation.Rules;

namespace Ore.Narrative.Tests.Scenes;

/// <content>Steps that several do together.</content>
public sealed partial class ScenesTests
{
    private Vector3 At(string name) => _world.View.GetPlace(name == "activator" ? _hero : Find(name)).Position;

    private void AssertStand(Vector3 captain, Vector3 guard, Vector3 activator)
    {
        Assert.AreEqual(0, Vector3.Distance(captain, At("captain")), 0.15f, $"captain {At("captain")}");
        Assert.AreEqual(0, Vector3.Distance(guard, At("guard")), 0.15f, $"guard {At("guard")}");
        Assert.AreEqual(0, Vector3.Distance(activator, At("activator")), 0.15f, $"activator {At("activator")}");
    }

    // They come from far apart, so they are put side by side, and keep that on the way.
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void SeveralArePutSideBySideAndWalkTogether(bool isSkipped)
    {
        _timelines = """
            { "id": "t", "seconds": 3, "entries": [
              { "time": 0, "command": "put", "who": ["one", "two", "three"], "at": [0, 0, -2] },
              { "time": 0.2, "effectTime": 1.5, "command": "walk", "who": ["one", "two", "three"], "to": "left" },
              { "time": 1.4, "command": "count_walks" },
              { "time": 1.7, "command": "count_walks" }] }
            """;
        Start("""
            { "id": "a", "skippable": true, "roles": { "captain": {}, "guard": {}, "activator": {} }, "steps": [
              { "timeline": "t", "cast": { "one": "captain", "two": "guard", "three": "activator" } }] }
            """);
        Play("a");
        Run(2);
        if (isSkipped)
        {
            _world.Request(_scenes.Skip, new SkipScene(_world.Entity, new("a"), _hero));
            Run(2);
        }
        else
        {
            AssertStand(new(0, 0, -2), new(-1.1f, 0, -2), new(1.1f, 0, -2));
            RunUntil(() => _told.Contains("a Finished"));
            AssertTold("3 walks", "0 walks", "a Finished");
        }

        AssertStand(new(-5, 0, 0), new(-6.1f, 0, 0), new(-3.9f, 0, 0));
        Assert.IsEmpty(_warnings);
    }

    // The guard stands where the activator is to go, who tries again after the captain has arrived.
    [TestMethod]
    public void WhoeverTriesAgainKeepsTheirPlaceToTheOthers()
    {
        Start("""
            { "id": "a", "roles": { "captain": {}, "activator": {} }, "steps": [
              { "command": "walk", "who": ["captain", "activator"], "to": [0, 0, -3], "speed": 10, "retryAfter": 1, "retries": 3 }] }
            """);
        Play("a");
        Run(4 * TicksPerSecond);
        _world.PutBodies([new BodyPlacement(Find("guard"), new NavigationPlace(new Vector3(20, 0, 0)), 0)]);
        RunUntil(() => _told.Contains("a Finished"));

        AssertStand(new(0, 0, -3), new(20, 0, 0), new(10, 0, 0));
        Assert.IsEmpty(_warnings);
    }

    [TestMethod]
    public void WhatFailsForOneOfSeveralIsToldWithTheirNameAndStopsNobodyElse()
    {
        _busy.Add("captain");
        _timelines = """
            { "id": "t", "seconds": 3, "entries": [
              { "time": 0, "command": "walk", "who": ["captain", "guard", "activator"], "to": "left", "speed": 5 }] }
            """;
        Start("""
            { "id": "a", "roles": { "captain": { "optional": true }, "guard": {}, "activator": { "held": false } }, "steps": [
              { "command": "put", "who": ["captain", "guard"], "at": [6, 0, 0] },
              { "timeline": "t" },
              { "command": "face", "who": ["guard", "activator"], "at": "captain" }] }
            """);
        Play("a");
        Run(3);
        ScenePlaybackLines("a", "activator: walk to left speed 5 (timelines/all.json(2))");
        _world.Attach(_hero, new MoveTo(new Walk(new NavigationPlace(new Vector3(0, 0, 8)), 5)));
        RunUntil(() => _told.Contains("a Finished"));

        AssertStand(new(-10, 0, 0), new(-5, 0, 0), At("activator"));
        Assert.Contains("timelines/all.json(2), 'walk' (activator, left): another order took its place.", Assert.ContainsSingle(_warnings));
    }

    [TestMethod]
    [DataRow(""" { "effectTime": 1, "command": "walk", "who": ["captain", "guard"], "to": "left" }, { "time": 0.5, "command": "jump", "who": ["guard"], "to": "right", "seconds": 0.2, "height": 1 } """, "'guard' is still moved by the entry 1")]
    [DataRow(""" { "time": 0, "command": "walk", "who": ["captain", "lever"], "to": "left", "speed": 1 } """, "'lever' is given an order, and is not one of the roles.")]
    [DataRow(""" { "time": 0, "command": "walk", "who": ["captain", "guard"], "to": "left", "speed": "fast(" } """, "")]
    [DataRow(""" { "time": 0, "command": "walk", "who": [], "to": "left", "speed": 1 } """, "which 'walk' needs for 'who'")]
    public void WhatIsWrongForSeveralIsToldOnce(string entries, string expected)
    {
        IReadOnlyList<ContentProblem> problems = Declare($$"""
            { "id": "a", "roles": { "captain": {}, "guard": {} }, "steps": [{ "timeline": { "seconds": 2, "entries": [{{entries}}] } }] }
            """);

        Assert.Contains(expected, Assert.ContainsSingle(problems).Message);
    }

    private void ScenePlaybackLines(string scene, string expected)
    {
        ScenesView view = new(_scenes, static (world, thing) => world.TryGetPlace(thing, out NavigationPlace place) ? place.Position : null);
        using ScenePlayback playback = new(view, new(scene));
        playback.Begin(_world);
        Assert.Contains(expected, playback.Describe());
    }
}
