// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Diagnostics.CodeAnalysis;
using System.Runtime.InteropServices;
using Ore.Content;

namespace Ore.Simulation.Regions;

/// <summary>One entry for each name, also as a list in the order of the names. A change moves one place of the list, so that it costs about the same however long the list is.</summary>
/// <param name="nameOf">The name of an entry.</param>
internal sealed class NamedEntries<T>(Func<T, DefinitionId> nameOf)
{
    private readonly HashSet<DefinitionId> _names = [];
    private readonly List<T> _ordered = [];

    /// <summary>The entries in the ordinal order of their names. The span holds until the next change.</summary>
    public ReadOnlySpan<T> Ordered => CollectionsMarshal.AsSpan(_ordered);

    /// <summary>Whether something was added or removed since this was last set to false.</summary>
    public bool HasChanged { get; set; } = true;

    /// <summary>The names, in no particular order.</summary>
    public IReadOnlySet<DefinitionId> Names => _names;

    public bool Contains(DefinitionId name) => _names.Contains(name);

    public bool TryGet(DefinitionId name, [MaybeNullWhen(false)] out T entry)
    {
        bool isThere = TryFindPlace(name, out int place);
        entry = isThere ? _ordered[place] : default;
        return isThere;
    }

    /// <summary>Adds an entry, and returns false when there is one of this name already.</summary>
    public bool Add(T entry)
    {
        if (!_names.Add(nameOf(entry)))
        {
            return false;
        }
        _ordered.Insert(FindPlace(nameOf(entry)), entry);
        return HasChanged = true;
    }

    /// <summary>Removes the entry of a name, and returns false when there is none.</summary>
    public bool Remove(DefinitionId name)
    {
        if (!TryFindPlace(name, out int place))
        {
            return false;
        }
        _names.Remove(name);
        _ordered.RemoveAt(place);
        return HasChanged = true;
    }

    /// <summary>A copy of the ordered list with some changes, which are not made here.</summary>
    /// <param name="without">The names whose entries are left out. Those without an entry do not matter.</param>
    /// <param name="with">What is added, of names that have no entry or are left out. It is put in order.</param>
    public List<T> CopyWith(List<DefinitionId> without, List<T> with)
    {
        List<int> places = [];
        foreach (DefinitionId name in without)
        {
            if (TryFindPlace(name, out int place))
            {
                places.Add(place);
            }
        }
        places.Sort();
        with.Sort((one, other) => Compare(nameOf(one), nameOf(other)));
        List<T> copy = new(_ordered.Count + with.Count);
        (int copied, int left) = (0, 0);
        foreach (T entry in with)
        {
            CopyUntil(FindPlace(nameOf(entry)));
            copy.Add(entry);
        }
        CopyUntil(_ordered.Count);
        return copy;

        void CopyUntil(int end)
        {
            for (; left < places.Count && places[left] < end; left++)
            {
                if (places[left] >= copied)
                {
                    copy.AddRange(Ordered[copied..places[left]]);
                    copied = places[left] + 1;
                }
            }
            if (end > copied)
            {
                copy.AddRange(Ordered[copied..end]);
                copied = end;
            }
        }
    }

    private bool TryFindPlace(DefinitionId name, out int place)
    {
        // The list has it as it was written when it was added, which may be in another case.
        bool isThere = _names.TryGetValue(name, out DefinitionId written);
        place = isThere ? FindPlace(written) : -1;
        return isThere;
    }

    // Where the entry of a name is, or would be.
    private int FindPlace(DefinitionId name)
    {
        (int first, int end) = (0, _ordered.Count);
        while (first < end)
        {
            int middle = (first + end) / 2;
            if (Compare(nameOf(_ordered[middle]), name) < 0)
            {
                first = middle + 1;
            }
            else
            {
                end = middle;
            }
        }
        return first;
    }

    private static int Compare(DefinitionId one, DefinitionId other) => string.CompareOrdinal(one.Value, other.Value);
}
