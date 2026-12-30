// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Content.Formulas;
using Ore.Simulation.Commands;

namespace Ore.Narrative.Scenes.Planning;

/// <summary>Something wrong with an entry of a timeline.</summary>
/// <param name="Entry">The place of the entry.</param>
/// <param name="Member">What of it, such as <c>.time</c>.</param>
/// <param name="Message">What is wrong.</param>
internal readonly record struct EntryFault(int Entry, string Member, string Message);

/// <summary>The seconds of a timeline, all worked out before it is played.</summary>
internal sealed class TimelineTimes : IFormulaScope
{
    private const int MostPartsOfAName = 3;

    private readonly GameCommands _commands;
    private readonly List<(string Name, int Entry, float After)> _names = [];
    private readonly List<EntryFault> _faults = [];
    private readonly FormulaVariables _variables;
    private readonly float?[] _seconds;
    private readonly bool[] _isAsked;

    /// <param name="seconds">How long it lasts.</param>
    /// <param name="entries">Its entries.</param>
    /// <param name="commands">The commands of the game.</param>
    /// <param name="within">The timelines in which it is, itself among them if it has a name.</param>
    public TimelineTimes(float seconds, IReadOnlyList<TimelineEntry> entries, GameCommands commands, params IReadOnlyList<DefinitionId> within)
    {
        (Seconds, Entries, _commands) = (seconds, entries, commands);
        for (int index = 0; index < entries.Count; index++)
        {
            AddNames(index, within);
        }
        foreach ((string name, int entry, _) in _names.GroupBy(static one => one.Name).Where(static same => same.Count() > 1).Select(static same => same.Last()).ToArray())
        {
            _faults.Add(new(entry, "", $"There are two moments '{name}'."));
            _names.RemoveAll(one => one.Name == name && one.Entry == entry);
        }
        _variables = new(_names.Select(static one => new FormulaVariable(one.Name, FormulaType.Number)));
        _seconds = new float?[2 * entries.Count];
        _isAsked = new bool[2 * entries.Count];
        for (int index = 0; index < entries.Count; index++)
        {
            if (entries[index] is { Time: null, EffectTime: null })
            {
                _faults.Add(new(index, "", "An entry needs 'time' or 'effectTime'."));
                continue;
            }
            float begin = BeginOf(index);
            if (EffectOf(index) is { } effect && float.IsFinite(effect) && !(effect >= 0 && effect <= seconds))
            {
                _faults.Add(new(index, ".effectTime", FormattableString.Invariant($"It would count at second {effect}, and the timeline goes from 0 to {seconds}.")));
            }
            else if (float.IsFinite(begin) && !(begin >= 0 && begin < seconds))
            {
                _faults.Add(new(index, entries[index].Time is null ? ".effectTime" : ".time", FormattableString.Invariant($"It would begin at second {begin}, and the timeline goes from 0 to {seconds}.")));
            }
            else if (entries[index].IsTimedWalk(commands) && EffectOf(index) <= begin)
            {
                _faults.Add(new(index, ".effectTime", "They arrive after they have begun."));
            }
        }
        Moments = _names.ToDictionary(static one => one.Name, one => CountsAt(one.Entry) + one.After, StringComparer.Ordinal);
    }

    /// <summary>Works out the times of what a step plays, or gives null if it is not whole.</summary>
    public static TimelineTimes? Of(PlayedTimeline played, GameCommands commands, IReadOnlyList<DefinitionId> within) => !played.IsWhole ? null
        : played.Id is { } id ? new(id.Definition.Seconds, id.Definition.Entries, commands, [.. within, id.Id])
        : new(played.Seconds!.Value, played.Entries!, commands, within);

    public float Seconds { get; }

    public IReadOnlyList<TimelineEntry> Entries { get; }

    /// <summary>The second of each moment, also of those of the timelines in it, by the names under which entries read them.</summary>
    public IReadOnlyDictionary<string, float> Moments { get; }

