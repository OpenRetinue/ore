// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text.Json;
using Ore.Narrative.Scenes;
using Ore.Presentation.Scenes;

namespace Ore.Presentation.Tests.Scenes;

[TestClass]
public sealed class ScenePlaybackTests
{
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void ASecondIsTheSameMomentWhetherWhatComesBeforeIsSeenOrNot(bool talksStopTheWorld)
    {
        (string seen, long ticks) = PlayTo(4, isSeen: true, talksStopTheWorld);
        Assert.AreEqual((seen, ticks), PlayTo(4, isSeen: false, talksStopTheWorld));
    }

    [TestMethod]
    public void TheSceneIsPlayedToItsEndWithTheFirstAnswerAndSaysWhoDoesWhat()
    {
        using MeetingGame game = new();
        using ScenePlayback playback = new(game.View, new("meeting"), game.Talks) { SecondsBefore = 1 };
        playback.Begin(game.World, game.Hero);
        long began = game.World.Tick;
        Run(game, playback, 0);
        Assert.AreEqual(began + 10, game.World.Tick);
        Assert.Contains("captain: walk to [5, 0, 0] speed 2 (steps[0])", playback.Describe());
        Run(game, playback, 2.5);
        Assert.AreSequenceEqual(["activator: stands", "captain: talk listener activator text meeting (steps[1])"], playback.Describe());

        Run(game, playback, double.PositiveInfinity);
        Assert.AreEqual((SceneEnd.Finished, null), (playback.End, playback.Fault));
        Assert.IsGreaterThan(8.0, playback.Seconds!.Value);
        Assert.AreEqual("captain", playback.Roles.Single(static one => one.Value != "activator").Value);
    }

    [TestMethod]
    public void ATimelineIsToldByItsEntriesThatHaveBegunAndByWhoPlaysThem()
    {
        using MeetingGame game = new();
        using ScenePlayback playback = new(game.View, new("parade"));
        playback.Begin(game.World, game.Hero);
        Run(game, playback, 1);
        Assert.AreSequenceEqual(["activator: stands", "captain: walk to [5, 0, 0] (timelines/all.json(2))"], playback.Describe());

        Run(game, playback, 1.8);
        Assert.AreEqual("activator: jump to [1, 0, 0] height 1 (timelines/all.json(3))", playback.Describe()[0]);
    }

    [TestMethod]
    public void ItSaysWhyASceneDidNotBeginOrWasBrokenOff()
    {
        using MeetingGame game = new();
        using ScenePlayback missing = new(game.View, new("metting"));
        missing.Begin(game.World);
        Run(game, missing, 0);
        Assert.AreEqual((true, null, "did not begin: there is no scene 'metting'"), (missing.IsOver, missing.Seconds, missing.Fault));

        using ScenePlayback endless = new(game.View, new("endless"));
        endless.Begin(game.World, game.Hero);
        Run(game, endless, 1);
        game.World.Remove(game.Hero);
        Run(game, endless, 5);
        Assert.AreEqual(SceneEnd.BrokenOff, endless.End);
        Assert.StartsWith("broken off: ", endless.Fault);
    }

    [TestMethod]
    public void AnEventHasTheSecondsOfTheSceneAndOfTheFilmApart()
    {
        using MeetingGame game = new();
        using StringWriter writer = new();
        double? scene = null;
        using SceneEventLog log = new(writer, () => scene, () => 0.5, who => who == game.Hero ? "hero" : null);
        log.Attach(game.World);
        Assert.IsTrue(game.World.View.TryFind(new("captain"), out var captain));
        log.Write("hit", captain);
        scene = 4.02;
        log.Write("hit", captain, by: game.Hero, with: "piercing");

        JsonElement line = JsonElement.Parse(writer.ToString());
        Assert.AreEqual("""{"second":4.02,"film":0.5,"what":"hit","who":"captain","by":"hero","with":"piercing","at":[2,0,0]}""", line.GetRawText());
        Assert.AreEqual(1, log.Count);
    }

    private static (string, long) PlayTo(double second, bool isSeen, bool talksStopTheWorld)
    {
        using MeetingGame game = new(talksStopTheWorld);
        using ScenePlayback playback = new(game.View, new("meeting"), game.Talks);
        playback.Begin(game.World, game.Hero);
        long began = game.World.Tick;
        Run(game, playback, second, isSeen);
        return (game.Describe(), game.World.Tick - began);
    }

    private static void Run(MeetingGame game, ScenePlayback playback, double second, bool isSeen = true)
    {
        for (int steps = 0; playback.PaceTo(second) != FastForwardPace.Stop; steps++)
        {
            Assert.IsLessThan(3000, steps);
            // As a game does in its next picture, which there is none of if nobody sees it.
            game.Step(isPaused: isSeen && game.Talks.WantsWorldStopped);
            playback.Follow(game.World, isSeen);
        }
    }
}
