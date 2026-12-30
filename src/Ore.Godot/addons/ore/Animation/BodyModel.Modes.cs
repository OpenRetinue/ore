// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

#nullable enable

using System;
using System.Collections.Generic;
using System.Globalization;
using Ore.Content;
using Ore.Presentation.Bodies;
using Ore.Simulation.Orders;

namespace Ore.Godot;

public sealed partial class BodyModel
{
    // In seconds.
    private const float FadeOfReaction = 0.05f;

    // In seconds. A longer clip of somebody who stands, such as at a chest, does not go on when they walk, or their feet would slide. A shorter one, such as of being struck, comes to its end.
    private const float LongestWhileWalking = 0.5f;

    // In seconds. The speed that is drawn falls that long after a jump, a throw or a walk.
    private const float SecondsToComeToRest = 0.3f;

    // In seconds. A clip that content names is given its seconds there, and may take this much more or less.
    private const float MostOffLength = 0.05f;

    // In seconds. A clip that is further ahead than one frame can take it was begun anew at a later second.
    private const float MostAhead = 0.25f;

    private readonly List<(DefinitionId Cue, string Clip)> _lasting = [];
    private ActionPlan? _plan;
    private BodyClip? _playing;
    private float _modeSeconds;
    // The second of the clip.
    private float _flight;
    private JumpStage _jumpStage;
    private bool _isJump;
    private bool _repeatsAloft;
    private float _lastElapsed;
    private DefinitionId _lastAbility;
    private CurrentClip _performed;
    private float _performedRate;
    private string? _lacking;
    private bool _lacksPlan;

    public BodyMode Mode { get; private set; }

    /// <summary>The name of the clip that is shown instead of moving, or null.</summary>
    public string? Playing => _playing?.Name;

    /// <summary>Plays a clip that a cue names once, such as for being struck. It is left out while the body does something else, and when its
    /// stance has none. A longer one that plays gives way to another.</summary>
    /// <returns>Whether it plays.</returns>
    public bool React(string clip)
    {
        if (Mode is not (BodyMode.Moving or BodyMode.Lasting or BodyMode.Reacting) || !IsBuilt || IsRagdoll)
        {
            return false;
        }
        if (_clips!.FindReaction(clip) is not { } reaction)
        {
            return false;
        }
        if ((IsWalking && IsForStanding(reaction))
            || (Mode == BodyMode.Reacting && (!IsForStanding(_playing!) || _playing!.Name == reaction.Name)))
        {
            return false;
        }
        Play(BodyMode.Reacting, reaction, FadeOfReaction, 0);
        return true;
    }

    /// <summary>Repeats a clip in place of standing for as long as something lasts, such as a talk, until <see cref="Finish"/>. The one that began last is shown. Walking and
    /// whatever else the body does come first. A body that has just come into view shows it at once.</summary>
    /// <param name="cue">What lasts.</param>
    /// <param name="clip">A name of the reactions of the body, or else the name of a clip.</param>
    public void Begin(DefinitionId cue, string clip)
    {
        Finish(cue);
        _lasting.Add((cue, clip));
        Restart();
        if (_isNew)
        {
            ShowWhatLasts();
            Advance();
        }
    }

    /// <summary>What lasted is over.</summary>
    public void Finish(DefinitionId cue)
    {
        bool isShown = _lasting.Count > 0 && _lasting[^1].Cue == cue;
        _lasting.RemoveAll(one => one.Cue == cue);
        if (isShown)
        {
            Restart();
        }
    }

    // The next tick takes the clip that is to be shown now.
    private void Restart()
    {
        if (Mode == BodyMode.Lasting)
        {
            GoBack();
        }
    }

    // Shows a clip instead of moving, from where it should be, fading in for a time that is at most the one that is asked for. What a new body
    // does began before anybody saw it.
    private void Play(BodyMode mode, BodyClip clip, float fade, float at, bool isBlended = false)
    {
        _playing = clip;
        Mode = mode;
        _modeSeconds = 0;
        bool isStance = mode == BodyMode.Lasting || (mode == BodyMode.Performing && _performed.Loops);
        _tree!.Play(clip, _isNew || isBlended || PassBlendOut(fade, isStance) ? 0 : fade, at);
    }

    private void Stand()
    {
        switch (Mode)
        {
            case BodyMode.Lying:
                if (_clips!.GetUp is { } getUp)
                {
                    Play(BodyMode.GettingUp, getUp, FadeOfReaction, 0);
                }
                else
                {
                    GoBack();
                }
                break;
            case BodyMode.Thrown when !_repeatsAloft && _jumpStage == JumpStage.InTheAir && (_isJump ? _clips!.Land : _clips!.GetUp) is { } after:
                Play(_isJump ? BodyMode.Reacting : BodyMode.GettingUp, after, FadeOfReaction, 0);
                break;
            case BodyMode.Thrown when _repeatsAloft || _jumpStage != JumpStage.InTheAir:
                GoBack(BodyTree.LongestFade);
                break;
            case BodyMode.Performing when _performed.BlendOutSeconds is { } seconds:
                BeginBlendOut(seconds);
                GoBack(fade: 0);
                break;
            case BodyMode.Acting:
            case BodyMode.Performing:
            case BodyMode.Thrown:
                GoBack();
                break;
        }
    }

    private void GoBack(float fade = FadeOfReaction)
    {
        Mode = BodyMode.Moving;
        _playing = null;
        _plan = null;
        _tree!.ShowMoving(fade);
    }

    private void Lie(bool isFirst)
    {
        if (Mode == BodyMode.Lying || _clips!.Dead is not { } dead)
        {
            return;
        }
        // Whoever is found dead has fallen already, and does not fall again.
        Play(BodyMode.Lying, dead, isFirst ? 0 : FadeOfReaction, isFirst ? dead.Length : 0);
        if (isFirst)
        {
            Advance();
        }
    }

