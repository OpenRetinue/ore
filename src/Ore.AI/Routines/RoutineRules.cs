// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.AI.Decisions;
using Ore.Content;
using Ore.Simulation.Facts;
using Ore.Simulation.Regions;
using Ore.Simulation.Setup;
using Ore.Simulation.Things;

namespace Ore.AI.Routines;

/// <summary>The setup call for people with a day of their own.</summary>
public static class RoutineRules
{
    // Of those who are looked at after a jump of the clock, about so many have their turn in one step.
    private const int LeastTurns = 8;

    /// <summary>Adds the rule <c>ai:routine</c>, see <see cref="Routine"/>, and the fact <c>in_place</c> of an actor.</summary>
    /// <param name="setup">The game.</param>
    /// <param name="brains">From <see cref="BrainRules.AddBrain"/>.</param>
    /// <param name="options">What the game says.</param>
    /// <exception cref="ArgumentException">They are added already.</exception>
    public static GameRoutines AddRoutines(this GameSetup setup, Brains brains, RoutineOptions options)
    {
        ArgumentNullException.ThrowIfNull(setup);
        ArgumentNullException.ThrowIfNull(brains);
        ArgumentNullException.ThrowIfNull(options);
        FactDefinition inPlace = setup.Facts.Add(new(new("in_place"), FactType.Flag, of: FactOwner.Actor, resetsOnLoad: true) { KeptBy = "the rule ai:routine" });
        GameRoutines routines = new(brains, setup.Facts, options, inPlace, setup.Rules.AddTurns("ai:waits-to-be-put", LeastTurns));
        brains.Routines = routines;
        setup.Rules.AddOperation("ai:stand-in-place", routines.Stand);
        setup.Rules.AddRule("ai:routine", 1, new RoutineRule(routines), RoutineForms.Default.RoutineState);
        setup.AddLastStep(() =>
        {
            foreach (RoutineEntry entry in setup.Content.FindAll<Routine>(nested: true).SelectMany(static one => one.Value.Entries))
            {
                options.Clock.AddHour(entry.At);
            }
            return [.. FindSharedPlaces(setup.Content, options.Levels), .. options.Regions is { } map ? FindPlacesElsewhere(setup.Content, options.Levels, map) : []];
        });
        return routines;
    }

    private static IEnumerable<ContentProblem> FindPlacesElsewhere(ContentCatalog content, Levels levels, RegionMap map)
    {
        Piece[] pieces = [.. content.FindAll<Piece>().Select(static one => one.Value)];
        foreach (FoundValue<PlacedThing> found in content.FindAll<PlacedThing>())
        {
            PlacedThing thing = found.Value;
            foreach (RoutineEntry entry in levels.FindRules<Routine>(thing).SelectMany(static routine => routine.Entries))
            {
                int[] own = [.. RegionsOf(thing.At, thing.Piece)];
                int[] there = [.. RegionsOf(entry.Where.Position, entry.Thing?.Definition.Piece)];
                if (own.Length > 0 && there.Length > 0 && !own.Intersect(there).Any())
                {
                    yield return found.Problem(
                        $"Its routine leads from the region '{map.GetRegionName(own[0])}' to '{map.GetRegionName(there[0])}' at {entry.At}. Nobody belongs to a place in another region than their own.");
                }
            }
        }

        IEnumerable<int> RegionsOf(Vector3 at, DefinitionReference<Piece>? named) =>
            (named is not null ? [named.Definition] : pieces.Where(piece => IsIn(piece, at))).Select(piece => map.RegionOf(map.FindPiece(piece.Id))).Distinct();
    }

    // Two who are asleep are put into each other, since only bodies that are awake take up room.
    private static IEnumerable<ContentProblem> FindSharedPlaces(ContentCatalog content, Levels levels)
    {
        Dictionary<(string Level, Vector3 At), List<(DefinitionId Who, float From, float Until)>> stays = [];
        foreach (FoundValue<PlacedThing> found in content.FindAll<PlacedThing>())
        {
            PlacedThing thing = found.Value;
            foreach (IReadOnlyList<RoutineEntry> entries in levels.FindRules<Routine>(thing).Select(static routine => routine.Entries))
            {
                for (int index = 0; index < entries.Count; index++)
                {
                    RoutineEntry entry = entries[index];
                    // Another entry of the same hour may take its place, and what a condition says is not known.
                    if (entry.When is not null || (index < entries.Count - 1 && entries[index + 1].At == entry.At))
                    {
                        continue;
                    }
                    int next = index;
                    do
                    {
                        next = (next + 1) % entries.Count;
                    }
                    while (entries[next].When is not null);
                    float until = entries[next].At;
                    (string, Vector3) place = (levels.LevelOf(thing), entry.Where.Position);
                    if (!stays.TryGetValue(place, out var there))
                    {
                        stays.Add(place, there = []);
                    }
                    foreach ((DefinitionId who, float from, float otherUntil) in there)
                    {
                        if (who != thing.Id && (IsDuring(entry.At, from, otherUntil) || IsDuring(from, entry.At, until)))
                        {
                            yield return found.Problem($"Its routine leads to the same place as that of '{who}', and both are there at {(IsDuring(entry.At, from, otherUntil) ? entry.At : from)}. Each needs a place of their own.");
                            break;
                        }
                    }
                    there.Add((thing.Id, entry.At, until));
                }
            }
        }
    }

    // Over midnight, and the whole day for the only entry.
    private static bool IsDuring(float hour, float from, float until) => from < until ? hour >= from && hour < until : hour >= from || hour < until;

    private static bool IsIn(Piece piece, Vector3 at) => Vector3.Clamp(at, piece.Min, piece.Max) == at;
}
