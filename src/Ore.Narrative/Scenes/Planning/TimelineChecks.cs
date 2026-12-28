// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text.Json;
using Ore.Content;
using Ore.Narrative.Triggers;
using Ore.Simulation.Commands;

namespace Ore.Narrative.Scenes.Planning;

/// <summary>Checks timelines, as far as that needs no scene that plays them.</summary>
internal static class TimelineChecks
{
    /// <summary>Finds what is wrong with one that has a name.</summary>
    public static IEnumerable<DefinitionFault> Check(TimelineDefinition timeline, GameCommands commands)
    {
        List<DefinitionFault> faults = [];
        Check(new TimelineTimes(timeline.Seconds, timeline.Entries, commands, timeline.Id), "$", hasCamera: true, commands, faults);
        return faults;
    }

    /// <summary>Finds what is wrong with a step that plays one, and with the timeline if it is written there.</summary>
    /// <param name="step">The step.</param>
    /// <param name="path">Where it is written.</param>
    /// <param name="hasCamera">Whether the scene has a camera.</param>
    /// <param name="commands">The commands of the game.</param>
    /// <param name="faults">Gets what is wrong.</param>
    public static void CheckPlayed(SceneStep step, string path, bool hasCamera, GameCommands commands, List<DefinitionFault> faults)
    {
        PlayedTimeline played = step.Timeline!;
        if (!played.IsWhole)
        {
            faults.Add(new(path + ".timeline", "It is the name of a timeline, or has 'seconds' and 'entries' and no 'id'."));
        }
        else if (played.Id is null)
        {
            Check(TimelineTimes.Of(played, commands, [])!, path + ".timeline", hasCamera, commands, faults);
        }
    }

    // Who it is, and where to, is known only in a scene that plays it, and any will do for how long that takes.
    private static float SecondsOnTheWay(TimelineEntry entry, CommandMovement movement, GameCommands commands)
    {
        Dictionary<string, JsonElement> arguments = commands.Rename(entry.Command!, entry.AllArguments, static _ => LevelTriggers.Activator);
        arguments[movement.Who] = arguments[movement.To] = JsonSerializer.SerializeToElement(LevelTriggers.Activator);
        return commands.TryRead(entry.Command!, arguments, out PreparedCommand? command, out _) ? command.LeastSecondsToEffect ?? 0 : 0;
    }

    // Whoever moves by a condition or a chance may not be on the way.
    private static IEnumerable<DefinitionFault> FindMovementsAtOnce(TimelineTimes times, string path, GameCommands commands)
    {
        List<(int Index, string Who, float From, float To)> movements = [];
        for (int index = 0; index < times.Entries.Count; index++)
        {
            TimelineEntry entry = times.Entries[index];
            if (entry is not { When: null, Chance: null } || commands.FindMovement(entry.Command) is not { Kind: not MovementKind.AtOnce } movement)
            {
                continue;
            }
            float seconds = SecondsOnTheWay(entry, movement, commands);
            float begin = entry.AwaitsItsBegin(commands) ? times.EffectOf(index)!.Value - seconds : times.BeginOf(index);
            float end = times.EffectOf(index) ?? (begin + seconds);
            end = entry.UntilMoment is { } stops && times.Moments.TryGetValue(stops, out float stop) ? Math.Min(stop, end) : end;
            movements.AddRange(entry.GetWho(movement.Who).Select(who => (index, who, begin, end)));
        }
        return movements.SelectMany(one => movements.Where(other => other.Who == one.Who && other.Index != one.Index
                && (other.From == one.From ? other.Index < one.Index : other.From < one.From && one.From < other.To)).Take(1),
            (one, other) => new DefinitionFault($"{path}.entries[{one.Index}]", $"'{one.Who}' is still moved by the entry {other.Index + 1} of the timeline then."));
    }

    private static void Check(TimelineTimes times, string path, bool hasCamera, GameCommands commands, List<DefinitionFault> faults)
    {
        if (!StepForms.IsTime(times.Seconds))
        {
            faults.Add(new(path + ".seconds", "'seconds' is above 0."));
        }
        if (times.Entries.Count == 0)
        {
            faults.Add(new(path + ".entries", "A timeline needs entries."));
        }
        StepForms.Check(times.Entries, path + ".entries", hasCamera, commands, faults);
        if (times.Faults.Count == 0)
        {
            faults.AddRange(FindMovementsAtOnce(times, path, commands));
        }
        faults.AddRange(times.Faults.Select(fault => new DefinitionFault($"{path}.entries[{fault.Entry}]{fault.Member}", fault.Message)));
        for (int index = 0; index < times.Entries.Count; index++)
        {
            TimelineEntry entry = times.Entries[index];
            string place = $"{path}.entries[{index}]";
            if (entry.EffectTime is not null && entry is { Command: null, SecondsOfWay: null })
            {
                faults.Add(new(place + ".effectTime", "It counts as it begins, so it has 'time'. Commands that take their time, 'fade', 'light', 'lamp' and 'look' with 'flight' have 'effectTime'."));
            }
            if (entry is { EffectTime: not null, Time: not null } && !entry.IsTimedWalk(commands))
            {
                faults.Add(new(place, "Only 'walk', or a command like it, has both 'time' and 'effectTime'. Anything else begins as early as 'effectTime' needs."));
            }
            if (entry.IsTimedWalk(commands) && (entry.Seconds is not null || entry.Arguments.ContainsKey("speed")))
            {
                faults.Add(new(place, "How fast they walk follows from 'effectTime', so there is no 'speed' or 'seconds'."));
            }
            foreach (SceneStep step in entry.WithInner())
            {
                foreach (string moment in step.FindMoments())
                {
                    if (!times.Moments.TryGetValue(moment, out float comes))
                    {
                        faults.Add(new(place, $"The timeline has no moment '{moment}'."));
                    }
                    else if (step == entry && comes > (entry.AwaitsItsBegin(commands) ? times.EffectOf(index) : times.BeginOf(index)))
                    {
                        faults.Add(new(place, $"The moment '{moment}' of a place comes only after the entry has begun."));
                    }
                }
                if (step.Moment is { } said && step != entry)
                {
                    faults.Add(new(place, $"The moment '{said}' of a timeline belongs to an entry, not to a step in it."));
                }
                if (step.UntilMoment is { } awaited && !times.Moments.ContainsKey(awaited))
                {
                    faults.Add(new(place, $"The timeline has no moment '{awaited}'."));
                }
            }
            if (entry.UntilMoment is { } end && times.Moments.TryGetValue(end, out float second) && second <= times.BeginOf(index))
            {
                faults.Add(new(place + ".untilMoment", $"The moment '{end}' is there before the entry begins."));
            }
        }
    }
}