    private void HoldAloft(BodyClip aloft)
    {
        if (Mode != BodyMode.Thrown || !_repeatsAloft)
        {
            Play(BodyMode.Thrown, aloft, BodyTree.LongestFade, 0);
        }
        _repeatsAloft = true;
    }

    private (float From, float To)? FindJumpPart(JumpStage stage) => _clips is { Jump: { } jump, JumpParts: { } parts } ? parts.FindPart(stage, jump.Length) : null;

    private void Fly(float share, bool isJump, JumpStage stage)
    {
        if (((isJump ? _clips!.Jump : null) ?? _clips!.Thrown) is not { } thrown)
        {
            return;
        }
        (float from, float to) = (isJump ? FindJumpPart(stage) : null) ?? (0, thrown.Length);
        _flight = float.Lerp(from, to, Math.Clamp(share, 0, 1));
        if (Mode != BodyMode.Thrown || _isJump != isJump || _repeatsAloft)
        {
            Play(BodyMode.Thrown, thrown, FadeOfReaction, _flight);
        }
        (_isJump, _repeatsAloft, _jumpStage) = (isJump, false, stage);
        _tree!.Seek(_flight, 0);
    }

    private void Act(BodyAction action)
    {
        bool isNew = (Mode != BodyMode.Acting && !_lacksPlan) || action.Ability != _lastAbility || action.Elapsed < _lastElapsed;
        (_lastAbility, _lastElapsed) = (action.Ability, action.Elapsed);
        if (isNew)
        {
            _plan = _clips!.MakePlan(action);
            _lacksPlan = _plan is null;
        }
        if (_plan is null)
        {
            Stand();
            return;
        }
        (BodyClip clip, float at, float rate) = _plan.At(action.Elapsed);
        if (isNew || clip != _playing)
        {
            Play(BodyMode.Acting, clip, action.WindUp / 3, at);
            if (action.Elapsed > 0)
            {
                Advance();
            }
        }
        _tree!.SetRate(rate);
    }

    // The world says how far the clip has come, and tells when it begins anew.
    private void Perform(in CurrentClip clip)
    {
        if (clip.Name == _lacking)
        {
            Stand();
            return;
        }
        bool isNew = Mode != BodyMode.Performing || clip.Name != _performed.Name || clip.Seconds != _performed.Seconds || clip.Loops != _performed.Loops;
        bool isElsewhere = clip.Elapsed < _performed.Elapsed || clip.Elapsed > _performed.Elapsed + MostAhead || clip.IsOver != _performed.IsOver;
        bool hasOtherRate = clip.Rate != _performed.Rate;
        float? blend = clip.BlendInSeconds ?? (Mode == BodyMode.Performing && clip.Loops ? _performed.BlendOutSeconds : null);
        BodyClip? taken = isNew ? TakeClip(clip) : null;
        if (isNew && taken is null)
        {
            _lacking = clip.Name;
            Stand();
            return;
        }
        _performed = clip;
        if (taken is not null)
        {
            // What loops is how the body stands from now on, and the clip before it blends out into that.
            if (blend is > 0)
            {
                BeginBlendOut(blend.Value);
            }
            else if (blend is not null)
            {
                EndBlendOut();
            }
            Play(BodyMode.Performing, taken, BodyTree.LongestFade, clip.Elapsed * _performedRate, isBlended: blend is not null);
            _tree!.SetRate(RateOfPerformed);
            if (clip.Elapsed > 0)
            {
                Advance();
            }
        }
        else if (isElsewhere)
        {
            _tree!.Seek(clip.Elapsed * _performedRate, RateOfPerformed);
        }
        else if (hasOtherRate)
        {
            _tree!.SetRate(RateOfPerformed);
        }
    }

    private float RateOfPerformed => _performed.IsOver ? 0 : _performedRate * _performed.Rate;

    // A name of the reactions of the body comes before a clip that is called so.
    private BodyClip? TakeClip(in CurrentClip wanted)
    {
        if ((wanted.Loops ? _clips!.Last(wanted.Name) : _clips!.Perform(wanted.Name)) is not { } clip)
        {
            return null;
        }
        if (MathF.Abs(clip.Length - (wanted.Seconds * wanted.Speed)) > MostOffLength)
        {
            Warn(string.Create(CultureInfo.InvariantCulture, $"The clip '{clip.Name}' of the body '{_body.Id}' takes {clip.Length:0.##} seconds, and content gives it {wanted.Seconds * wanted.Speed:0.##}, so it plays faster or slower."));
        }
        _performedRate = clip.Length / wanted.Seconds;
        return clip;
    }

    private static bool IsForStanding(BodyClip clip) => clip.Length > LongestWhileWalking;

    // Short clips that are over go back to moving.
    private void FinishShortClips()
    {
        if (Mode is BodyMode.GettingUp or BodyMode.Reacting && _playing is { } playing
            && (_modeSeconds >= playing.Length || (IsWalking && _modeSeconds > SecondsToComeToRest && IsForStanding(playing))))
        {
            GoBack();
        }
    }

    private void ShowWhatLasts()
    {
        if (_lasting.Count == 0 || !IsBuilt || IsRagdoll)
        {
            return;
        }
        if (Mode == BodyMode.Lasting && IsWalking)
        {
            GoBack();
        }
        else if (Mode == BodyMode.Moving && !IsWalking)
        {
            if (_clips!.Last(_lasting[^1].Clip) is { } clip)
            {
                Play(BodyMode.Lasting, clip, BodyTree.LongestFade, 0);
            }
            else
            {
                _lasting.RemoveAt(_lasting.Count - 1);
            }
        }
    }
}
