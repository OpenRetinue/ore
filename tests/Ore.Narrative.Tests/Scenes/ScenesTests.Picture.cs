// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Content;
using Ore.Narrative.Scenes;
using Ore.Presentation.Cameras;
using Ore.Presentation.Scenes;
using Ore.Simulation;
using Ore.Simulation.State;

namespace Ore.Narrative.Tests.Scenes;

/// <content>How a scene fades the picture and changes the light.</content>
public sealed partial class ScenesTests
{
    [TestMethod]
    [DataRow("""{ "fade": { "to": "blck", "seconds": 1 } }""", "It is 'picture' or a colour")]
    [DataRow("""{ "fade": { "to": "black", "seconds": -1 } }""", "'seconds' of a 'fade' or 'light'")]
    [DataRow("""{ "light": { "to": "dawn", "seconds": 1 } }""", "There is no light 'dawn'")]
    [DataRow("""{ "cameraReturns": { "seconds": 0 } }, { "fade": { "to": "black", "seconds": 1 } }""", "has given the camera back already")]
    [DataRow("""{ "fade": { "to": "black", "seconds": 1 } }""", "Nobody sees it", "")]
    [DataRow("""{ "wait": 1 }""", "stands for the light without a scene", "", """{ "id": "usual" }""")]
    [DataRow("""{ "wait": 1 }""", "stands for the light without a scene", "", """{ "id": "Usual" }""")]
    [DataRow("""{ "wait": 1 }""", "It is a direction", "", """{ "id": "dusk", "sun": { "from": [0, 0, 0] } }""")]
    [DataRow("""{ "wait": 1 }""", "A colour is 'black'", "", """{ "id": "dusk", "fog": { "color": "#12345" } }""")]
    [DataRow("""{ "wait": 1 }""", "either 'density' or 'end'", "", """{ "id": "dusk", "fog": { "begin": 20, "end": 10 } }""")]
    [DataRow("""{ "wait": 1 }""", "later than the one before", "", """{ "id": "dusk" }, { "id": "day", "hours": [{ "at": 8, "light": "dusk" }, { "at": 6, "light": "dusk" }] }""")]
    [DataRow("""{ "wait": 1 }""", "from 0 to below 24", "", """{ "id": "dusk" }, { "id": "day", "hours": [{ "at": 24, "light": "dusk" }] }""")]
    [DataRow("""{ "wait": 1 }""", "and nothing else", "", """{ "id": "dusk" }, { "id": "day", "exposure": 1, "hours": [{ "at": 8, "light": "dusk" }] }""")]
    [DataRow("""{ "wait": 1 }""", "goes by the hour itself", "", """{ "id": "day", "hours": [{ "at": 8, "light": "day" }] }""")]
    [DataRow("""{ "light": { "to": "day", "seconds": 1 } }""", "only the usual light does", """ "takesCamera": "activator", """, """{ "id": "dusk" }, { "id": "day", "hours": [{ "at": 8, "light": "dusk" }] }""")]
    public void WhatIsWrongInAFadeOrALightIsToldAtLoad(string steps, string expected, string camera = """ "takesCamera": "activator", """, string? light = null)
    {
        _lights = light ?? _lights;

        IReadOnlyList<ContentProblem> problems = Declare($$"""{ "id": "a", "roles": { "activator": {} }, {{camera}} "steps": [{{steps}}] }""");

        Assert.Contains(problem => problem.Message.Contains(expected, StringComparison.Ordinal), problems, string.Join('\n', problems));
    }

    // The second begins while the first is under way, and the light has a line of its own.
    [TestMethod]
    public void ARunKeepsTheFadesAndLightsThatStillCount()
    {
        Start("""
            { "id": "a", "roles": { "activator": {} }, "takesCamera": "activator", "steps": [
              { "fade": { "to": "black", "seconds": 0 } }, { "light": { "to": "dusk", "seconds": 1 }, "seconds": 0 }, { "fade": { "to": "white", "seconds": 1 }, "seconds": 0.5 },
              { "fade": { "to": "picture", "seconds": 0.4 } }] }
            """);
        Play("a");
        Run(8);

        List<SceneFade> fades = [];
        List<SceneLight> lights = [];
        _scenes.FindFades(_world.View, _friend, fades);
        _scenes.FindLights(_world.View, _friend, lights);
        Assert.AreSequenceEqual(["black", "white", "picture"], fades.Select(static one => one.Change.To));
        Assert.AreEqual(5, fades[2].Since - fades[1].Since);
        Assert.AreEqual("dusk", Assert.ContainsSingle(lights).Lighting?.Id.Value);
        Assert.IsFalse(_scenes.TryGetCamera(_world.View, _friend, out _));
        // The last one is waited for, so it ends with the scene.
        Run(1);
        AssertTold();
        Run(3);
        AssertTold("a Finished");
        _scenes.FindFades(_world.View, _friend, fades);
        Assert.IsEmpty(fades);
    }

