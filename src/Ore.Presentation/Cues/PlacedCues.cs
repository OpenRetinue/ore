// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using System.Runtime.InteropServices;
using Ore.Navigation;
using Ore.Simulation;
using Ore.Simulation.Facts;
using Ore.Simulation.State;
using Ore.Simulation.Things;

namespace Ore.Presentation.Cues;

/// <summary>A cue of a place as it is shown.</summary>
/// <param name="Who">The thing that has it, or somebody who carries it.</param>
/// <param name="Cue">The cue.</param>
/// <param name="Placed">What content says of it.</param>
/// <param name="At">Where it is as it begins.</param>
/// <param name="Facing">How it is turned there, in radians.</param>
/// <param name="To">Where it goes to, if it is between two places.</param>
public readonly record struct ShownPlacedCue(EntityId Who, CueDefinition Cue, PlacedCue Placed, Vector3 At, float Facing, Vector3? To);

/// <summary>The host, told what begins, ends and plays at a place.</summary>
public interface IPlacedCueListener
{
    /// <summary>Called when something that lasts begins. It goes on until <see cref="Ended"/>, also if what the host plays for it is over before.</summary>
    void Began(in ShownPlacedCue shown);

    /// <summary>Called when it ends.</summary>
    /// <param name="shown">As it began.</param>
    /// <param name="atOnce">Whether it leaves at once, since it is too far away or gone, and not as its channels say.</param>
    void Ended(in ShownPlacedCue shown, bool atOnce);

    /// <summary>Called for something that plays once.</summary>
    void Played(in ShownPlacedCue shown);
}

/// <summary>Decides which <see cref="PlacedCue"/> of a world is shown: those that are on and near the middle of the picture. What lasts goes on a little farther off, so that nothing
/// begins and ends by turns at the edge. What plays again waits by the time of the world, but by random numbers of its own, so the world is the same with and without it.</summary>
public sealed class PlacedCues
{
    /// <summary>How much farther than <see cref="PlacedCue.Within"/> something goes on, in metres.</summary>
    public const float KeptMetres = 3;

    private const int LooksPerSecond = 5;

    private readonly Dictionary<string, IReadOnlyList<CueDefinition>> _cues = new(StringComparer.Ordinal);
    private readonly Dictionary<EntityId, State> _known = [];
    private readonly List<EntityId> _found = [];
    private readonly List<EntityId> _gone = [];
    private readonly IPlacedCueListener _listener;
    private readonly Func<WorldView, Vector3?> _findMiddle;
    private readonly Random _random;
    private long _nextLook;

    // A cue is in Shown while it lasts.
    private sealed class State(PlacedCue placed, EntityId who)
    {
        public PlacedCue Placed { get; } = placed;

        public EntityId Who { get; } = who;

        public List<ShownPlacedCue> Shown { get; } = [];

        public bool IsNear { get; set; }

        public long PlaysAt { get; set; }

        public float Count { get; set; }
    }

    /// <param name="cues">The cues of the game.</param>
    /// <param name="listener">Shows them.</param>
    /// <param name="findMiddle">Where whoever looks and listens is, such as the place of the hero, or null for nowhere.</param>
    /// <param name="random">Draws the waits.</param>
    public PlacedCues(Cues cues, IPlacedCueListener listener, Func<WorldView, Vector3?> findMiddle, Random? random = null)
    {
        ArgumentNullException.ThrowIfNull(cues);
        ArgumentNullException.ThrowIfNull(listener);
        ArgumentNullException.ThrowIfNull(findMiddle);
        (_listener, _findMiddle, _random) = (listener, findMiddle, random ?? new Random());
        foreach (string name in cues.LastingNames.Where(static name => name.StartsWith(PlacedCue.Prefix, StringComparison.Ordinal)))
        {
            cues.TryFindLasting(name, out IReadOnlyList<CueDefinition> found);
            _cues.Add(name[PlacedCue.Prefix.Length..], found);
        }
    }

