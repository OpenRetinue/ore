// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

#nullable enable

using System;
using System.Collections.Generic;
using Godot;
using Ore.Presentation.Scenes;
using Ore.Simulation;

namespace Ore.Godot;

/// <summary>Turns the buses of whole kinds of sounds down as scenes say. It has an amplifier of its own at the end of the effects of each such bus while it is in the tree, and leaves the volume
/// of the bus to the game.</summary>
/// <remarks>Add it after the buses are there. A game that loads another layout of buses has to take it out of the tree and add it again.</remarks>
public sealed partial class SceneAudioLevels : Node
{
    private readonly WorldHost _host;
    private readonly ScenesView _scenes;
    private readonly AudioLevelsView _view;
    private readonly Func<string, StringName?> _findBus;
    private readonly List<Amplifier> _amplifiers = [];
    private FrameFraction _fraction;

    /// <param name="host">Which shows the world.</param>
    /// <param name="scenes">The scenes of the game.</param>
    /// <param name="findBus">Gives the bus over which a kind of sounds goes, or null if the game has no such kind. It is asked when the node enters the tree. Of several kinds with one bus the
    /// lowest level counts.</param>
    public SceneAudioLevels(WorldHost host, ScenesView scenes, Func<string, StringName?> findBus)
    {
        ArgumentNullException.ThrowIfNull(host);
        ArgumentNullException.ThrowIfNull(scenes);
        ArgumentNullException.ThrowIfNull(findBus);
        (_host, _scenes, _view, _findBus) = (host, scenes, new AudioLevelsView(scenes), findBus);
    }

    public override void _EnterTree()
    {
        _host.WorldShown += Clear;
        foreach (string kind in _scenes.KindsWithLevel)
        {
            if (_findBus(kind) is not { } bus || AudioServer.GetBusIndex(bus) is not (>= 0 and int index))
            {
                GD.PushWarning($"The game has no bus for the sounds of the kind '{kind}', which a scene turns down.");
                continue;
            }
            Amplifier? amplifier = _amplifiers.Find(one => one.Bus == bus);
            if (amplifier is null)
            {
                amplifier = new(bus, new AudioEffectAmplify());
                AudioServer.AddBusEffect(index, amplifier.Effect);
                _amplifiers.Add(amplifier);
            }
            amplifier.Kinds.Add(kind);
        }
    }

    public override void _ExitTree()
    {
        _host.WorldShown -= Clear;
        _view.Clear();
        foreach (Amplifier amplifier in _amplifiers)
        {
            Remove(amplifier.Effect);
            amplifier.Effect.Dispose();
        }
        _amplifiers.Clear();
    }

    public override void _Process(double delta)
    {
        if (_amplifiers.Count == 0 || _host.World is not { } world)
        {
            return;
        }
        _view.Follow(world.View, (float)delta, _fraction.Follow(world.View));
        foreach (Amplifier amplifier in _amplifiers)
        {
            float level = 1;
            foreach (string kind in amplifier.Kinds)
            {
                level = Math.Min(level, _view.GetLevel(kind));
            }
            if (level != amplifier.Level)
            {
                amplifier.Level = level;
                amplifier.Effect.VolumeDb = Mathf.LinearToDb(level);
            }
        }
    }

    // The game may have moved the bus or the effects on it meanwhile.
    private static void Remove(AudioEffect effect)
    {
        for (int bus = 0; bus < AudioServer.BusCount; bus++)
        {
            for (int index = AudioServer.GetBusEffectCount(bus) - 1; index >= 0; index--)
            {
                if (AudioServer.GetBusEffect(bus, index) == effect)
                {
                    AudioServer.RemoveBusEffect(bus, index);
                }
            }
        }
    }

    private void Clear(World world) => _view.Clear();

    private sealed class Amplifier(StringName bus, AudioEffectAmplify effect)
    {
        public StringName Bus { get; } = bus;

        public AudioEffectAmplify Effect { get; } = effect;

        public List<string> Kinds { get; } = [];

        public float Level { get; set; } = 1;
    }
}