    private static readonly LightValues Own = new() { SunFrom = Vector3.UnitX, SunColor = Vector3.One, SunStrength = 1, AmbientStrength = 0.4f, Exposure = 1 };

    [TestMethod]
    public void FogWithEndsBlendsWithItsOwnKindAlone()
    {
        LightValues clear = Own with { FogEnds = null, FogDensity = 0 };
        LightValues near = Own.With(new Lighting { Id = new("near"), Fog = new() { End = 10 } });
        LightValues far = Own.With(new Lighting { Id = new("far"), Fog = new() { Begin = 20, End = 50 } });
        LightValues haze = far.With(new Lighting { Id = new("haze"), Fog = new() { Density = 0.02f } });

        Assert.AreEqual((0.25f, (20f, 50f)), (clear.Toward(far, 0.25f).FogDensity, clear.Toward(far, 0.25f).FogEnds!.Value));
        Assert.AreEqual((1f, (10f, 30f)), (near.Toward(far, 0.5f).FogDensity, near.Toward(far, 0.5f).FogEnds!.Value));
        Assert.AreEqual((0.01f, null), (haze.Toward(far, 0.25f).FogDensity, haze.Toward(far, 0.25f).FogEnds));
        Assert.AreEqual((0f, 0.5f), (haze.Toward(far, 0.5f).FogDensity, haze.Toward(far, 0.75f).FogDensity));
    }

    // Each step is saved and loaded. A view that has seen nothing of what came before shows the same as one that has seen all.
    [TestMethod]
    [DoNotParallelize]
    public void FadeAndLightAreAsFarAsTheirTimeSays()
    {
        Start("""
            { "id": "a", "roles": { "activator": {} }, "takesCamera": "activator", "cameraReturns": { "seconds": 1 }, "steps": [{ "timeline": { "seconds": 3, "entries": [
              { "time": 0, "fade": { "to": "black", "seconds": 0 } }, { "time": 0, "fade": { "to": "picture", "seconds": 1 } },
              { "effectTime": 2, "light": { "to": "dusk", "seconds": 1 } }, { "time": 1.5, "light": { "to": "usual", "seconds": 1 } },
              { "effectTime": 3, "fade": { "to": "#ff0000", "seconds": 1, "easing": "in" } }] } }] }
            """);
        ScenesView scenes = new(_scenes, static (_, _) => null);
        FadeView seen = new(scenes);
        LightView seenLight = new(scenes);
        ShotCamera camera = new(new(Limits, 1, 1, 9), Limits);
        List<SceneShot> shots = [];
        List<SceneFade> fades = [];
        Play("a");
        Dictionary<int, (PictureFade Fade, LightValues Light)> pictures = [];
        long? began = null;
        bool isOver = false;
        for (int step = 0; step < 50; step++)
        {
            Run(1);
            _scenes.FindFades(_world.View, _friend, fades);
            isOver = began is not null && fades.Count == 0;
            began ??= fades.Count > 0 ? fades[0].Since : null;
            (PictureFade Fade, LightValues Light) picture = (seen.Follow(_world.View, _friend, 0.1f), seenLight.Follow(_world.View, _friend, Own, null, 0.1f));
            if (began is { } since)
            {
                pictures.Add((int)(_world.Tick - since), picture);
            }
            if (!isOver)
            {
                Assert.AreEqual(picture, (new FadeView(scenes).Follow(_world.View, _friend, 0.1f), new LightView(scenes).Follow(_world.View, _friend, Own, null, 0.1f)));
            }
            scenes.FindShots(_world.View, _friend, shots);
            Assert.IsNull(camera.Follow(shots, 70, 0.1f), "The view stays with the player.");
        }

        AssertTold("a Finished");
        Assert.AreEqual(new PictureFade(Vector3.Zero, 0.5f), pictures[5].Fade);
        Assert.AreEqual(0, pictures[15].Fade.Strength);
        Assert.AreEqual(0.36f, pictures[26].Fade.Strength, 1e-3f);
        Assert.AreEqual(Vector3.UnitX, pictures[26].Fade.Color);
        LightValues half = pictures[15].Light;
        Assert.AreEqual(0.75f, half.SunStrength, 1e-3f);
        Assert.AreEqual(0, Vector3.Distance(Vector3.Normalize(new(1, 0, 1)), half.SunFrom), 1e-3f);
        Assert.AreEqual((Vector3.One, 0.4f), (half.FogColor, half.AmbientStrength));
        Assert.AreEqual(0.875f, pictures[20].Light.SunStrength, 1e-3f);
        Assert.AreEqual(Own, pictures[25].Light);
        WorldView world = _world.View;
        Assert.AreEqual(0, Allocations.WhenWarm(() => seen.Follow(world, _friend, 0.1f)));
        Assert.AreEqual(0, Allocations.WhenWarm(() => seenLight.Follow(world, _friend, Own, null, 0.1f)));
    }