    /// <summary>Compares what is shown with the world after a step. It looks five times a second.</summary>
    /// <param name="view">The world after the step.</param>
    /// <param name="isSeen">Whether the picture shows this step. If not, such as while it runs through a scene, nothing begins or plays, and what would have played once is not seen later.</param>
    public void Update(WorldView view, bool isSeen = true)
    {
        ArgumentNullException.ThrowIfNull(view);
        if (_cues.Count == 0 || view.Tick < _nextLook)
        {
            return;
        }
        _nextLook = view.Tick + Math.Max(1, view.TicksPerSecond / LooksPerSecond);
        Vector3? middle = _findMiddle(view);
        view.FindRules<PlacedCue>(_found);
        foreach (EntityId rule in _found)
        {
            ref State? state = ref CollectionsMarshal.GetValueRefOrAddDefault(_known, rule, out bool isKnown);
            if (!isKnown)
            {
                state = new State((PlacedCue)view.GetParameters(rule), view.GetOwner(rule));
                state.Count = CountOf(view, state);
            }
            Look(view, rule, state!, middle, isSeen);
        }
        _gone.Clear();
        foreach ((EntityId rule, State state) in _known)
        {
            if (!view.Exists(rule))
            {
                End(state, atOnce: !view.Exists(state.Who));
                _gone.Add(rule);
            }
        }
        foreach (EntityId rule in _gone)
        {
            _known.Remove(rule);
        }
    }

    /// <summary>Ends all at once, such as when another world is shown. The next <see cref="Update"/> looks anew.</summary>
    public void Reset()
    {
        foreach (State state in _known.Values)
        {
            End(state, atOnce: true);
        }
        _known.Clear();
        _nextLook = 0;
    }

    private void Look(WorldView view, EntityId rule, State state, Vector3? middle, bool isSeen)
    {
        PlacedCue placed = state.Placed;
        float count = CountOf(view, state);
        bool hasRisen = count > state.Count;
        state.Count = count;
        float reach = placed.Within + (state.IsNear ? KeptMetres : 0);
        Vector3? at = FindPlace(view, state.Who);
        bool isInReach = !view.IsAway(state.Who) && middle is { } from && at is { } there && Vector2.Distance(new(from.X, from.Z), new(there.X, there.Z)) <= reach;
        if (!isInReach || !view.IsAwake(rule) || view.IsHidden(state.Who))
        {
            End(state, atOnce: !isInReach);
            state.IsNear = false;
            return;
        }
        if (!isSeen || !_cues.TryGetValue(placed.What, out IReadOnlyList<CueDefinition>? cues))
        {
            return;
        }
        if (placed.Again is { } again)
        {
            if (state.IsNear && view.Tick >= state.PlaysAt)
            {
                Show(view, state, cues, at!.Value);
            }
            if (!state.IsNear || view.Tick >= state.PlaysAt)
            {
                state.PlaysAt = view.Tick + (long)((again.Least + (_random.NextSingle() * (again.Most - again.Least))) * view.TicksPerSecond);
            }
        }
        else if (placed.Each is null ? state.Shown.Count == 0 : hasRisen)
        {
            Show(view, state, cues, at!.Value);
        }
        state.IsNear = true;
    }

    private void Show(WorldView view, State state, IReadOnlyList<CueDefinition> cues, Vector3 at)
    {
        PlacedCue placed = state.Placed;
        Vector3? to = placed.To is not { } end ? null : end.Point ?? (view.TryFind(end.Thing!.Value, out EntityId thing) ? FindPlace(view, thing) : null);
        if (placed.To is not null && to is null)
        {
            return;
        }
        for (int index = 0; index < cues.Count; index++)
        {
            ShownPlacedCue shown = new(state.Who, cues[index], placed, at, FacingOf(view, state.Who), to);
            if (placed.Again is null && placed.Each is null)
            {
                state.Shown.Add(shown);
                _listener.Began(shown);
            }
            else
            {
                _listener.Played(shown);
            }
        }
    }

    private void End(State state, bool atOnce)
    {
        foreach (ShownPlacedCue shown in state.Shown)
        {
            _listener.Ended(shown, atOnce);
        }
        state.Shown.Clear();
    }

    private static float CountOf(WorldView view, State state) =>
        state.Placed.Each is { } each ? view.GetFact(each.Fact, each.Role is null ? default : state.Who) : 0;

    private static float FacingOf(WorldView view, EntityId who) =>
        view.IsVolume(who) ? view.GetVolume(who).Shape.Facing : view.TryGetPlace(who, out _) || view.TryGetGround(who, out _) ? view.GetFacing(who) : 0;

    // What somebody holds has none, so it shows nothing.
    private static Vector3? FindPlace(WorldView view, EntityId who) =>
        view.TryGetPlace(who, out NavigationPlace place) || view.TryGetGround(who, out place) ? place.Position
            : view.IsVolume(who) ? view.GetVolume(who).Position
            : null;
}
