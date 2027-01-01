// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.


#nullable enable

using System;
using System.Collections.Concurrent;
using System.Linq;
using Godot;
using Ore.Presentation.Bodies;

namespace Ore.Godot;

/// <summary>The animation tree of a model: standing, walking and running blended by the gait, and a few places for the clips that are played instead.</summary>
internal sealed class BodyTree : IDisposable
{
    // In seconds. A fade is never more than a third of the wind-up, or the blow would hardly be raised when it lands.
    public const float LongestFade = 0.12f;

    private const string Idle = "Idle";
    private const string Gait = "Gait";
    private const string Rate = "Rate";
    private const string Mix = "Mix";
    private const string State = "State";
    private const string MovingState = "moving";

    private static readonly StringName GaitPosition = $"parameters/{Gait}/blend_position";
    private static readonly StringName GaitCycle = $"parameters/{Gait}/current_position";
    // By the side of the body to which the clip goes. Forward is the gait itself.
    private static readonly string[] Ways = [.. Enum.GetNames<GaitSide>().Select(static side => $"Way {side}")];
    private static readonly StringName[] WayAmounts = [.. Ways.Select(static way => new StringName($"parameters/{way}/blend_amount"))];

    private static readonly StringName RateScale = $"parameters/{Rate}/scale";
    private static readonly StringName MixAmount = $"parameters/{Mix}/blend_amount";
    private static readonly StringName StateRequest = $"parameters/{State}/transition_request";
    private static readonly StringName ShownInput = $"parameters/{State}/current_index";
    private static readonly StringName FadingInput = $"parameters/{State}/prev_index";

    // The one that is shown, the one that fades out, and the next.
    private static readonly Place[] Places = [.. Enumerable.Range(1, 3).Select(static number => new Place(number))];

    // Each is a native object that is finalized, and the bodies share the names of their clips.
    private static readonly ConcurrentDictionary<string, StringName> ClipNames = new(StringComparer.Ordinal);

    private readonly AnimationPlayer _player = new() { Name = "Clips" };
    private readonly AnimationTree _tree;
    private readonly bool[] _hasWay = new bool[Ways.Length];
    private readonly AnimationNodeAnimation?[] _clips = new AnimationNodeAnimation?[Places.Length];
    private AnimationNodeTransition? _state;
    private int _place;

    /// <param name="model">The model, in the tree of the scene, from which the tracks of the clips begin. It gets the nodes, since a thread that animates it may touch nothing outside it.</param>
    /// <param name="mayHalveItsRate">Whether <see cref="IsAtHalfRate"/> can be set.</param>
    public BodyTree(Node model, bool mayHalveItsRate)
    {
        _tree = mayHalveItsRate ? new HalfRateTree() : new AnimationTree();
        _tree.Name = "Tree";
        model.AddChild(_player);
        using NodePath path = model.GetPath();
        _player.RootNode = path;
        model.AddChild(_tree);
    }

    /// <summary>At which part of its clip the body begins to stand, each time that it does, from 0 to 1.</summary>
    public float StandsFrom { get; init; }

    /// <summary>Whether the clips run.</summary>
    public bool IsActive
    {
        get => _tree.Active;
        set
        {
            _tree.Active = value;
            (_tree as HalfRateTree)?.SetProcess(value);
        }
    }

    /// <summary>How much of a cycle of the gait is over, from 0 to 1.</summary>
    public float Cycle => _tree.Get(GaitCycle).AsSingle();

    /// <summary>Whether the clips move only in every second frame, by the time of both.</summary>
    public bool IsAtHalfRate
    {
        get => _tree is HalfRateTree { IsAtHalfRate: true };
        set
        {
            if (_tree is HalfRateTree tree)
            {
                tree.IsAtHalfRate = value;
            }
        }
    }

    /// <summary>Takes the clips of a stance in place of those before.</summary>
    /// <param name="library">All of its clips by their names.</param>
    /// <param name="stance">Names those of standing, walking and running.</param>
    /// <param name="sprintClip">The clip of the sprint, or null without one.</param>
    /// <param name="ways">The clips of walking elsewhere than the body faces, by the <see cref="GaitSide"/>, or null for each that there is none of.</param>
    public void Build(AnimationLibrary library, BodyStance stance, string? sprintClip, string?[] ways)
    {
        if (_player.HasAnimationLibrary(""))
        {
            _player.RemoveAnimationLibrary("");
        }
        _player.AddAnimationLibrary("", library);
        // The tree hears of new clips at the end of the frame, and until then loses what it is asked for. It takes them at once when it is given the player.
        using NodePath path = _player.GetPath();
        _tree.AnimPlayer = path;
        using AnimationNodeBlendTree root = MakeRoot(stance, sprintClip, ways, (float)library.GetAnimation(stance.Idle).Length);
        _tree.TreeRoot = root;
        // What the tree showed before outlives its nodes.
        ShowMoving(fade: 0);
    }