    [TestMethod]
    [DataRow("finish")]
    [DataRow("skip")]
    [DataRow("break")]
    [DataRow("stronger")]
    public void NothingIsLeftOfAFadeSoonAfterItsScene(string how)
    {
        Start($$"""
            { "id": "a", "skippable": true, "roles": { "activator": { "held": false } }, "takesCamera": "activator", "steps": [{ "fade": { "to": "black", "seconds": 0 } }, { "wait": {{(how == "finish" ? 0.4 : 9)}} }] },
            { "id": "c", "priority": 1, "roles": { "activator": { "held": false } }, "takesCamera": "activator", "steps": [{ "wait": 5 }] }
            """);
        ScenesView scenes = new(_scenes, static (_, _) => null);
        FadeView view = new(scenes);
        List<SceneFade> fades = [];
        Play("a");
        Run(4);
        Assert.AreEqual(1, view.Follow(_world.View, _hero, 0.1f).Strength);
        switch (how)
        {
            case "skip":
                Assert.IsTrue(scenes.TrySkip(_world, _hero, out _));
                break;
            case "break":
                _world.Request(_scenes.Stop, new StopScene(_world.Entity, new("a")));
                break;
            case "stronger":
                Play("c");
                break;
        }
        RunUntil(() =>
        {
            _scenes.FindFades(_world.View, _hero, fades);
            return fades.Count == 0;
        });

        Assert.AreEqual(1, view.Follow(_world.View, _hero, 0.05f).Strength);
        Assert.AreEqual(0.5f, view.Follow(_world.View, _hero, 0.25f).Strength, 1e-3f);
        Assert.AreEqual(0, view.Follow(_world.View, _hero, 0.21f).Strength);
    }

    // The second scene is black from its start, or goes on from the black of the first.
    [TestMethod]
    [DataRow("""{ "fade": { "to": "black", "seconds": 0 } }, { "wait": 1 }, { "fade": { "to": "picture", "seconds": 1 } }""", 10)]
    [DataRow("""{ "fade": { "to": "picture", "seconds": 1 } }""", 0)]
    public void NoPictureFlashesBetweenTwoScenesThatMeetInBlack(string steps, int black)
    {
        Start($$"""
            { "id": "a", "roles": { "activator": {} }, "takesCamera": "activator", "steps": [{ "fade": { "to": "black", "seconds": 0.3 } }], "afterwards": [{ "command": "play", "scene": "b" }] },
            { "id": "b", "roles": { "activator": {} }, "takesCamera": "activator", "waits": 1, "steps": [{{steps}}] }
            """);
        FadeView view = new(new ScenesView(_scenes, static (_, _) => null));
        Play("a");
        List<float> strengths = [];
        // Several pictures for each step.
        for (int step = 0; step < 30; step++)
        {
            Run(1);
            for (int picture = 1; picture <= 4; picture++)
            {
                strengths.Add(view.Follow(_world.View, _hero, 0.025f, picture / 4f).Strength);
            }
        }

        AssertTold("a Finished", "b Finished");
        float[] after = [.. strengths.SkipWhile(strength => strength < strengths.Max())];
        Assert.AreSequenceEqual(after.OrderDescending(), after);
        Assert.IsGreaterThanOrEqualTo((black + 1) * 4, after.Count(static strength => strength >= 0.9f));
        // The last step of the world is not seen before the scene ends.
        Assert.IsTrue(after.Zip(after.Skip(1)).All(static pair => pair.First - pair.Second < 0.11f), string.Join(' ', after));
    }

