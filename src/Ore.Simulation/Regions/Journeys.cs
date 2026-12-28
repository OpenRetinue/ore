// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.


using System.Numerics;
using System.Runtime.CompilerServices;
using Ore.Content;
using Ore.Content.Formulas;
using Ore.Navigation;
using Ore.Simulation.Facts;
using Ore.Simulation.Movement;
using Ore.Simulation.Rules;
using Ore.Simulation.Setup;
using Ore.Simulation.State;
using Ore.Simulation.Things;
using Ore.Simulation.Volumes;

namespace Ore.Simulation.Regions;

/// <summary>
/// Takes travellers through an exit or to a waypoint, to an arrival in another region or to any place that was chosen in play. They leave the world at once, their walks and the
/// rules that <see cref="JourneyOptions.Ends"/> names end, and the arrival becomes a source, so that its region is loaded. When it is
/// and all that the levels place there has been made, they come back at the arrival.
/// </summary>
/// <remarks>Call <see cref="Update"/> between steps, after <see cref="WorldRegions.Update"/> and after the host has brought the ground that
/// was wanted. A save is refused while a journey is under way, see <see cref="CheckSave"/>.</remarks>
public sealed class Journeys : IDisposable
{
    private const string Source = "regions:journey";

    // How far who has arrived moves before an exit that they walk into counts.
    private const float ArrivalMeters = 1;

    private static readonly Refusal Travelling = new("a journey is under way") { Kind = new("regions:travelling") };
    private static readonly Refusal Closed = new("nobody can travel there yet") { Kind = new("regions:closed") };

    private readonly World _world;
    private readonly WorldRegions _regions;
    private readonly Arrivals _arrivals;
    private readonly JourneyOptions _options;
    private readonly List<IDisposable> _listeners = [];
    private readonly List<(EntityId Who, EntityId Thing, ExitWhen When, long Tick)> _asked = [];
    private readonly List<EntityId> _travellers = [];
    // Of the travellers, who stands at the arrival, still away, and who has returned since. Those are free to walk while others wait.
    private readonly HashSet<EntityId> _put = [];
    private readonly HashSet<EntityId> _returned = [];
    private readonly List<EntityId> _found = [];
    // Who has arrived and where they stood after it, until they have moved away. Volumes there may wake later than they arrive.
    private readonly Dictionary<EntityId, Vector3?> _arrived = [];
    // Around where each was put last. It is the place of the journey unless that has no ground.
    private readonly Dictionary<EntityId, Vector3> _aims = [];
    // When ground was looked for in vain in the whole region, which takes too long for each update.
    private readonly Dictionary<EntityId, long> _missedAt = [];
    private JourneyPlace? _to;
    private long _begunAt;

