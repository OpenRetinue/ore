// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

#nullable enable

using System;
using System.Collections.Generic;
using Godot;
using Ore.Presentation.Bodies;
using Ore.Presentation.Scenes;
using Ore.Simulation;

namespace Ore.Godot;

/// <summary>Plays the sounds to which scenes give a name: from nowhere, at a place, or at a bone or a prop with which each goes along. A sound that lasts is at the right place of its file after a
/// load or a fast-forward, during which none is heard.</summary>
public sealed partial class SceneSounds : Node3D
{
    // After the props, which a sound can go along with.
    private const int Priority = SceneProps.Priority + 1;

    // One that begins no later than this is played from its beginning, so that its first moment is not cut off.
    private const float LateSeconds = 0.1f;

    private readonly WorldHost _host;
    private readonly ScenesView _scenes;
    private readonly SoundsView _view;
    private readonly Func<string, SceneSound?> _findSound;
    private readonly List<HeardSound> _heard = [];
    private readonly List<Voice> _voices = [];
    private readonly HashSet<string> _missing = [];
    private FrameFraction _fraction;
    private bool _hasSounds;

    /// <param name="host">Which shows the world.</param>
    /// <param name="scenes">The scenes of the game.</param>
    /// <param name="models">The models of the bodies, which know where a bone is drawn, and with <see cref="BodyModels.Props"/> where a prop is.</param>
    /// <param name="findSound">Gives what is played for a name, or null for nothing. It is asked each time a sound begins, so it can draw one of several files.</param>
    public SceneSounds(WorldHost host, ScenesView scenes, BodyModels models, Func<string, SceneSound?> findSound)
        : this(host, scenes, models is null ? throw new ArgumentNullException(nameof(models)) : target => models.FindPoint(target), findSound)
    {
    }

    /// <param name="host">Which shows the world.</param>
    /// <param name="scenes">The scenes of the game.</param>
    /// <param name="findPoint">Finds where a target is drawn, in world space, or gives null if it is not to be seen. For bodies that <see cref="BodyModels"/> draws, and for props,
    /// <see cref="BodyModels.FindPoint"/> does it.</param>
    /// <param name="findSound">Gives what is played for a name, or null for nothing. It is asked each time a sound begins, so it can draw one of several files.</param>
    public SceneSounds(WorldHost host, ScenesView scenes, Func<BodyTarget, System.Numerics.Vector3?> findPoint, Func<string, SceneSound?> findSound)
    {
        ArgumentNullException.ThrowIfNull(host);
        ArgumentNullException.ThrowIfNull(scenes);
        ArgumentNullException.ThrowIfNull(findPoint);
        ArgumentNullException.ThrowIfNull(findSound);
        (_host, _scenes, _view, _findSound) = (host, scenes, new SoundsView(scenes, findPoint), findSound);
        ProcessPriority = Priority;
    }

    public override void _EnterTree()
    {
        _host.WorldShown += Clear;
        _host.Stepped += SilenceWhileFast;
    }

    public override void _ExitTree()
    {
        _host.WorldShown -= Clear;
        _host.Stepped -= SilenceWhileFast;
        Silence();
    }

    public override void _Ready()
    {
        _hasSounds = _scenes.SoundNames.Count > 0;
        foreach (bool hasPlace in (ReadOnlySpan<bool>)[true, false])
        {
            for (int left = _scenes.CountMostSounds(hasPlace); left > 0; left--)
            {
                MakeVoice(hasPlace);
            }
        }
    }

    public override void _Process(double delta)
    {
        if (!_hasSounds || _host.World is not { } world)
        {
            return;
        }
        if (_host.IsFastForwarding)
        {
            return;
        }
        _view.Follow(world.View, _heard, (float)delta, _fraction.Follow(world.View));
        foreach (Voice voice in _voices)
        {
            voice.IsHeard = false;
        }
        foreach (HeardSound sound in _heard)
        {
            Voice voice = FindVoice(sound) ?? Begin(sound);
            voice.IsHeard = true;
            voice.Follow(sound);
        }
        foreach (Voice voice in _voices)
        {
            if (!voice.IsHeard)
            {
                voice.End();
            }
        }
    }

