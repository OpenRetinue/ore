// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.


#nullable enable

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using Godot;
using Ore.Content;
using Ore.Presentation.Bodies;

namespace Ore.Godot;

/// <summary>The clips of a body in one of its stances. What the stance lacks is taken from the others.</summary>
internal sealed class BodyClips
{
    private readonly BodyDefinition _body;
    private readonly BodyStance _stance;
    private readonly Func<string, Animation?> _findClip;
    private readonly BodyTree _tree;
    private readonly Dictionary<string, Kind> _kinds = [];
    private readonly Dictionary<string, BodyClip> _reactions = new(StringComparer.Ordinal);

    private BodyClips(BodyDefinition body, BodyStance stance, Gait gait, ImmutableArray<(ClipSpeed, float)> going, (ClipSpeed Clip, float Seconds)?[] ways, Func<string, Animation?> findClip, BodyTree tree, AnimationLibrary library)
    {
        (_body, _stance, Gait, Going, _findClip, _tree) = (body, stance, gait, going, findClip, tree);
        Ways = ways;
        GaitWays = new GaitWays(ClipOf(GaitSide.Back), ClipOf(GaitSide.Left), ClipOf(GaitSide.Right));
        foreach ((string kind, ActionSet set) in body.FindActions(stance))
        {
            AddKind(kind, set, library);
        }
        Dead = Add(FindInStances(other => other.Dead), library);
        GetUp = Add(FindInStances(other => other.GetUp), library);
        Thrown = Add(FindInStances(other => other.Thrown), library);
        Aloft = Add(FindInStances(other => other.Aloft), library, isLoop: true);
        JumpParts = body.FindClip(stance, static other => other.Jump);
        Jump = Add(JumpParts?.Clip, library);
        if (Jump is not null && JumpParts?.FindFault(Jump.Length) is { } fault)
        {
            BodyModel.Warn(FormattableString.Invariant($"The body '{body.Id}': {fault} It lasts {Jump.Length:0.###} s."));
        }
        Land = Add(FindInStances(other => other.Land), library);
        foreach ((string cue, string clip) in body.Combine(stance, other => other.Reactions))
        {
            if (Add(clip, library) is { } reaction)
            {
                _reactions[cue] = reaction;
            }
        }

        GaitClip? ClipOf(GaitSide side) => ways[(int)side] is { } way ? new GaitClip(way.Clip.Speed, way.Seconds) : null;
    }

    public Gait Gait { get; }

    /// <summary>The clips of <see cref="Gait"/> in its order, with their lengths.</summary>
    public ImmutableArray<(ClipSpeed Clip, float Seconds)> Going { get; }

    /// <summary>The clips of walking elsewhere than the body faces with their lengths, by the <see cref="GaitSide"/>, none for forward.</summary>
    public (ClipSpeed Clip, float Seconds)?[] Ways { get; }

    /// <summary>Chooses of <see cref="Ways"/>.</summary>
    public GaitWays GaitWays { get; }

    public BodyClip? Dead { get; }

    public BodyClip? GetUp { get; }

    public BodyClip? Thrown { get; }

    public BodyClip? Aloft { get; }

    public BodyClip? Jump { get; }

    /// <summary>Where in <see cref="Jump"/> the takeoff and the landing are.</summary>
    public JumpClip? JumpParts { get; }

    public BodyClip? Land { get; }

    /// <summary>Finds the clips of a stance and gives them to the tree. Without one for standing or walking, or one that it names for running, it gives null and leaves the tree as it is, with one line in the log.</summary>
    /// <param name="body">The body.</param>
    /// <param name="stanceName">Which of its stances.</param>
    /// <param name="findClip">Gives a clip by its name, or null if there is none.</param>
    /// <param name="tree">The tree of its model.</param>
    public static BodyClips? TryMake(BodyDefinition body, string stanceName, Func<string, Animation?> findClip, BodyTree tree)
    {
        BodyStance stance = body.Stances[stanceName];
        Animation? idle = findClip(stance.Idle);
        Animation? walk = findClip(stance.Walk.Clip);
        Animation? run = stance.Run is { } faster ? findClip(faster.Clip) : null;
        if (idle is null || walk is null || (run is null && stance.Run is not null))
        {
            BodyModel.Warn($"The body '{body.Id}' has no clip for standing, walking or running in the stance '{stanceName}', and stays as it is.");
            return null;
        }
        Animation? sprint = run is not null && stance.Sprint is { } fastest ? findClip(fastest.Clip) : null;
        ImmutableArray<GaitClip> gaits = [new(stance.Walk.Speed, (float)walk.Length)];
        using AnimationLibrary library = new();
        library.AddAnimation(stance.Idle, idle);
        library.AddAnimation(stance.Walk.Clip, walk);
        if (run is not null)
        {
            gaits = gaits.Add(new(stance.Run!.Speed, (float)run.Length));
            library.AddAnimation(stance.Run.Clip, run);
        }
        if (sprint is not null)
        {
            gaits = gaits.Add(new(stance.Sprint!.Speed, (float)sprint.Length));
            library.AddAnimation(stance.Sprint.Clip, sprint);
        }
        ImmutableArray<(ClipSpeed Clip, float Seconds)> going =
        [
            .. new[] { stance.Walk, stance.Run, stance.Sprint }.OfType<ClipSpeed>().Zip(gaits, static (clip, gait) => (clip, gait.Seconds)),
        ];
        (ClipSpeed Clip, float Seconds)?[] ways = [null, AddWay(stance.WalkBack), AddWay(stance.WalkLeft), AddWay(stance.WalkRight)];
        foreach ((ClipSpeed clip, float seconds) in going.Concat(ways.OfType<(ClipSpeed, float)>()))
        {
            if (clip.StepsAt.Count > 0 && clip.StepsAt[^1] > seconds)
            {
                BodyModel.Warn(FormattableString.Invariant($"The body '{body.Id}' has a step at {clip.StepsAt[^1]} s in the clip '{clip.Clip}', which lasts {seconds:0.###} s."));
            }
        }
        BodyClips clips = new(body, stance, new Gait(gaits), going, ways, findClip, tree, library);
        tree.Build(library, stance, sprint is null ? null : stance.Sprint!.Clip, [.. ways.Select(static way => way?.Clip.Clip)]);
        return clips;

        (ClipSpeed, float)? AddWay(ClipSpeed? way)
        {
            if (way is null)
            {
                return null;
            }
            if (findClip(way.Clip) is not { } animation)
            {
                BodyModel.Warn($"The body '{body.Id}' has no clip '{way.Clip}', and goes there as without it.");
                return null;
            }
            if (!library.HasAnimation(way.Clip))
            {
                library.AddAnimation(way.Clip, animation);
            }
            return (way, (float)animation.Length);
        }
    }

