// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Simulation.Abilities;
using Ore.Simulation.Regions;
using Ore.Simulation.Rules;
using Ore.Simulation.Setup;
using Ore.Simulation.Things.Moving;
using Ore.Simulation.Things.Using;
using Ore.Simulation.Volumes;

namespace Ore.Simulation.Things;

/// <summary>What is wrong with the rules that one thing of a level has together, though each is fine alone.</summary>
internal static class ThingFaults
{
    /// <summary>What is wrong with the platform on which a thing takes people along.</summary>
    /// <param name="rules">The rules of the lever.</param>
    /// <param name="rulesOf">Finds those of another thing.</param>
    public static IEnumerable<string> FindInBoarding(IEnumerable<RuleParameters> rules, Func<PlacedThing, IEnumerable<RuleParameters>> rulesOf)
    {
        foreach (Boarding boarding in rules.OfType<Usable>().Select(static usable => usable.Boards).OfType<Boarding>())
        {
            if (!boarding.Platform.TryGet(out PlacedThing? platform))
            {
                continue;
            }
            if (!platform.IsVolume)
            {
                yield return $"'{platform.Id}' is no volume, so nobody can board it.";
            }
            else
            {
                if (rulesOf(platform).OfType<Platform>().Any(static rule => !rule.Carries))
                {
                    yield return $"'{platform.Id}' carries nobody, so nobody can board it.";
                }
                Volume deck = Platforms.GetVolume(platform, new PlatformStop(Vector3.Zero));
                for (int index = 0; index < boarding.GathersAt.Count; index++)
                {
                    if (!deck.Shape.Contains(Vector3.Zero, UseReach.PlaceOf(boarding.GathersAt[index], deck.Shape.BoxAround, Vector3.Zero)))
                    {
                        yield return $"Place {index + 1} of 'gathersAt' in 'boards' is outside of the volume of '{platform.Id}'.";
                    }
                }
            }
            if (!rulesOf(platform).OfType<Mechanism>().Any(mechanism => mechanism.Positions.Contains(boarding.In)))
            {
                yield return $"'{platform.Id}' has no position '{boarding.In}' in which somebody could board.";
            }
        }
    }

    /// <param name="rules">The rules of the thing.</param>
    /// <param name="isVolume">Whether it is a volume.</param>
    /// <param name="isEntity">Whether it is made from an entity. What is wrong with one that turns shots away or closes the way is found there.</param>
    public static IEnumerable<string> Find(IReadOnlyCollection<RuleParameters> rules, bool isVolume, bool isEntity)
    {
        Mechanism[] mechanisms = [.. rules.OfType<Mechanism>()];
        if (mechanisms.Length > 1)
        {
            yield return "It has more than one mechanism.";
        }
        foreach ((string does, string position) in rules.SelectMany(static rule => rule switch
        {
            Blocks { In: { } closed } => closed.Select(static position => ("closes the way", position)),
            Spills { In: { } spills } => [("spills", spills)],
            _ => [],
        }))
        {
            if (!mechanisms.Any(mechanism => mechanism.Positions.Contains(position)))
            {
                yield return mechanisms.Length == 0
                    ? $"It {does} in '{position}' of a mechanism, and it has none."
                    : $"It {does} in '{position}', which is no position of its mechanism.";
            }
        }
        foreach (Platform platform in rules.OfType<Platform>())
        {
            foreach (string fault in FindFaults(platform, mechanisms.FirstOrDefault(), isVolume, rules.OfType<Blocks>().Any()))
            {
                yield return fault;
            }
        }
        foreach (LevelGround ground in rules.OfType<LevelGround>())
        {
            if (!isVolume)
            {
                yield return "A piece of the ground needs a volume, which is the space on it.";
            }
            if (rules.OfType<Platform>().Any())
            {
                yield return "A platform is ground at its stops already, without 'things:ground'.";
            }
            foreach (string position in (ground.In ?? []).Where(position => !mechanisms.Any(mechanism => mechanism.Positions.Contains(position))))
            {
                yield return $"It is ground in '{position}', which is no position of a mechanism that it has.";
            }
        }
        foreach (Affects affects in rules.OfType<Affects>())
        {
            if (!isVolume)
            {
                yield return "It does something to those inside, and is no volume.";
            }
            if (affects.Every is null && !rules.OfType<Cycle>().Any())
            {
                yield return "It does something to those inside without 'every', and has no 'things:cycle' that says when.";
            }
            foreach (string position in (affects.In ?? []).Where(position => !mechanisms.Any(mechanism => mechanism.Positions.Contains(position))))
            {
                yield return $"It does something to those inside in '{position}', which is no position of a mechanism that it has.";
            }
        }
        foreach (string what in rules.OfType<PlacedCue>().GroupBy(static cue => cue.What).Where(static same => same.Count() > 1).Select(static same => same.Key))
        {
            yield return $"It shows the cue '{what}' twice.";
        }
        foreach (string fault in isVolume && !isEntity ? rules.OfType<Deflects>().Select(DeflectsRule.FindFaultOnVolume).OfType<string>() : [])
        {
            yield return $"It cannot turn shots away like that: {fault}.";
        }
        foreach (string fault in isEntity ? [] : rules.OfType<Blocks>().Select(blocks => BlocksRule.FindFaultOn(blocks, isVolume)).OfType<string>())
        {
            yield return $"It cannot close the way like that: {fault}.";
        }
        if (rules.OfType<LevelGround>().Any(static ground => ground is { Walked: false, Terrain: not null }))
        {
            yield return "It has no floor with 'walked' set to false, so 'terrain' says nothing.";
        }
        foreach (RegionExit exit in rules.OfType<RegionExit>())
        {
            if (exit.When == ExitWhen.Enter && !isVolume)
            {
                yield return "An exit that is entered needs a volume.";
            }
            if (exit.When == ExitWhen.Use && !rules.OfType<Usable>().Any())
            {
                yield return "An exit that is used needs the rule 'things:usable', or nobody can use it.";
            }
        }
    }

