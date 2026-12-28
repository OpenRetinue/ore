// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text.Json;
using Ore.Content;
using Ore.Simulation.Commands;

namespace Ore.Narrative.Scenes.Planning;

/// <summary>What is due in a timeline. Of two at the same time the first of these comes first.</summary>
internal enum DueKind
{
    /// <summary>A moment that a step waits for is said.</summary>
    Moment,

    /// <summary>An entry begins.</summary>
    Entry,

    /// <summary>What still goes on is ended.</summary>
    End,
}

/// <summary>Something that is due at a second of a timeline.</summary>
/// <param name="Second">The second.</param>
/// <param name="Kind">What it is.</param>
/// <param name="Number">The number of the moment, the place of the line of the entry, or how many steps of the world the end waits.</param>
internal readonly record struct Due(float Second, DueKind Kind, int Number);

/// <summary>A timeline in a scene that plays it, with who is meant by the names in it.</summary>
internal sealed class PlannedTimeline(string place, SceneStep step, TimelineTimes times, PlannedTimeline? outer)
{
    private readonly HashSet<string> _used = [];

    /// <summary>Where it is in the scene, such as <c>steps[0].timeline</c>.</summary>
    public string Place { get; } = place;

    /// <summary>Its name, or null for one that is written in the step.</summary>
    public DefinitionId? Id => step.Timeline!.Id?.Id;

    public TimelineTimes Times { get; } = times;

    /// <summary>The timelines in which it is, and itself, as far as they have names.</summary>
    public IReadOnlyList<DefinitionId> Within { get; } = [.. outer?.Within ?? [], .. step.Timeline!.Id is { } id ? [id.Id] : Array.Empty<DefinitionId>()];

    /// <summary>The names of the cast that nothing in the timeline has, once it is laid out.</summary>
    public IEnumerable<string> Unused => (step.Cast?.Keys ?? []).Where(name => !_used.Contains(name));

    /// <summary>Who plays in it: roles of the scene or things of a level.</summary>
    public IEnumerable<string> Cast => (step.Cast?.Values ?? []).Select(name => outer is null ? name : outer.NameOf(name));

    /// <summary>The name of a moment of it among those of the scene.</summary>
    public string MomentOf(string moment) => $"{Place}.{moment}";

    /// <summary>The same step, with those of the scene in place of the names in the timeline.</summary>
    public SceneStep WithCast(SceneStep one, GameCommands commands)
    {
        if (step.Cast is null && outer is null)
        {
            return one;
        }
        if (one.Command is { } command)
        {
            // An argument that is no name stays as it is.
            return one with { To = Argument("to", one.To), From = Argument("from", one.From), Arguments = commands.Rename(command, one.Arguments, NameOf) };

            string? Argument(string name, string? text) => text is null ? null
                : commands.Rename(command, new Dictionary<string, JsonElement> { [name] = JsonSerializer.SerializeToElement(text) }, NameOf)[name].GetString();
        }
        return one with
        {
            To = Rename(one.To),
            Look = Rename(one.Look),
            From = Rename(one.From),
            Focus = WithCast(one.Focus),
            Flight = one.Flight is { } flight ? flight with { Start = Rename(flight.Start), Through = [.. flight.Through.Select(point => Rename(point)!)] } : null,
            Gaze = one.Gaze is { } gaze ? gaze with { Who = [.. gaze.Who.Select(NameOf)], At = Rename(gaze.At) } : null,
            ReachFor = one.ReachFor is { } reach ? reach with { Who = [.. reach.Who.Select(NameOf)], At = Rename(reach.At) } : null,
            Lamp = one.Lamp is { } lamp ? lamp with { At = Rename(lamp.At) } : null,
            Audio = one.Audio is { } audio ? audio with { At = Rename(audio.At) } : null,
            Script = one.Script is { } script ? script with
            {
                Who = NameOf(script.Who),
                Places = script.Places.ToDictionary(static place => place.Key, place => JsonSerializer.SerializeToElement(Rename(place.Value.ToString()))),
            } : null,
            Release = Rename(one.Release),
            Hold = Rename(one.Hold),
            Signal = one.Signal is { } signal && DefinitionId.TryCreate(NameOf(signal.Value), out DefinitionId thing) ? thing : one.Signal,
        };
    }

    /// <inheritdoc cref="WithCast(SceneStep, GameCommands)"/>
    public SceneFocus? WithCast(SceneFocus? focus) => focus is null ? null : focus with { On = Rename(focus.On) };

    private FlightPoint? Rename(FlightPoint? point) => point is null ? null : point with { Look = Rename(point.Look), From = Rename(point.From), Focus = WithCast(point.Focus) };

    private string? Rename(string? name) => name is null ? null : WrittenPlace.Rename(name, NameOf);

    private string NameOf(string name)
    {
        if (step.Cast?.TryGetValue(name, out string? played) == true)
        {
            _used.Add(name);
            name = played;
        }
        return outer?.NameOf(name) ?? name;
    }
}