    /// <summary>Finds the clip that a cue asks for, or null if no stance has it.</summary>
    public BodyClip? FindReaction(string name) => _reactions.GetValueOrDefault(name);

    /// <summary>Finds a clip that content names, and gives it to the tree, or null if there is no such clip. A name of the reactions comes before a clip that is called so.</summary>
    public BodyClip? Perform(string name) => Take(name, isLoop: false);

    /// <summary>The same as <see cref="Perform"/> for a clip that is repeated.</summary>
    public BodyClip? Last(string name) => Take(name, isLoop: true);

    /// <summary>Finds the clips for what an ability is: the first kind that the body has clips for, by the id of the ability and then its marks, or else the
    /// clips for any ability. The effect of the ability falls on the mark of the clip, and what raises the body comes before.</summary>
    public ActionPlan? MakePlan(in BodyAction action)
    {
        Kind? kind = null;
        foreach (DefinitionId id in action.Kinds ?? [])
        {
            if (_kinds.TryGetValue(id.Value, out kind))
            {
                break;
            }
        }
        if (kind is null && !_kinds.TryGetValue("", out kind))
        {
            return null;
        }
        (BodyClip main, BodyClip? recover) = kind.Mains[(action.Turn ?? kind.Turn++) % kind.Mains.Count];
        ActionPhases phases = new(action, main.Length, main.HitAt, recover?.Length, kind.Enter?.Length, kind.Hold is not null);
        return new ActionPlan(main, recover, phases.IsRaised ? kind.Enter : null, phases.IsRaised ? kind.Hold : null, phases);
    }

    private BodyClip? Take(string wanted, bool isLoop)
    {
        string name = FindReaction(wanted)?.Name ?? wanted;
        if (!_tree.TryGetLength(name, out float length))
        {
            if (_findClip(name) is not { } animation)
            {
                WarnOfMissing(name);
                return null;
            }
            _tree.Add(name, animation);
            length = (float)animation.Length;
        }
        return new BodyClip(name, length, isLoop: isLoop);
    }

    private string? FindInStances(Func<BodyStance, string?> pick) => _body.FindClip(_stance, pick);

    private void AddKind(string key, ActionSet set, AnimationLibrary library)
    {
        Kind kind = new();
        foreach (ActionClip clip in set.Clips)
        {
            if (Add(clip.Clip, library, clip.HitAt) is { } main)
            {
                kind.Mains.Add((main, Add(clip.Recover, library)));
            }
        }
        if (kind.Mains.Count == 0)
        {
            return;
        }
        kind.Enter = Add(set.Enter, library);
        kind.Hold = Add(set.Hold, library, isLoop: true);
        _kinds[key] = kind;
    }

    private BodyClip? Add(string? clip, AnimationLibrary library, float hitAt = 0, bool isLoop = false)
    {
        if (clip is null)
        {
            return null;
        }
        if (!library.HasAnimation(clip))
        {
            if (_findClip(clip) is not { } animation)
            {
                WarnOfMissing(clip);
                return null;
            }
            library.AddAnimation(clip, animation);
        }
        float length = (float)library.GetAnimation(clip).Length;
        return new BodyClip(clip, length, MathF.Min(hitAt, length), isLoop);
    }

    private void WarnOfMissing(string clip) => BodyModel.Warn($"The body '{_body.Id}' has no clip '{clip}', and stays as it is where it would use it.");

    // What a body does with an ability of a kind: the clips of the effect, which it uses in turns, and those that raise the body before it.
    private sealed class Kind
    {
        public List<(BodyClip Main, BodyClip? Recover)> Mains { get; } = [];

        public BodyClip? Enter { get; set; }

        public BodyClip? Hold { get; set; }

        public int Turn { get; set; }
    }
}
