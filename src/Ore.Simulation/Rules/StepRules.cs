// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.State;

namespace Ore.Simulation.Rules;

/// <summary>Uses of rules by owner and then in order of attachment, such as those that run on every tick in one phase, or those that close the way.</summary>
internal sealed class StepRules
{
    private readonly List<(EntityId Owner, EntityId Use)> _uses = [];

    public List<(EntityId Owner, EntityId Use)> Uses => _uses;

    public void Add(EntityId owner, EntityId use) => _uses.Insert(~IndexOf(owner, use), (owner, use));

    public void Remove(EntityId owner, EntityId use) => _uses.RemoveAt(IndexOf(owner, use));

    /// <summary>The place in <see cref="Uses"/> where the first one of an owner is or would be.</summary>
    public int FindFirst(EntityId owner) => _uses.Count == 0 ? 0 : ~IndexOf(owner, default);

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
