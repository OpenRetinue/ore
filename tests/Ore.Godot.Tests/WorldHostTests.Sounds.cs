// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Godot;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Ore.Narrative.Scenes;
using Ore.Presentation.Scenes;
using Ore.Simulation;
using Ore.Simulation.Staging;

namespace Ore.Godot.Tests;

/// <content>The sounds of scenes. Nothing is heard, so these look at the players.</content>
public sealed partial class WorldHostTests
{
    [GodotTestMethod]
    public async Task ASoundOfASceneIsPlayedWhereItIsAndIsAtTheRightPlaceOfItsFileAfterAFastForward()
    {
        LevelScenes scenes = null!;
        World world = MakeScene(
            """
            [{ "id": "duel", "steps": [
               { "audio": { "name": "hum", "sound": "hum", "at": [500, 1, 0], "volume": 0.5, "pitch": 2 } }, { "audio": { "name": "bed", "sound": "drums" } },
               { "audio": { "name": "knock", "sound": "knock" } }, { "audio": { "name": "nothing", "sound": "unknown" } }, { "wait": 60 }] }]
            """,
            static setup => setup.AddStaging(), take: made => scenes = made);
        List<string> asked = [];
        SceneSounds sounds = new(_host, new ScenesView(scenes, static (_, _) => null), static target => target.Point, name =>
        {
            asked.Add(name);
            return name switch
            {
                "hum" => new SceneSound(MakeSilence(1.5f, loops: true)) { Volume = 0.5f, Pitch = 0.5f, Loops = true, MaxDistance = 20, UnitSize = 3, AttenuationModel = AudioStreamPlayer3D.AttenuationModelEnum.Logarithmic },
                "drums" => new SceneSound(MakeSilence(30, loops: false)),
                "knock" => new SceneSound(MakeSilence(0.5f, loops: false)),
                _ => null,
            };
        });
        _host.AddChild(sounds);
        _host.Show(world, _ => new Node3D());
        _tree.Root.AddChild(_host);
        world.Attach(world.Entity, new PlayScene(new("duel")));
        Assert.AreEqual(4, sounds.GetChildCount());

        Engine.PrintErrorMessages = false;
        await WaitForTicksAsync(20);

        AudioStreamPlayer3D hum = sounds.GetChildren().OfType<AudioStreamPlayer3D>().Single();
        Assert.AreEqual((0.25f, 1f, 20f, 3f, AudioStreamPlayer3D.AttenuationModelEnum.Logarithmic), (MathF.Round(hum.VolumeLinear, 4), hum.PitchScale, hum.MaxDistance, hum.UnitSize, hum.AttenuationModel));
        Assert.AreEqual(new Vector3(500, 1, 0), hum.GlobalPosition);
        Assert.IsTrue(hum.Playing);
        Assert.HasCount(2, Flat());
        Assert.IsLessThan(1, Flat().Max(static one => one.GetPlaybackPosition()));

        long until = world.Tick + (10 * StepsPerSecond);
        _host.FastForward(now => now.Tick < until ? FastForwardPace.Fast : FastForwardPace.Stop, TimeSpan.FromHours(1));
        await WaitForTicksAsync(1);
        await _tree.ToSignal(_tree, SceneTree.SignalName.ProcessFrame);
        await WaitForTicksAsync(5);

        Assert.AreEqual(10.4f, Flat().Single().GetPlaybackPosition(), 0.6f);
        Assert.IsTrue(hum.Playing);
        Assert.AreEqual(4, sounds.GetChildCount());
        Assert.AreSequenceEqual(["drums", "drums", "hum", "hum", "knock", "knock", "unknown", "unknown"], asked.Order());

        List<AudioStreamPlayer> Flat() => [.. sounds.GetChildren().OfType<AudioStreamPlayer>().Where(static one => one.Playing)];
    }

    [GodotTestMethod]
    public async Task ALevelOfASceneIsAnEffectBesideTheVolumeOfTheBusAndLeavesNothingBehind()
    {
        LevelScenes scenes = null!;
        World world = MakeScene(
            """[{ "id": "duel", "steps": [{ "audioLevel": { "of": ["music", "songs", "wind"], "volume": 0.5 } }, { "wait": 60 }] }]""",
            static setup => setup.AddStaging(), take: made => scenes = made);
        AudioServer.AddBus(1);
        AudioServer.SetBusName(1, "Tunes");
        AudioServer.SetBusVolumeDb(1, -3);
        using AudioEffectReverb own = new();
        AudioServer.AddBusEffect(1, own);
        try
        {
            Engine.PrintErrorMessages = false;
            SceneAudioLevels levels = new(_host, new ScenesView(scenes, static (_, _) => null), static kind => kind == "wind" ? (StringName?)null : "Tunes");
            _host.AddChild(levels);
            _host.Show(world, _ => new Node3D());
            _tree.Root.AddChild(_host);
            world.Attach(world.Entity, new PlayScene(new("duel")));
            await WaitForTicksAsync(20);

            Assert.AreEqual(2, AudioServer.GetBusEffectCount(1));
            Assert.AreEqual(0.5f, Mathf.DbToLinear(((AudioEffectAmplify)AudioServer.GetBusEffect(1, 1)).VolumeDb), 1e-3f);
            AudioServer.AddBus(1);
            _host.RemoveChild(levels);
            levels.Free();

            Assert.AreEqual((1, -3f), (AudioServer.GetBusEffectCount(2), AudioServer.GetBusVolumeDb(2)));
            Assert.IsInstanceOfType<AudioEffectReverb>(AudioServer.GetBusEffect(2, 0));
        }
        finally
        {
            while (AudioServer.BusCount > 1)
            {
                AudioServer.RemoveBus(1);
            }
        }
    }

    private static AudioStreamWav MakeSilence(float seconds, bool loops)
    {
        int length = (int)(seconds * 8000);
        return new AudioStreamWav
        {
            Format = AudioStreamWav.FormatEnum.Format8Bits,
            MixRate = 8000,
            Data = new byte[length],
            LoopMode = loops ? AudioStreamWav.LoopModeEnum.Forward : AudioStreamWav.LoopModeEnum.Disabled,
            LoopEnd = length,
        };
    }
}