    // A step of the scene gives the view back, and the game chooses another usual light.
    [TestMethod]
    public void LightGoesBackWithTheCameraAndOverToAnotherUsualOne()
    {
        Start("""
            { "id": "a", "roles": { "activator": {} }, "takesCamera": "activator", "steps": [{ "light": { "to": "dusk", "seconds": 0 } }, { "wait": 0.5 }, { "cameraReturns": { "seconds": 1 } }, { "wait": 5 }] }
            """);
        LightView view = new(new ScenesView(_scenes, static (_, _) => null)) { UsualSeconds = 1 };
        view.Attach(_world);
        Play("a");
        List<float> strengths = [];
        for (int step = 0; step < 20; step++)
        {
            strengths.Add(Step(null));
        }
        float[] back = [.. strengths.SkipWhile(static strength => strength > 0.5f).SkipWhile(static strength => strength == 0.5f)];
        Assert.AreEqual(0.55f, back[0], 1e-3f);
        Assert.AreEqual(0.95f, back[8], 1e-3f);
        Assert.AreEqual(1, back[9]);

        DefinitionId cave = new("dusk");
        Assert.AreEqual(0.95f, Step(cave), 1e-3f);
        Assert.AreEqual(0.9f, Step(cave), 1e-3f);
        for (int step = 0; step < 8; step++)
        {
            Step(cave);
        }
        Assert.AreEqual(0.5f, Step(cave));

        float Step(DefinitionId? usual)
        {
            _world.Step();
            _world.Events.Deliver();
            return view.Follow(_world.View, _hero, Own, usual, 0.1f).SunStrength;
        }
    }

    private const string Outside = """
        , { "id": "morning", "sun": { "from": [1, 0, 0], "strength": 1 } }, { "id": "evening", "sun": { "from": [-1, 0, 0], "strength": 3 } },
        { "id": "outside", "hours": [{ "at": 4, "light": "morning" }, { "at": 20, "light": "evening" }] }
        """;

    [TestMethod]
    [DataRow(4.0, 1f, 1f, 0f)]
    [DataRow(8.0, 1.5f, 0.7071f, 0.7071f)]
    [DataRow(12.0, 2f, 0f, 1f)]
    [DataRow(22.0, 2.5f, -0.7071f, 0.7071f)]
    [DataRow(0.0, 2f, 0f, 1f)]
    [DataRow(2.0, 1.5f, 0.7071f, 0.7071f)]
    public void ALightByTheHourBlendsAcrossMidnightAndItsSunGoesOverTheSky(double hour, float strength, float east, float up)
    {
        _lights += Outside;
        Start("""{ "id": "a", "roles": { "activator": {} }, "steps": [{ "wait": 1 }] }""");

        LightValues light = new LightView(new ScenesView(_scenes, static (_, _) => null)).Follow(_world.View, _hero, Own, new("outside"), 0.1f, hour: hour);

        Assert.AreEqual(strength, light.SunStrength, 1e-3f);
        Assert.AreEqual(0, Vector3.Distance(new(east, up, 0), light.SunFrom), 1e-3f);
        Assert.AreEqual(Own.AmbientStrength, light.AmbientStrength);
    }

    [TestMethod]
    [DoNotParallelize]
    public void ASceneLiesOverTheLightOfTheHourAndAJumpOfTheHourGoesStraightToTheNewOne()
    {
        _lights += Outside;
        Start("""{ "id": "a", "roles": { "activator": {} }, "takesCamera": "activator", "steps": [{ "light": { "to": "dusk", "seconds": 0 } }, { "wait": 0.5 }] }""");
        LightView view = new(new ScenesView(_scenes, static (_, _) => null)) { UsualSeconds = 1 };
        view.Attach(_world);
        Assert.AreEqual(2, Step(12));
        Play("a");
        double hour = 12;
        List<float> strengths = [];
        for (int step = 0; step < 20; step++)
        {
            strengths.Add(Step(hour += 0.08));
        }
        Assert.Contains(0.5f, strengths);
        Assert.AreEqual(2.2f, strengths[^1], 1e-3f);

        // Past the evening and midnight, where the sun is stronger.
        Assert.AreEqual(2.08f, Step(4), 1e-3f);
        Assert.AreEqual(1.96f, Step(4), 1e-3f);
        for (int step = 0; step < 8; step++)
        {
            Step(4);
        }
        Assert.AreEqual(1, Step(4));
        WorldView world = _world.View;
        Assert.AreEqual(0, Allocations.WhenWarm(() => view.Follow(world, _hero, Own, new("outside"), 0.1f, hour: 5)));

        float Step(double now)
        {
            _world.Step();
            _world.Events.Deliver();
            return view.Follow(_world.View, _hero, Own, new("outside"), 0.1f, hour: now).SunStrength;
        }
    }
}