    /// <summary>Gives back what the scene does not free: the nodes go with the body.</summary>
    public void Dispose()
    {
        _state?.Dispose();
        foreach (AnimationNodeAnimation? clip in _clips)
        {
            clip?.Dispose();
        }
    }

    /// <summary>Blends the clips of the gait, and those with standing.</summary>
    public void SetGait(in GaitPace pace, float walking)
    {
        _tree.Set(GaitPosition, pace.Slower + (pace.Faster > pace.Slower ? pace.Share : 0));
        _tree.Set(RateScale, pace.CyclesPerSecond);
        _tree.Set(MixAmount, walking);
    }

    /// <summary>Whether it has a clip for walking to a side of the body.</summary>
    public bool HasWay(GaitSide side) => _hasWay[(int)side];

    /// <summary>Lays the clip for walking to a side of the body over the gait, from 0 to 1.</summary>
    public void SetWay(GaitSide side, float amount) => _tree.Set(WayAmounts[(int)side], amount);

    /// <summary>Fades to a clip that is played instead of moving, also from the same clip.</summary>
    /// <param name="clip">Which the tree has.</param>
    /// <param name="fade">For how long, in seconds.</param>
    /// <param name="at">Where in the clip it begins, in seconds.</param>
    public void Play(BodyClip clip, float fade, float at)
    {
        int shown = _tree.Get(ShownInput).AsInt32(), fading = _tree.Get(FadingInput).AsInt32();
        do
        {
            _place = (_place + 1) % Places.Length;
        }
        while (Places[_place].Input == shown || Places[_place].Input == fading);
        AnimationNodeAnimation node = _clips[_place]!;
        node.Animation = ClipNames.GetOrAdd(clip.Name, static name => name);
        node.TimelineLength = clip.Length;
        node.LoopMode = clip.IsLoop ? Animation.LoopModeEnum.Linear : Animation.LoopModeEnum.None;
        _state!.XfadeTime = MathF.Min(fade, LongestFade);
        _tree.Set(StateRequest, Places[_place].Name);
        Seek(at, 1);
    }

    /// <summary>Goes back to standing and the gait, in the time of the last fade unless another is given.</summary>
    public void ShowMoving(float? fade = null)
    {
        if (fade is { } seconds)
        {
            _state!.XfadeTime = seconds;
        }
        _tree.Set(StateRequest, MovingState);
    }

    /// <summary>Takes the time of the last fade away.</summary>
    public void CutFade() => _state!.XfadeTime = 0;

    /// <summary>Goes to another place in the clip that was played last.</summary>
    public void Seek(float at, float rate)
    {
        _tree.Set(Places[_place].SeekRequest, at);
        SetRate(rate);
    }

    public void SetRate(float rate) => _tree.Set(Places[_place].ScaleParameter, rate);

    /// <summary>Shows in this frame what was asked for.</summary>
    public void Advance() => _tree.Advance(0);

    /// <summary>Gives the length of a clip that the tree has, in seconds.</summary>
    public bool TryGetLength(string clip, out float length)
    {
        using AnimationLibrary library = _player.GetAnimationLibrary("");
        bool isThere = library.HasAnimation(clip);
        length = isThere ? (float)library.GetAnimation(clip).Length : 0;
        return isThere;
    }

    public void Add(string clip, Animation animation)
    {
        using AnimationLibrary library = _player.GetAnimationLibrary("");
        library.AddAnimation(clip, animation);
    }

