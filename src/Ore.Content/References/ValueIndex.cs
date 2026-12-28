// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Step = Ore.Content.References.ReferenceWalk.Step;

namespace Ore.Content.References;

/// <summary>Every value in some records by its type, found in one walk, so that checks that each look for another type do not each walk the records.</summary>
/// <param name="covers">Whether every value of a type is in it.</param>
internal sealed class ValueIndex(Func<Type, bool> covers)
{
    private readonly List<IndexedRecord> _records = [];
    private readonly Dictionary<Type, List<(int Record, int Value)>> _byType = [];

    public bool Covers(Type wanted) => covers(wanted);

    public void Add(IndexedRecord record)
    {
        for (int value = 0; value < record.Values.Length; value++)
        {
            Type type = record.Values[value].Value.GetType();
            if (!_byType.TryGetValue(type, out List<(int, int)>? places))
            {
                _byType.Add(type, places = []);
            }
            places.Add((_records.Count, value));
        }
        _records.Add(record);
    }

    /// <summary>Every <typeparamref name="T"/> in the order of the walk.</summary>
    public List<FoundValue<T>> FindAll<T>(bool nested)
        where T : class
    {
        List<(int Record, int Value)>[] ofTypes = [.. _byType.Where(static one => one.Key.IsAssignableTo(typeof(T))).Select(static one => one.Value)];
        List<(int Record, int Value)> places = ofTypes.Length == 1 ? ofTypes[0] : [.. ofTypes.SelectMany(static one => one)];
        if (ofTypes.Length > 1)
        {
            places.Sort();
        }
        List<FoundValue<T>> all = new(places.Count);
        (int Record, int End) last = (-1, 0);
        foreach ((int record, int value) in places)
        {
            if (nested || record != last.Record || value >= last.End)
            {
                IndexedRecord found = _records[record];
                all.Add(new((T)found.Values[value].Value, found, value));
                last = (record, found.Values[value].End);
            }
        }
        return all;
    }
}

/// <summary>The values in one record in the order of the walk, each before those inside it.</summary>
internal sealed class IndexedRecord(ReferenceWalk walk, DefinitionSource source, IndexedValue[] values)
{
    public DefinitionSource Source => source;

    public IndexedValue[] Values => values;

    /// <summary>The JSON path of a value. It is made when it is asked for, since most are not.</summary>
    public string PathOf(int value)
    {
        List<Step> steps = [];
        for (; value >= 0; value = values[value].Parent)
        {
            if (values[value].Step is { } step)
            {
                steps.Add(step);
            }
        }
        steps.Reverse();
        return walk.TextOf(steps);
    }
}

/// <param name="Value">The value.</param>
/// <param name="Parent">The index of the value that holds it, or -1.</param>
/// <param name="End">The index after the last value inside it.</param>
/// <param name="Step">Where the parent holds it, or null for the record itself and in a set.</param>
internal readonly record struct IndexedValue(object Value, int Parent, int End, Step? Step);
