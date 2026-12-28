// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.


using Ore.Simulation.Combat;
using Ore.Simulation.Rules;
using Ore.Simulation.State;
using Ore.Simulation.Things;

namespace Ore.Simulation.Regions;

/// <summary>How a world of regions wakes, sleeps and lets go, for <see cref="WorldRegions"/>.</summary>
public sealed record RegionOptions
{
    private readonly ReachShape? _keptAwake;

    /// <summary>How near a source something wakes, by straight distance, on ground that is loaded. Walls do not count.</summary>
    public required ReachShape Awake { get; init; }

    /// <summary>How far from every source something that is awake falls asleep. It lies around <see cref="Awake"/>, so that who stands at
    /// its edge does not wake and sleep by turns. Without, it is <see cref="Awake"/> grown by a metre.</summary>
    public ReachShape KeptAwake
    {
        get => _keptAwake ?? Awake.Grow(1);
        init => _keptAwake = value;
    }

    /// <summary>How many wake in a step at most. Everybody who wakes thinks anew, so a whole camp at once can be a hitch, and how many a step can bear depends on
    /// what they think with. The others follow in the next steps. <see cref="WorldRegions.MostWokenInAStep"/> changes it while the game runs.</summary>
    public int MostWokenInAStep { get; init; } = 4;

    /// <summary>How much of what the levels place is made in a step at most, the nearest first. What a thing holds counts with it. All of it is made asleep, but for volumes
    /// near a source, and nothing of a region wakes before the whole of it is there. <see cref="WorldRegions.MostMadeInAStep"/> changes it while the game runs.</summary>
    public int MostMadeInAStep { get; init; } = 16;

    /// <summary>How many that have slept long enough are removed in a step at most. The others sleep on until the next one.</summary>
    public int MostRemovedInAStep { get; init; } = 16;

    /// <summary>How far sources reach in regions: which are loaded, and when one is let go.</summary>
    public required InterestSettings Regions { get; init; }

    /// <summary>How far from a link somebody has to be before one of two regions that are never there at once (<see cref="Piece.Apart"/>) takes the place of the other, in metres. The
    /// number of links to each changes where somebody goes through a link, so without it the two change places whenever somebody steps to and fro there. It is enough to be nearer to
    /// the link that leads on to the other region than to the one that leads back.</summary>
    public float ChangeBeyondMeters { get; init; } = 4;

    /// <summary>How long something waits asleep before it is removed, by its kind. Without, it sleeps for good. A spawner always does, and what it
    /// has made goes back to it to be made again.</summary>
    public Func<WorldView, EntityId, DepartureDelay> Away { get; init; } = static (_, _) => DepartureDelay.Never;

    /// <summary>How long a body that died waits before it is removed, awake or not. Without, it stays.</summary>
    public Func<WorldView, EntityId, DepartureDelay> Died { get; init; } = static (_, _) => DepartureDelay.Never;

    /// <summary>Whether the amounts of something that a level places, such as its life, are as they were when it is made again. Without, those of the living are
    /// not, who come back whole, and those of a door or an item are. The dead stay dead either way.</summary>
    public Func<WorldView, EntityId, bool> AmountsLast { get; init; } = static (view, who) => !view.TryGetPlace(who, out _);

    /// <summary>Whether something that no level places is made again where it was left, when the regions have removed it while nobody was near. Without, whoever
    /// has a name is. It is asked just before the removal, and not about what a spawner has made, which goes back to it, or what an ability has made or is <see cref="Definitions.Transient"/>, which is gone.</summary>
    public Func<WorldView, EntityId, bool> Lasts { get; init; } = static (view, who) => view.TryGetName(who, out _);

    /// <summary>Whom somebody fights, such as their target, or the default for nobody. Harm in both directions counts without it.</summary>
    public Func<WorldView, EntityId, EntityId> TargetOf { get; init; } = static (_, _) => default;

    /// <summary>How long after harm two count as in a fight, in seconds.</summary>
    public double FightSeconds { get; init; } = 5;

    /// <summary>Called just before something is removed for good, while all of it can still be read, such as to remember what does not last by itself.</summary>
    public Action<WorldView, Departure>? Departing { get; init; }

    /// <summary>What the game adds to a region, beside what its level places, such as people who are drawn anew in each game. The things live by the same rules as those of the level:
    /// they are made when somebody comes near, are as they were left, and are gone for good or come again as their <see cref="PlacedThing.RespawnChance"/> says. Commands, conditions
    /// and triggers in content cannot name them.</summary>
    /// <remarks>
    /// <para>It gets the name of the region, and is asked once in a world for each, when it has come and the world has made a step since these regions began. So what the game sets
    /// before the first step can be read. A <see cref="WorldRegions"/> of a loaded world asks at once for all that were asked before, and has to get the same answer, so read only what
    /// the world keeps, such as a fact with a seed.</para>
    /// <para>Each thing stands in a piece of the region and has a name that no other thing has. It is made from an entity that is no volume, and writes no rules of its own. What does
    /// not fit is reported and left out. If the function throws, nothing is added, and it is asked again when the region comes again.</para>
    /// </remarks>
    public Func<WorldView, string, IReadOnlyList<PlacedThing>>? AddedThings { get; init; }

    /// <summary>Changes what the levels place before it is made, the first time and each time again, such as to give it back what
    /// <see cref="Departing"/> remembered. It gets the thing and what is made of it, and gives what to make. It is asked again when the thing is removed, to
    /// find what changed since, so it should do nothing else. What cannot be made is reported and left out until its region comes again.</summary>
    public Func<WorldView, PlacedThing, NewEntity, NewEntity>? Making { get; init; }
}