    /// <exception cref="ArgumentNullException">Something is missing.</exception>
    public Journeys(World world, WorldRegions regions, Arrivals arrivals, JourneyOptions options)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(regions);
        ArgumentNullException.ThrowIfNull(arrivals);
        ArgumentNullException.ThrowIfNull(options);
        (_world, _regions, _arrivals, _options) = (world, regions, arrivals, options);
        regions.Journeys = this;
        _listeners.Add(world.Events.Listen<Used>(happened => _asked.Add((happened.Event.User, happened.Event.Thing, ExitWhen.Use, happened.Tick))));
        _listeners.Add(world.Events.Listen<EnteredVolume>(happened =>
            _asked.Add((happened.Event.Who, happened.Event.Volume, ExitWhen.Enter, happened.Tick))));
        _listeners.Add(world.Events.Listen<BodyPut>(happened =>
        {
            if (_aims.TryGetValue(happened.Event.Body, out Vector3 aim) && Vector3.Distance(happened.Event.Place.Position, aim) <= _options.Spread + ArrivalMeters)
            {
                _put.Add(happened.Event.Body);
            }
        }));
    }

    /// <summary>Whether a journey is under way. Another one is refused until it has ended.</summary>
    public bool IsTravelling => _to is not null;

    /// <summary>Who is on the way.</summary>
    public IReadOnlyList<EntityId> Travellers => _travellers;

    /// <summary>Who is on the way to a place inside a volume.</summary>
    internal IReadOnlyList<EntityId> FindArriving(in Volume space) => _to is { } to && space.Shape.Contains(space.Position, to.At) ? _travellers : [];

    /// <summary>Why the world cannot be saved now, or null if it can.</summary>
    public Refusal? CheckSave() => IsTravelling ? Travelling : null;

    // The calls with an arrival go first, so that new("shrine") is an id.
    /// <summary>Why somebody cannot travel to an arrival now, or null if they can.</summary>
    [OverloadResolutionPriority(1)]
    public Refusal? Check(EntityId who, DefinitionId arrival) =>
        _arrivals.Find(arrival) is { } to ? Check(who, PlaceOf(to), to.OpensWith) : new Refusal($"there is no arrival '{arrival}'") { IsMistake = true };

    /// <summary>Why somebody cannot travel to a place now, or null if they can.</summary>
    public Refusal? Check(EntityId who, JourneyPlace to)
    {
        ArgumentNullException.ThrowIfNull(to);
        return Check(who, to, opensWith: null);
    }

    private JourneyPlace PlaceOf(Arrival arrival) => new(arrival.At, _arrivals.RegionOf(arrival), arrival.Facing) { Arrival = arrival.Id };

    // An arrival was checked as the content was loaded.
    private Refusal? FindFault(JourneyPlace to) =>
        !_regions.HasRegion(to.Region) ? Refusal.Mistake("no piece lies in a region '{Subject}'", subject: to.Region)
        : !WorldSize.Holds(to.At) || !float.IsFinite(to.Facing) ? Refusal.Mistake("{Subject} lies outside of the world", subject: to)
        : null;

    private Refusal? Check(EntityId who, JourneyPlace to, Condition? opensWith)
    {
        WorldView view = _world.View;
        if (IsTravelling)
        {
            return Travelling;
        }
        if (!view.Exists(who) || IsElsewhere(view, who))
        {
            return Refusal.Gone;
        }
        if (!view.TryGetBody(who, out _))
        {
            return new Refusal($"{who} has no body to arrive with") { IsMistake = true };
        }
        if (FindFault(to) is { } fault)
        {
            return fault;
        }
        if (opensWith is not null && !opensWith.Holds(new FactScope(_arrivals.Names, view)))
        {
            return Closed;
        }
        return _options.Needs(view, who, to) ?? CheckApart(view, who, to);
    }

    // The journey would wait for as long as somebody stays there.
    private Refusal? CheckApart(WorldView view, EntityId who, JourneyPlace to)
    {
        if (!_regions.HasRegionsApart)
        {
            return null;
        }
        FindTravellers(view, who, _found);
        return _regions.IsHeldApart(to.Region, _found, out EntityId other, out string region)
            ? new Refusal("'{Subject}' is still needed, and is never there together with the region of the arrival") { Kind = new("regions:held"), About = other, Subject = region }
            : null;
    }

    // Who is away, such as asleep, stays where they are. Who is sure to come back, such as after a scene, comes along and does so at the arrival.
    private static bool IsElsewhere(WorldView view, EntityId who) => view.IsAway(who) && !view.KeepsBonds(who);

    private void FindTravellers(WorldView view, EntityId who, List<EntityId> found)
    {
        found.Clear();
        if (_options.Travellers is { } travellers)
        {
            travellers(view, who, found);
        }
        else if (view.TryGetGroup(who, out EntityId group))
        {
            view.FindMembers(group, found);
        }
        found.RemoveAll(traveller => traveller != who && (!view.Exists(traveller) || IsElsewhere(view, traveller) || !view.TryGetBody(traveller, out _)));
        if (!found.Contains(who))
        {
            found.Insert(0, who);
        }
    }

    /// <summary>Begins a journey of somebody and those who come along, as at an exit or a waypoint.</summary>
    /// <param name="who">Who starts it.</param>
    /// <param name="arrival">Where it leads.</param>
    /// <param name="why">Why it cannot begin, if it cannot.</param>
    /// <exception cref="InvalidOperationException">The world is in the middle of a step.</exception>
    [OverloadResolutionPriority(1)]
    public bool TryBegin(EntityId who, DefinitionId arrival, out Refusal? why)
    {
        why = Check(who, arrival);
        if (why is not null)
        {
            return false;
        }
        Begin(who, PlaceOf(_arrivals.Find(arrival)!));
        return true;
    }

    /// <summary>Begins a journey of somebody and those who come along to a place that was chosen in play, such as back to where they stood.</summary>
    /// <param name="who">Who starts it.</param>
    /// <param name="to">Where it leads.</param>
    /// <param name="why">Why it cannot begin, if it cannot.</param>
    /// <exception cref="InvalidOperationException">The world is in the middle of a step.</exception>
    public bool TryBegin(EntityId who, JourneyPlace to, out Refusal? why)
    {
        why = Check(who, to);
        if (why is not null)
        {
            return false;
        }
        Begin(who, to);
        return true;
    }

    private void Begin(EntityId who, JourneyPlace to)
    {
        WorldView view = _world.View;
        FindTravellers(view, who, _travellers);
        // They leave first, so that an order ends because of that and not because its walk was ended.
        SetOut(to);
        foreach (EntityId traveller in _travellers)
        {
            EndWhatNamesThePlaceLeft(view, traveller);
        }
    }

    /// <summary>Begins the journey of those who have just been asked for and have no place yet, such as the party of a save. They are away until their arrival is there. Neither
    /// <see cref="JourneyOptions.Needs"/> nor whether the arrival is open is asked.</summary>
    /// <param name="who">Who comes, whoever stands on the arrival itself first.</param>
    /// <param name="arrival">Where they arrive.</param>
    /// <exception cref="ArgumentException">There is no such arrival, or nobody comes.</exception>
    /// <exception cref="InvalidOperationException">A journey is under way, or the world is in the middle of a step.</exception>
    [OverloadResolutionPriority(1)]
    public void Bring(IReadOnlyList<EntityId> who, DefinitionId arrival) =>
        Bring(who, PlaceOf(_arrivals.Find(arrival) ?? throw new ArgumentException($"There is no arrival '{arrival}'.", nameof(arrival))));

    /// <inheritdoc cref="Bring(IReadOnlyList{EntityId}, DefinitionId)"/>
    /// <param name="who">Who comes, whoever stands at the place itself first.</param>
    /// <param name="to">Where they arrive.</param>
    /// <exception cref="ArgumentException">The region has no piece, the place lies outside of the world, or nobody comes.</exception>
    public void Bring(IReadOnlyList<EntityId> who, JourneyPlace to)
    {
        ArgumentNullException.ThrowIfNull(to);
        ArgumentNullException.ThrowIfNull(who);
        ArgumentOutOfRangeException.ThrowIfZero(who.Count, nameof(who));
        if (IsTravelling)
        {
            throw new InvalidOperationException("A journey is under way.");
        }
        if (FindFault(to) is { } fault)
        {
            throw new ArgumentException($"Nobody can arrive there: {fault.Reason}.", nameof(to));
        }
        _travellers.Clear();
        _travellers.AddRange(who);
        SetOut(to);
    }

    private void SetOut(JourneyPlace to)
    {
        foreach (EntityId traveller in _travellers)
        {
            _world.Leave(traveller);
        }
        _to = to;
        _begunAt = _world.View.Tick;
        _regions.SetSource(Source, to.At, to.Region);
    }

    /// <summary>Begins journeys that exits ask for, and ends the one under way when the ground of its arrival is there.</summary>
    /// <exception cref="InvalidOperationException">The world is in the middle of a step.</exception>
    public void Update()
    {
        WorldView view = _world.View;
        using RentedList<KeyValuePair<EntityId, Vector3?>> arrived = new();
        arrived.List.AddRange(_arrived);
        foreach ((EntityId who, Vector3? at) in arrived.List)
        {
            if (!view.Exists(who) || !view.TryGetPlace(who, out NavigationPlace place))
            {
                _arrived.Remove(who);
            }
            else if (at is null)
            {
                _arrived[who] = place.Position;
            }
            else if (Vector3.Distance(place.Position, at.Value) > ArrivalMeters)
            {
                _arrived.Remove(who);
            }
        }
        foreach ((EntityId who, EntityId thing, ExitWhen when, long _) in _asked)
        {
            if (!IsTravelling && view.Exists(thing) && view.FindParameters<RegionExit>(thing, alsoIdle: false) is { } exit && exit.When == when
                && !(when == ExitWhen.Enter && _arrived.ContainsKey(who)))
            {
                try
                {
                    if (!TryBegin(who, exit.To.Id, out Refusal? why))
                    {
                        _options.Refused?.Invoke(new ExitRefused(who, thing, exit.To.Id, why!));
                    }
                }
                catch (Exception error)
                {
                    // The exit is asked no more, or it would fail again in each update.
                    _world.ReportFailure($"The journey to '{exit.To.Id}'", who, error);
                }
            }
        }
        _asked.Clear();
        // Who leaves is away only after the next step.
        if (_to is { } to && view.Tick > _begunAt && _regions.IsReadyAt(to.At, to.Region))
        {
            Arrive(view, to);
        }
    }

    /// <summary>Stops listening to the world. Whoever is on the way does not arrive, so do it with a world that is no longer used.</summary>
    public void Dispose()
    {
        foreach (IDisposable listener in _listeners)
        {
            listener.Dispose();
        }
        _listeners.Clear();
        _regions.Journeys = null;
    }

    // Each is put at the arrival first and returns only once they are there, so that nobody comes back where they left. Who finds no
    // room is asked again in the next update, and the journey ends when all are back.
    private void Arrive(WorldView view, JourneyPlace to)
    {
        List<BodyPlacement> placements = [];
        bool isDone = true;
        foreach (EntityId who in _travellers.Where(view.Exists))
        {
            if (_returned.Contains(who))
            {
                continue;
            }
            if (!IsElsewhere(view, who))
            {
                _returned.Add(who);
                continue;
            }
            isDone = false;
            if (_put.Contains(who))
            {
                _world.Return(who, _options.Spread);
            }
            else
            {
                Vector3 aim = _aims[who] = FindAim(view, who, to);
                placements.Add(new BodyPlacement(who, new(aim), to.Facing));
                _regions.ExpectIn(who, to.Region);
            }
        }
        if (placements.Count > 0)
        {
            _world.PutBodies(placements, _options.Spread);
        }
        if (!isDone)
        {
            return;
        }
        _regions.RemoveSource(Source);
        _arrived.Clear();
        // Somebody may have been removed on the way.
        foreach (EntityId traveller in _travellers.Where(view.Exists))
        {
            _arrived[traveller] = null;
            _regions.ArriveIn(traveller);
        }
        _travellers.Clear();
        _put.Clear();
        _returned.Clear();
        _aims.Clear();
        _missedAt.Clear();
        _to = null;
    }

    // Whoever only stands in the way will leave, but ground that is gone may never come back.
    private Vector3 FindAim(WorldView view, EntityId who, JourneyPlace to)
    {
        if (view.TryFindRoom(who, new(to.At), _options.Spread, out _)
            || (_missedAt.TryGetValue(who, out long missed) && view.Tick < missed + view.TicksPerSecond))
        {
            return to.At;
        }
        if (_regions.FindGround(who, to.At, to.Region) is { } ground)
        {
            return ground;
        }
        _missedAt[who] = view.Tick;
        return to.At;
    }

    private void EndWhatNamesThePlaceLeft(WorldView view, EntityId traveller)
    {
        view.FindRules(traveller, _found);
        foreach (EntityId rule in _found.Where(rule => view.GetParameters(rule) is Walk).ToList())
        {
            _world.End(rule);
        }
        foreach (StackId stack in _options.Ends)
        {
            view.FindStack(traveller, stack, _found);
            foreach (EntityId rule in _found.ToList())
            {
                _world.End(rule);
            }
        }
    }
}