    /// <summary>What is wrong. The times mean nothing if there is anything.</summary>
    public IReadOnlyList<EntryFault> Faults => _faults;

    /// <summary>The second at which an entry begins, or for a command with an effect time the one from which on it looks when it has to.</summary>
    public float BeginOf(int entry) => Entries[entry] is { Time: null, SecondsOfWay: { } way } && EffectOf(entry) is { } there ? there - way : SecondOf(entry, isEffect: false);

    /// <summary>The second at which an entry counts, or null for one that has only a time.</summary>
    public float? EffectOf(int entry) => Entries[entry].EffectTime is null ? null : SecondOf(entry, isEffect: true);

    private float CountsAt(int entry) => EffectOf(entry) ?? SecondOf(entry, isEffect: false);

    float IFormulaScope.ValueOf(int variable) => CountsAt(_names[variable].Entry) + _names[variable].After;

    private void AddNames(int index, IReadOnlyList<DefinitionId> within)
    {
        TimelineEntry entry = Entries[index];
        if (entry.Moment is { } moment)
        {
            if (FormulaVariables.IsName(moment))
            {
                _names.Add((moment, index, 0));
            }
            else
            {
                _faults.Add(new(index, ".moment", $"'{moment}' cannot be the name of a moment, which has letters, digits and underscores."));
            }
        }
        if (FindRepeated([entry], within, []) is { } repeated)
        {
            _faults.Add(new(index, entry.Timeline is null ? "" : ".timeline", $"The timeline '{repeated}' is within itself."));
            return;
        }
        if (entry.Timeline is not { } played)
        {
            return;
        }
        string? name = entry.Moment ?? (played.Id is { } its && Entries.Count(other => other.Timeline?.Id == its) == 1 && FormulaVariables.TryGetName(its.Id, out string called) ? called : null);
        // What is wrong inside is told there.
        if (name is not null && Of(played, _commands, within) is { Faults.Count: 0 } inner)
        {
            _names.AddRange(inner.Moments.Select(one => (Name: $"{name}.{one.Key}", index, one.Value)).Where(static one => one.Name.Count(static letter => letter == '.') < MostPartsOfAName));
        }
    }

    // Finds a timeline that steps play again, also by way of others, or null.
    private static DefinitionId? FindRepeated(IEnumerable<SceneStep> steps, IReadOnlyList<DefinitionId> within, HashSet<DefinitionId> seen)
    {
        foreach (PlayedTimeline played in steps.SelectMany(static step => step.WithInner()).Select(static step => step.Timeline).OfType<PlayedTimeline>())
        {
            if (played.Id is { } id && within.Contains(id.Id))
            {
                return id.Id;
            }
            if (played.IsWhole && (played.Id is null || seen.Add(played.Id.Id)) && FindRepeated(played.Id?.Definition.Entries ?? played.Entries!, within, seen) is { } repeated)
            {
                return repeated;
            }
        }
        return null;
    }

    // Not a number if it cannot be known, which is told once.
    private float SecondOf(int index, bool isEffect)
    {
        int place = (2 * index) + (isEffect ? 1 : 0);
        string member = isEffect ? ".effectTime" : ".time";
        if (_seconds[place] is { } known)
        {
            return known;
        }
        if (_isAsked[place])
        {
            _faults.Add(new(index, member, "Its time needs itself, by way of the moments that it reads."));
            return (_seconds[place] = float.NaN).Value;
        }
        _isAsked[place] = true;
        int faults = _faults.Count;
        float second = float.NaN;
        string text = (isEffect ? Entries[index].EffectTime : Entries[index].Time) ?? "0";
        try
        {
            second = Formula.Parse(text, _variables).Evaluate(this);
            if (!float.IsFinite(second) && _faults.Count == faults)
            {
                _faults.Add(new(index, member, $"'{text}' gives no finite number."));
            }
        }
        catch (FormatException error)
        {
            _faults.Add(new(index, member, error.Message));
        }
        _seconds[place] ??= second;
        return _seconds[place]!.Value;
    }
}
