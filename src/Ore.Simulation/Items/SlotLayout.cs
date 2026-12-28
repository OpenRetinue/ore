// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Collections.Immutable;
using System.Runtime.CompilerServices;
using Ore.Characters.Equipment;
using Ore.Content;

namespace Ore.Simulation.Items;

/// <summary>A layout with its slots as numbers, and the ways to wear something in it.</summary>
internal sealed class SlotLayout
{
    // Far more than anybody has, such as four of eight hands.
    private const int MostWays = 256;

    // By the object that a definition has, which another load of the content replaces.
    private readonly ConditionalWeakTable<object, SlotSet[]> _ways = [];
    private readonly ImmutableArray<int> _numbers;
    private readonly ImmutableArray<DefinitionId> _kinds;

    public SlotLayout(EquipmentLayout layout, ImmutableArray<int> numbers)
    {
        (Layout, _numbers, _kinds) = (layout, numbers, [.. layout.Slots.Values]);
        All = SlotSet.Of(numbers.AsSpan());
        Sets = layout.Sets.Count == 0 ? null : new WeaponSets([.. layout.Sets.Select(set => SlotSet.Of([.. set.Select(NumberOf)]))]);
    }

    public EquipmentLayout Layout { get; }

    public SlotSet All { get; }

    public WeaponSets? Sets { get; }

    /// <summary>The slots of a kind that are in use with a set of weapons, in their order.</summary>
    public int FindOfKind(DefinitionId kind, int chosen, Span<int> found)
    {
        int count = 0;
        for (int index = 0; index < _numbers.Length; index++)
        {
            if (_kinds[index] == kind && Sets?.IsInUse(SlotSet.Of(_numbers[index]), Math.Min(chosen, Sets.Sets.Length - 1)) != false)
            {
                found[count++] = _numbers[index];
            }
        }
        return count;
    }

    /// <summary>The ways to wear something that takes so many slots of each kind, or a slot by its name, in the order of the slots. The slots of one way lie in
    /// one set of weapons, if they lie in any.</summary>
    public IReadOnlyList<SlotSet> FindWays(IReadOnlyDictionary<string, int> takes)
    {
        if (!_ways.TryGetValue(takes, out SlotSet[]? ways))
        {
            _ways.AddOrUpdate(takes, ways = [.. WorkOutWays(takes)]);
        }
        return ways;
    }

    private List<SlotSet> WorkOutWays(IReadOnlyDictionary<string, int> takes)
    {
        List<SlotSet> ways = [default];
        foreach ((string what, int count) in takes)
        {
            int[] slots = [.. Enumerable.Range(0, _numbers.Length).Where(index => Fits(index, what)).Select(index => _numbers[index])];
            List<SlotSet> chosen = [];
            Choose(slots, count, 0, default, chosen);
            ways = [.. ways.SelectMany(way => chosen.Where(more => !more.Overlaps(way)).Select(more => new SlotSet(way.Bits | more.Bits))).Where(IsInOneSet).Take(MostWays)];
        }
        return takes.Count == 0 ? [] : ways;
    }

    private bool Fits(int index, string what) =>
        string.Equals(Layout.Slots.GetAt(index).Key, what, StringComparison.Ordinal) || (DefinitionId.TryCreate(what, out DefinitionId kind) && _kinds[index] == kind);

    private void Choose(int[] slots, int count, int from, SlotSet taken, List<SlotSet> found)
    {
        if (count == 0)
        {
            found.Add(taken);
            return;
        }
        for (int index = from; index <= slots.Length - count && found.Count < MostWays; index++)
        {
            SlotSet more = new(taken.Bits | SlotSet.Of(slots[index]).Bits);
            if (IsInOneSet(more))
            {
                Choose(slots, count - 1, index + 1, more, found);
            }
        }
    }

    public bool IsInOneSet(SlotSet slots) => Sets is null || Sets.Sets.Count(set => set.Overlaps(slots)) <= 1;

    private int NumberOf(string name) =>
        Layout.Slots.IndexOf(name) is >= 0 and int index ? _numbers[index] : throw new ArgumentException($"The layout '{Layout.Id}' has no slot '{name}'.", nameof(name));
}
