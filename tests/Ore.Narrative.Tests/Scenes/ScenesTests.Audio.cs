// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using System.Text.Json;
using Ore.Content;
using Ore.Narrative.Scenes;
using Ore.Presentation.Scenes;
using Ore.Simulation;

namespace Ore.Narrative.Tests.Scenes;

/// <content>The sounds with a name of scenes.</content>
public sealed partial class ScenesTests
{
    [TestMethod]
    [DataRow("""{ "audio": { "name": "hum", "sound": "" } }""", "are not empty")]
    [DataRow("""{ "audio": { "name": "hum", "sound": "hum", "pitch": 0 } }""", "'pitch' is above 0")]
    [DataRow("""{ "audio": { "name": "hum", "volume": 2 } }""", "Without 'sound' it fades out")]
    [DataRow("""{ "audio": { "name": "hum", "sound": "hum", "at": "lef" } }""", "'lef' is not one of the roles or a thing")]
    [DataRow("""{ "audioLevel": { "of": "music", "volume": 1.5 } }""", "'volume' is from 0 to 1")]
    [DataRow("""{ "audioLevel": { "of": [], "volume": 0 } }""", "'of' names a kind")]
    public void WhatIsWrongInASoundOrALevelIsToldAtLoad(string step, string expected)
    {
        IReadOnlyList<ContentProblem> problems = Declare($$"""{ "id": "a", "roles": { "captain": {} }, "steps": [{{step}}] }""");

        Assert.Contains(problem => problem.Message.Contains(expected, StringComparison.Ordinal), problems, string.Join('\n', problems));
    }

    // Each second of the scene is 10 ticks. A view that has heard nothing of what came before hears the same after a load.
    [TestMethod]
    [DoNotParallelize]
    public void ASoundGoesOnThroughItsChangesAndBeginsAnewOnceItHasEndedOrIsAnother()
    {
        Start("""
            { "id": "a", "roles": { "captain": {}, "arrow": { "what": "dart", "on": "captain" } }, "steps": [{ "timeline": { "seconds": 12, "entries": [
              { "time": 0, "audio": { "name": "hum", "sound": "low", "at": [4, 1, 0], "volume": 0.5, "seconds": 1 } },
              { "time": 0, "audio": { "name": "along", "sound": "whirr", "at": "arrow" } },
              { "time": 2, "audio": { "name": "hum", "sound": "low", "at": [8, 1, 0], "volume": 1.5, "pitch": 3, "seconds": 1 } },
              { "time": 4, "audio": { "name": "hum", "seconds": 2 } },
              { "time": 5, "audio": { "name": "hum", "sound": "low", "at": [8, 1, 0], "seconds": 1 } },
              { "time": 7, "audio": { "name": "hum", "seconds": 1 } },
              { "time": 9, "audio": { "name": "hum", "sound": "low", "at": [8, 1, 0] } },
              { "time": 10, "audio": { "name": "hum", "sound": "low" } },
              { "time": 11, "audio": { "name": "hum", "sound": "high" } }] } }] }
            """);
        using StringWriter lines = new();
        using SceneEventLog log = new(lines, () => 0, static () => null, static _ => null) { Scenes = new ScenesView(_scenes, static (_, _) => null) };
        log.Attach(_world);
        Play("a");
        long began = 0;
        for (int step = 0; step < 10 && began == 0; step++)
        {
            Run(1);
            log.Follow(_world);
            began = Hear("along")?.Began ?? 0;
        }
        Assert.AreSequenceEqual(["low", "whirr"], lines.ToString().Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(static line => JsonElement.Parse(line).GetProperty("with").GetString()));

        AssertHum(5, 0, new(4, 1, 0), 0.25f, 1);
        AssertHum(25, 0, new(6, 1, 0), 1, 2);
        Assert.AreEqual(2.5f, Hear("hum")!.Value.Seconds, 1e-3f);
        Take(Load(Save()));
        AssertHum(35, 0, new(8, 1, 0), 1.5f, 3);
        Take(Load(Save()));
        AssertHum(36, 0, new(8, 1, 0), 1.5f, 3);
        AssertHum(50, 0, new(8, 1, 0), 0.75f, 3);
        AssertHum(65, 0, new(8, 1, 0), 1, 1);
        Run((int)(began + 85 - _world.Tick));
        Assert.IsNull(Hear("hum"));
        AssertHum(95, 90, new(8, 1, 0), 1, 1);
        AssertHum(105, 100, null, 1, 1);
        AssertHum(115, 110, null, 1, 1);
        SoundsView view = NewSoundsView();
        List<HeardSound> found = [];
        Assert.AreEqual(0, Allocations.WhenWarm(() => view.Follow(_world.View, found, 0.1f)));
        Assert.AreEqual(WhereAPropIsDrawn, found.Single(static one => one.Name == "along").Position);
        Assert.AreSequenceEqual(["high", "low", "whirr"], _scenes.SoundNames.Order());
        Assert.AreEqual((2, 2), (_scenes.CountMostSounds(withPlace: true), _scenes.CountMostSounds(withPlace: false)));

        HeardSound? Hear(string name)
        {
            List<HeardSound> all = [];
            NewSoundsView().Follow(_world.View, all, 0.1f);
            return all.Where(one => one.Name == name).Cast<HeardSound?>().SingleOrDefault();
        }

        void AssertHum(int ticks, int beganAt, Vector3? at, float volume, float pitch)
        {
            Run((int)(began + ticks - _world.Tick));
            HeardSound hum = Hear("hum")!.Value;
            Assert.AreEqual(began + beganAt, hum.Began, $"{ticks}: {hum}");
            Assert.AreEqual(at is null, hum.Position is null, $"{ticks}: {hum}");
            Assert.AreEqual(0, Vector3.Distance(at ?? default, hum.Position ?? default), 1e-3f, $"{ticks}: {hum}");
            Assert.AreEqual(volume, hum.Volume, 1e-3f, $"{ticks}: {hum}");
            Assert.AreEqual(pitch, hum.Pitch, 1e-3f, $"{ticks}: {hum}");
        }
    }