    // Walk and run take one second for a cycle each and are always at the same part of it, so that the feet keep time when they are blended. The
    // speed of the cycles is what Gait works out. Standing is blended with all that. Each place for a clip that is played instead is a branch of the state,
    // which seeks to where it should be and is scaled to how fast it should go.
    // The engine holds the nodes, so their wrappers are given back at once. Left to the finalizer, hundreds of them can be freed on its thread while the engine shuts down.
    private AnimationNodeBlendTree MakeRoot(BodyStance stance, string? sprintClip, string?[] ways, float idleSeconds)
    {
        using AnimationNodeBlendSpace1D gait = new() { MinSpace = 0, MaxSpace = sprintClip is null ? 1 : 2, SyncMode = AnimationNodeBlendSpace1D.SyncModeEnum.Independent };
        using (AnimationNodeAnimation walk = ByTimeline(stance.Walk.Clip))
        {
            gait.AddBlendPoint(walk, 0, name: "slower");
        }
        if (stance.Run is { } faster)
        {
            using AnimationNodeAnimation run = ByTimeline(faster.Clip);
            gait.AddBlendPoint(run, 1, name: "faster");
        }
        if (sprintClip is not null)
        {
            using AnimationNodeAnimation sprint = ByTimeline(sprintClip);
            gait.AddBlendPoint(sprint, 2, name: "fastest");
        }
        AnimationNodeBlendTree tree = new();
        Add(Idle, new AnimationNodeAnimation
        {
            Animation = stance.Idle,
            LoopMode = Animation.LoopModeEnum.Linear,
            UseCustomTimeline = true,
            TimelineLength = idleSeconds,
            StretchTimeScale = false,
            StartOffset = StandsFrom * idleSeconds,
        });
        tree.AddNode(Gait, gait);
        Add(Rate, new AnimationNodeTimeScale());
        Add(Mix, new AnimationNodeBlend2());
        string going = Gait;
        for (int side = 1; side < ways.Length; side++)
        {
            _hasWay[side] = ways[side] is not null;
            if (ways[side] is { } way)
            {
                // Those that are not seen go on too, and so all are at the same part of the cycle.
                Add($"{Ways[side]} clip", ByTimeline(way));
                Add(Ways[side], new AnimationNodeBlend2 { Sync = true });
                tree.ConnectNode(Ways[side], 0, going);
                tree.ConnectNode(Ways[side], 1, $"{Ways[side]} clip");
                going = Ways[side];
            }
        }
        tree.ConnectNode(Rate, 0, going);
        tree.ConnectNode(Mix, 0, Idle);
        tree.ConnectNode(Mix, 1, Rate);
        Dispose();
        // The engine has a frame after the end of a fade in which less than nothing is left of it, and would go beyond the new clip by that. A curve gives its ends there.
        using Curve straight = new();
        straight.AddPoint(Vector2.Zero, leftMode: Curve.TangentMode.Linear, rightMode: Curve.TangentMode.Linear);
        straight.AddPoint(Vector2.One, leftMode: Curve.TangentMode.Linear, rightMode: Curve.TangentMode.Linear);
        _state = new AnimationNodeTransition { InputCount = 1 + Places.Length, XfadeTime = LongestFade, XfadeCurve = straight };
        _state.SetInputName(0, MovingState);
        tree.AddNode(State, _state);
        tree.ConnectNode(State, 0, Mix);
        for (int index = 0; index < Places.Length; index++)
        {
            Place place = Places[index];
            // Until one is played, the clip of standing, which is there. Only with a timeline of its own does the node say whether a clip loops.
            AnimationNodeAnimation clip = _clips[index] = new() { Animation = stance.Idle, UseCustomTimeline = true, TimelineLength = idleSeconds, StretchTimeScale = false };
            tree.AddNode(place.Clip, clip);
            Add(place.Seek, new AnimationNodeTimeSeek());
            Add(place.Scale, new AnimationNodeTimeScale());
            tree.ConnectNode(place.Seek, 0, place.Clip);
            tree.ConnectNode(place.Scale, 0, place.Seek);
            tree.ConnectNode(State, place.Input, place.Scale);
            _state.SetInputName(place.Input, place.Name);
        }
        tree.ConnectNode("output", 0, State);
        return tree;

        void Add(StringName name, AnimationNode node)
        {
            tree.AddNode(name, node);
            node.Dispose();
        }

        static AnimationNodeAnimation ByTimeline(string clip) => new()
        {
            Animation = clip,
            UseCustomTimeline = true,
            TimelineLength = 1,
            StretchTimeScale = true,
            LoopMode = Animation.LoopModeEnum.Linear,
        };
    }

    /// <summary>A branch of the state, with the names that the engine is given for it.</summary>
    private sealed class Place(int number)
    {
        /// <summary>Which input of the state it is. The first is moving.</summary>
        public int Input => number;

        public string Name { get; } = $"played{number}";

        public StringName Clip { get; } = $"Clip {number}";

        public StringName Seek { get; } = $"Seek {number}";

        public StringName Scale { get; } = $"Scale {number}";

        public StringName SeekRequest { get; } = $"parameters/Seek {number}/seek_request";

        public StringName ScaleParameter { get; } = $"parameters/Scale {number}/scale";
    }
}
