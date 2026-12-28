// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.


#nullable enable

using System;
using System.Collections.Generic;
using System.Text.Json;
using Godot;
using Ore.Content;
using Ore.Navigation;
using Ore.Presentation.Cues;
using Ore.Presentation.Debugging;
using Ore.Simulation;
using Ore.Simulation.State;
using Ore.Simulation.Things;

namespace Ore.Godot;

/// <summary>Where a cue is shown: the node of the body if it has one, and the place for what has none.</summary>
/// <param name="Who">Whom it is for.</param>
/// <param name="Node">The node of the body, if it is shown, which is still in the tree for what happens as the body goes.</param>
/// <param name="Place">Where it happened, if that is known.</param>
public readonly record struct CueTarget(EntityId Who, Node3D? Node, System.Numerics.Vector3? Place)
{
    /// <summary>How it is turned at the place, in radians, for a cue of a place.</summary>
    public float Facing { get; init; }

    /// <summary>Where it goes to, for a cue between two places.</summary>
    public System.Numerics.Vector3? To { get; init; }

    /// <summary>The numbers and texts that content gives for a cue of a place, or null.</summary>
    public IReadOnlyDictionary<string, JsonElement>? Values { get; init; }
}

/// <summary>One of the clips, the sounds or the effects of cues. The names are those of the cues, and what is behind one is its own
/// business.</summary>
public interface ICuePart
{
    /// <summary>Shows a moment, which plays once.</summary>
    void Play(in CueTarget target, CueChannel channel);

    /// <summary>Shows what lasts, from now until <see cref="Finish"/> for the same body and cue.</summary>
    void Begin(in CueTarget target, DefinitionId cue, CueChannel channel);

    /// <summary>Ends what <see cref="Begin"/> began, the way that the channel says. The body may be gone.</summary>
    void Finish(EntityId who, DefinitionId cue, CueChannel channel);
}

/// <summary>Plays the cues of a world that a <see cref="WorldHost"/> shows: gives the clip, the sound and the effect of each moment to the part
/// for it, and after each step compares what lasts with what holds for the bodies that are shown and not hidden. Without a part for a channel it is not shown. While the host fast-forwards, it plays no moment, and what lasts
/// is compared again once that is over. What a part, a source or a function of the game throws is written to the log once for whom it was asked, and all else is shown.</summary>
public sealed class CuePlayer : ILastingListener, IPlacedCueListener, IDisposable
{
    private readonly WorldHost _host;
    private readonly Cues _cues;
    private readonly ICuePart? _clips, _sounds, _effects;
    private readonly Func<WorldView, EntityId, DefinitionId> _kindOf;
    private readonly LastingCues _lasting;
    private readonly PlacedCues? _placed;
    private readonly List<EntityId> _shown = [];
    private readonly FaultLog _faults = new(GD.PushError);
    private CueEvents? _events;

    /// <param name="host">Which shows the world. Dispose this before it, or else it is told of every step.</param>
    /// <param name="cues">Chooses.</param>
    /// <param name="sources">Tell what holds for somebody, for the cues that last.</param>
    /// <param name="clips">Shows clips, or null.</param>
    /// <param name="sounds">Plays sounds, or null.</param>
    /// <param name="effects">Shows effects, or null.</param>
    /// <param name="kindOf">What somebody is, for cues that choose by whom it happens to, and which shot it is, for those that choose by what has bounced. Without it none does.</param>
    /// <param name="findMiddle">Around which place the cues of places are shown, such as that of the hero, or null for nowhere. Without it none is.</param>
    public CuePlayer(
        WorldHost host,
        Cues cues,
        IReadOnlyList<ICueSource> sources,
        ICuePart? clips = null,
        ICuePart? sounds = null,
        ICuePart? effects = null,
        Func<WorldView, EntityId, DefinitionId>? kindOf = null,
        Func<WorldView, System.Numerics.Vector3?>? findMiddle = null)
    {
        ArgumentNullException.ThrowIfNull(host);
        ArgumentNullException.ThrowIfNull(cues);
        (_host, _cues, _clips, _sounds, _effects) = (host, cues, clips, sounds, effects);
        _kindOf = kindOf ?? ((_, _) => default);
        _lasting = new LastingCues(cues, sources, this, _faults);
        _placed = findMiddle is null ? null : new PlacedCues(cues, this, findMiddle);
        host.Stepped += Compare;
        host.WorldShown += Follow;
        host.BodyAppeared += BeginAnew;
        if (host.World is { } shown)
        {
            Follow(shown);
        }
    }

    /// <summary>Told when it listens to a world, which it does each time the host shows one, with the events to which a game adds what it
    /// describes by <see cref="CueEvents.Listen"/>. They stop when the next world is shown.</summary>
    public event Action<World, CueEvents>? Attached;

    /// <summary>The events of the world that is shown, if there is one.</summary>
    public CueEvents? Events => _events;

    /// <summary>Plays a moment, for whoever listens to the events of a game of its own through <see cref="CueEvents.Listen"/>.</summary>
    public void Play(CueMoment moment, CueChoice choice)
    {
        if (_host.IsFastForwarding)
        {
            return;
        }
        CueTarget target = new(moment.Who, _host.TryGetNode(moment.Who, out Node3D? node) ? node : null, moment.Place);
        Play(_clips, target, choice.Clip);
        Play(_sounds, target, choice.Sound);
        Play(_effects, target, choice.Effect);
    }

