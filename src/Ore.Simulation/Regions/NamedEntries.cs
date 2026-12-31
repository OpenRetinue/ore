// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Collections.Immutable;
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
    private ImmutableSortedDictionary<string, T> _shared = ImmutableSortedDictionary.Create<string, T>(StringComparer.Ordinal);

    // Of what has come or gone since the last save.
    private readonly Dictionary<string, DefinitionId> _notShared = new(StringComparer.Ordinal);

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
        ShareAgain(nameOf(entry));
        return HasChanged = true;
    }

    /// <summary>Removes the entry of a name, and returns false when there is none.</summary>
    public bool Remove(DefinitionId name)
    {
        if (!TryFindPlace(name, out int place))
        {
            return false;
        }
        ShareAgain(name);
        _names.Remove(name);
        _ordered.RemoveAt(place);
        return HasChanged = true;
    }

    /// <summary>The entries for a save, by their names as they are written and in the same order. What was given out never changes. This costs as much as has changed since the last call.</summary>
    /// <param name="isLeftOut">Whether a save does not have the entry of a name. Tell of each whose answer has changed with <see cref="ShareAgain"/>.</param>
    public ImmutableSortedDictionary<string, T> Share(Func<DefinitionId, bool> isLeftOut)
    {
        if (_notShared.Count == 0)
        {
            return _shared;
        }
        ImmutableSortedDictionary<string, T>.Builder shared = _shared.ToBuilder();
        foreach ((string written, DefinitionId name) in _notShared)
        {
            // By now the entry may be of another one that differs in case.
            if (TryGet(name, out T? entry) && nameOf(entry).Value == written && !isLeftOut(name))
            {
                shared[written] = entry;
            }
            else
            {
                shared.Remove(written);
            }
        }
        _notShared.Clear();
        return _shared = shared.ToImmutable();
    }

    /// <summary>Has the next <see cref="Share"/> look at the entry of a name again, if there is one.</summary>
    public void ShareAgain(DefinitionId name)
    {
        if (_names.TryGetValue(name, out DefinitionId written))
        {
            _notShared[written.Value] = written;
        }
    }

    /// <summary>Takes the entry of a name out of what <see cref="Share"/> gave, if it is there. Nothing changes here.</summary>
    public void TakeOut(ImmutableSortedDictionary<string, T>.Builder shared, DefinitionId name)
    {
        if (_names.TryGetValue(name, out DefinitionId written))
        {
            shared.Remove(written.Value);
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
