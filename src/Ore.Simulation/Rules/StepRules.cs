// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Runtime.InteropServices;
using Ore.Simulation.State;

namespace Ore.Simulation.Rules;

/// <summary>Uses of rules by owner and then in order of attachment, such as those that run on every tick in one phase, or those that close the way.</summary>
internal sealed class StepRules
{
    private readonly List<(EntityId Owner, EntityId Use)> _uses = [];

    public List<(EntityId Owner, EntityId Use)> Uses => _uses;

    public void Add(EntityId owner, EntityId use) => _uses.Insert(~IndexOf(owner, use), (owner, use));

    public void Remove(EntityId owner, EntityId use) => _uses.RemoveAt(IndexOf(owner, use));

    /// <summary>Those of one owner. None may be added or removed while they are gone through.</summary>
    [NoAllocation]
    public ReadOnlySpan<(EntityId Owner, EntityId Use)> Of(EntityId owner)
    {
        if (_uses.Count == 0)
        {
            return [];
        }
        ReadOnlySpan<(EntityId Owner, EntityId Use)> all = CollectionsMarshal.AsSpan(_uses);
        int first = ~IndexOf(owner, default);
        int end = first;
        while (end < all.Length && all[end].Owner == owner)
        {
            end++;
        }
        return all[first..end];
    }

    private int IndexOf(EntityId owner, EntityId use) => _uses.BinarySearch((owner, use), ByAge.Instance);

    private sealed class ByAge : IComparer<(EntityId Owner, EntityId Use)>
    {
        public static readonly ByAge Instance = new();

        public int Compare((EntityId Owner, EntityId Use) left, (EntityId Owner, EntityId Use) right)
        {
            int order = left.Owner.Serial.CompareTo(right.Owner.Serial);
            return order != 0 ? order : left.Use.Serial.CompareTo(right.Use.Serial);
        }
    }
}