    private Voice? FindVoice(in HeardSound sound)
    {
        foreach (Voice voice in _voices)
        {
            if (voice.Sound is { } played && played.IsSameAs(sound))
            {
                return voice;
            }
        }
        return null;
    }

    private Voice Begin(in HeardSound sound)
    {
        Voice? free = null;
        foreach (Voice voice in _voices)
        {
            if (voice.Sound is null && voice.HasPlace == sound.Position is not null)
            {
                free = voice;
                break;
            }
        }
        free ??= MakeVoice(sound.Position is not null);
        // Before the game is asked, so that one that throws is asked once.
        free.Sound = sound;
        if (_findSound(sound.Sound) is { } what)
        {
            free.Begin(what, sound);
        }
        else if (_missing.Add(sound.Sound))
        {
            GD.PushWarning($"The game has no sound '{sound.Sound}', which a scene plays.");
        }
        return free;
    }

    private Voice MakeVoice(bool hasPlace)
    {
        // It is placed in each picture here.
        Node player = hasPlace ? new AudioStreamPlayer3D { PhysicsInterpolationMode = PhysicsInterpolationModeEnum.Off, TopLevel = true } : new AudioStreamPlayer();
        AddChild(player);
        Voice voice = new(player);
        _voices.Add(voice);
        return voice;
    }

    private void Clear(World world) => Silence();

    // Also one that begins and ends between two pictures.
    private void SilenceWhileFast(World world)
    {
        if (_host.IsFastForwarding)
        {
            Silence();
        }
    }

    private void Silence()
    {
        _view.Clear();
        foreach (Voice voice in _voices)
        {
            voice.End();
        }
    }

    // A player, which is used again for other sounds.
    private sealed class Voice(Node player)
    {
        private readonly AudioStreamPlayer3D? _placed = player as AudioStreamPlayer3D;
        private readonly AudioStreamPlayer? _flat = player as AudioStreamPlayer;
        private SceneSound? _what;
        private bool _hasPlayed;

        public bool HasPlace => _placed is not null;

        // Which one it has, also once that has ended by itself, or null while it is free.
        public HeardSound? Sound { get; set; }

        public bool IsHeard { get; set; }

        public void Begin(SceneSound what, in HeardSound sound)
        {
            float place = sound.Seconds > LateSeconds ? sound.Seconds * sound.Pitch * what.Pitch : 0;
            float length = (float)what.Stream.GetLength();
            if (length > 0 && place >= length)
            {
                if (!what.Loops)
                {
                    return;
                }
                place %= length;
            }
            _what = what;
            if (_placed is not null)
            {
                (_placed.Stream, _placed.Bus) = (what.Stream, what.Bus);
                (_placed.AttenuationModel, _placed.UnitSize, _placed.MaxDistance) = (what.AttenuationModel, what.UnitSize, what.MaxDistance);
            }
            else
            {
                (_flat!.Stream, _flat.Bus) = (what.Stream, what.Bus);
            }
            Follow(sound);
            Play(place);
        }

        public void Follow(in HeardSound sound)
        {
            if (_what is null)
            {
                return;
            }
            (float volume, float pitch) = (sound.Volume * _what.Volume, sound.Pitch * _what.Pitch);
            if (_placed is not null)
            {
                (_placed.VolumeLinear, _placed.PitchScale) = (volume, pitch);
                _placed.Position = sound.Position!.Value.ToGodot();
            }
            else
            {
                (_flat!.VolumeLinear, _flat.PitchScale) = (volume, pitch);
            }
            if (_what.Loops && _hasPlayed && !(_placed?.Playing ?? _flat!.Playing))
            {
                Play(0);
            }
        }

        public void End()
        {
            if (Sound is null)
            {
                return;
            }
            (Sound, _what, _hasPlayed) = (null, null, false);
            _placed?.Stop();
            _flat?.Stop();
        }

        private void Play(float from)
        {
            _hasPlayed = true;
            _placed?.Play(from);
            _flat?.Play(from);
        }
    }
}