    public void Dispose()
    {
        _host.Stepped -= Compare;
        _host.WorldShown -= Follow;
        _host.BodyAppeared -= BeginAnew;
        _events?.Dispose();
        _lasting.Reset();
        _placed?.Reset();
    }

    void IPlacedCueListener.Began(in ShownPlacedCue shown)
    {
        CueTarget target = TargetOf(shown);
        Begin(_clips, target, shown.Cue.Id, shown.Cue.Clip);
        Begin(_sounds, target, shown.Cue.Id, shown.Cue.Sound);
        Begin(_effects, target, shown.Cue.Id, shown.Cue.Effect);
    }

    void IPlacedCueListener.Ended(in ShownPlacedCue shown, bool atOnce)
    {
        Finish(_clips, shown.Who, shown.Cue.Id, As(shown.Cue.Clip));
        Finish(_sounds, shown.Who, shown.Cue.Id, As(shown.Cue.Sound));
        Finish(_effects, shown.Who, shown.Cue.Id, As(shown.Cue.Effect));

        CueChannel? As(CueChannel? channel) => atOnce && channel is not null ? channel with { Ends = CueEnd.AtOnce } : channel;
    }

    void IPlacedCueListener.Played(in ShownPlacedCue shown)
    {
        CueTarget target = TargetOf(shown);
        Play(_clips, target, shown.Cue.Clip);
        Play(_sounds, target, shown.Cue.Sound);
        Play(_effects, target, shown.Cue.Effect);
    }

    private CueTarget TargetOf(in ShownPlacedCue shown) => new(shown.Who, _host.TryGetNode(shown.Who, out Node3D? node) ? node : null, shown.At)
    {
        Facing = shown.Facing,
        To = shown.To,
        Values = shown.Placed.Values,
    };

    void ILastingListener.Began(EntityId who, CueDefinition cue)
    {
        CueTarget target = new(who, _host.TryGetNode(who, out Node3D? node) ? node : null, null);
        Begin(_clips, target, cue.Id, cue.Clip);
        Begin(_sounds, target, cue.Id, cue.Sound);
        Begin(_effects, target, cue.Id, cue.Effect);
    }

    void ILastingListener.Ended(EntityId who, CueDefinition cue)
    {
        Finish(_clips, who, cue.Id, cue.Clip);
        Finish(_sounds, who, cue.Id, cue.Sound);
        Finish(_effects, who, cue.Id, cue.Effect);
    }

    private void Play(ICuePart? part, in CueTarget target, CueChannel? channel)
    {
        if (part is not null && channel is { IsSilence: false })
        {
            try
            {
                part.Play(target, channel);
            }
            catch (Exception error)
            {
                _faults.Write(target.Who, part, error);
            }
        }
    }

    private void Begin(ICuePart? part, in CueTarget target, DefinitionId cue, CueChannel? channel)
    {
        if (part is not null && channel is { IsSilence: false })
        {
            try
            {
                part.Begin(target, cue, channel);
            }
            catch (Exception error)
            {
                _faults.Write(target.Who, part, error);
            }
        }
    }

    private void Finish(ICuePart? part, EntityId who, DefinitionId cue, CueChannel? channel)
    {
        if (part is not null && channel is { IsSilence: false })
        {
            try
            {
                part.Finish(who, cue, channel);
            }
            catch (Exception error)
            {
                _faults.Write(who, part, error);
            }
        }
    }

    private System.Numerics.Vector3? Where(EntityId who) =>
        _host.TryGetNode(who, out Node3D? node) ? node.GlobalPosition.ToNumerics()
            : _host.World is { } world && world.View.TryGetPlace(who, out NavigationPlace place) ? place.Position
            : null;

    // What lasted in the world before ends, and what was listened to is left.
    private void Follow(World world)
    {
        _lasting.Reset();
        _placed?.Reset();
        _events?.Dispose();
        _faults.Clear();
        _events = new CueEvents(_cues, Where, KindOf, Play);
        _events.Attach(world);
        Attached?.Invoke(world, _events);
    }

    private DefinitionId KindOf(WorldView view, EntityId who)
    {
        try
        {
            return _kindOf(view, who);
        }
        catch (Exception error)
        {
            _faults.Write(who, _kindOf, error);
            return default;
        }
    }

    // A node that is new shows nothing yet, also of somebody who was away while nothing was compared.
    private void BeginAnew(EntityId who, Node3D node) => _lasting.End(who);

    private void Compare(World world)
    {
        try
        {
            _placed?.Update(world.View, isSeen: !_host.IsFastForwarding);
        }
        catch (Exception error)
        {
            _faults.Write(default, _placed!, error);
        }
        if (_host.IsFastForwarding)
        {
            return;
        }
        _shown.Clear();
        _host.FindShown(_shown);
        for (int index = _shown.Count - 1; index >= 0; index--)
        {
            if (world.View.IsHidden(_shown[index]))
            {
                _shown.RemoveAt(index);
            }
        }
        _lasting.Update(world.View, _shown);
    }
}