    private static IEnumerable<string> FindFaults(Platform platform, Mechanism? mechanism, bool isVolume, bool blocks)
    {
        if (platform.Carries && !isVolume)
        {
            yield return "A platform needs a volume, which is the space on its deck, or 'carries' set to false.";
        }
        if (platform.Carries && blocks)
        {
            yield return "A platform that carries somebody cannot close the way with 'things:blocks'.";
        }
        if (!platform.Carries && platform.Stops.Values.Any(static stop => !stop.Joins))
        {
            yield return "A platform that carries nobody has no floor at its stops, so 'joins' says nothing there.";
        }
        if (!platform.Carries && platform.Stops.Values.Any(static stop => stop.Terrain is not null))
        {
            yield return "A platform that carries nobody has no floor at its stops, so 'terrain' says nothing there.";
        }
        if (!platform.Carries && platform.Stops.Values.Any(static stop => stop.Piece is not null))
        {
            yield return "A platform that carries nobody joins no regions, so 'piece' says nothing at its stops.";
        }
        foreach (string position in platform.Stops.Where(static stop => stop.Value is { At: null, Piece: not null }).Select(static stop => stop.Key))
        {
            yield return $"The stop '{position}' has a 'piece' and no 'at'. Where the level places the thing, the 'piece' of the thing says it.";
        }
        if (mechanism is null)
        {
            yield return "A platform needs a mechanism, whose positions are its stops.";
            yield break;
        }
        foreach (string position in platform.Stops.Keys.Where(position => !mechanism.Positions.Contains(position)))
        {
            yield return $"It has a stop '{position}', which is no position of its mechanism.";
        }
        foreach (string position in (platform.Moves ?? []).SelectMany(static move => move.Positions).Distinct().Where(position => !mechanism.Positions.Contains(position)))
        {
            yield return $"Its 'moves' name '{position}', which is no position of its mechanism.";
        }
        string[] atTheThing = [.. mechanism.Positions.Where(position => platform.StopAt(position).At is null)];
        if (atTheThing.Length != 1)
        {
            yield return atTheThing.Length == 0
                ? "Each stop of the platform has an 'at'. Leave it out for the one where the level places it."
                : $"The stops '{string.Join("', '", atTheThing)}' have no 'at'. Only one is where the level places it.";
        }
        if (platform.Stops.Values.Any(static stop => stop.At is { } at && !WorldSize.Holds(at)))
        {
            yield return WorldSize.Fault;
        }
    }
}