    [TestMethod]
    public void ASoundFadesOnceItsSceneIsOverOrAnotherTakesItsPlaceButNotOnceAStepHasEndedIt()
    {
        Start("""
            { "id": "a", "steps": [{ "audio": { "name": "hum", "sound": "low" } }, { "audio": { "name": "bell", "sound": "bell" } }, { "wait": 0.5 },
              { "audio": { "name": "hum", "sound": "high" } }, { "audio": { "name": "bell" } }, { "wait": 1 }] }
            """);
        SoundsView view = NewSoundsView();
        List<HeardSound> found = [];
        Play("a");
        Run(4);
        view.Follow(_world.View, found, 0.1f);
        Assert.AreSequenceEqual(["bell 1", "low 1"], Heard());

        Run(5);
        view.Follow(_world.View, found, 0.25f);
        Assert.AreSequenceEqual(["high 1", "low 0.5"], Heard());
        Run(15);
        view.Follow(_world.View, found, 0.25f);
        Assert.AreSequenceEqual(["high 0.5"], Heard());

        IEnumerable<string> Heard() => found.Select(static one => $"{one.Sound} {one.Volume}").Order();
    }

    [TestMethod]
    [DoNotParallelize]
    public void TheLowestLevelOfAKindCountsAndGoesBackOnceItsSceneIsOver()
    {
        Start("""
            { "id": "a", "steps": [{ "audioLevel": { "of": ["music", "world"], "volume": 0.2, "seconds": 1 } }, { "audioLevel": { "of": "world", "seconds": 1 } }, { "wait": 0.5 }] },
            { "id": "b", "steps": [{ "audioLevel": { "of": "music", "volume": 0.5 } }, { "wait": 60 }] }
            """);
        AudioLevelsView view = new(new ScenesView(_scenes, static (_, _) => null));
        List<SceneAudioLevel> steps = [];
        Play("a");
        while (steps.Count == 0)
        {
            Run(1);
            _scenes.FindAudioLevels(_world.View, steps);
        }
        Run(5);
        AssertLevels(0.6f, 0.6f);
        Play("b");
        Run(10);
        AssertLevels(0.2f, 0.6f);
        Assert.AreEqual(0, Allocations.WhenWarm(() => view.Follow(_world.View, 0, 1)));
        Run(20);
        view.Follow(_world.View, 0.25f);
        Assert.AreEqual(0.5f, view.GetLevel("music"), 1e-3f);
        view.Clear();
        AssertLevels(0.5f, 1);
        Assert.AreSequenceEqual(["music", "world"], _scenes.KindsWithLevel.Order());

        void AssertLevels(float music, float world)
        {
            view.Follow(_world.View, 0.1f);
            Assert.AreEqual(music, view.GetLevel("music"), 0.081f, "music");
            Assert.AreEqual(world, view.GetLevel("world"), 0.081f, "world");
        }
    }

    [TestMethod]
    public void AKindGoesOnFromItsOwnLevelWhenSeveralChangeTogether()
    {
        Start("""
            { "id": "a", "steps": [{ "audioLevel": { "of": "world", "volume": 0.2 } }, { "audioLevel": { "of": "music", "volume": 0.4 } }, { "wait": 1 },
              { "audioLevel": { "of": ["music", "world"], "volume": 0.8, "seconds": 10 } }, { "wait": 60 }] }
            """);
        Play("a");
        Run(15);
        AudioLevelsView view = new(new ScenesView(_scenes, static (_, _) => null));
        view.Follow(_world.View, 0.1f);

        Assert.AreEqual(0.4f, view.GetLevel("music"), 0.05f);
        Assert.AreEqual(0.2f, view.GetLevel("world"), 0.05f);
    }

    private SoundsView NewSoundsView() => new(new ScenesView(_scenes, static (_, _) => null), target => target.Point ?? (target.Who == Find("arrow") ? WhereAPropIsDrawn : null));
}
