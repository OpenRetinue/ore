// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.Actors;

namespace Ore.Simulation.Combat;

/// <summary>Takes the parts that a rule adds to a blow.</summary>
public readonly ref struct HarmAdditions
{
    private readonly ref HarmList<HarmRange> _parts;

    internal HarmAdditions(ref HarmList<HarmRange> parts) => _parts = ref parts;

    /// <summary>Adds a part. If it is always there, and so is another of its kind, the two are added up.</summary>
    /// <exception cref="ArgumentException">A number is not finite, or an amount is negative. The rule then adds nothing at all.
    /// </exception>
    /// <exception cref="InvalidOperationException">The blow has the most parts already. The rule then adds nothing at all.
    /// </exception>
    public void Add(HarmRange part)
    {
        CheckedAmount.Check(part);
        _parts = HarmValues.Combine(_parts, part.Raised());
    }

    /// <summary>Adds each bound for itself, so that a most below the least counts as the least only once all rules have added theirs, and leaves the part out if the blow has no room for it.</summary>
    internal void TryAdd(HarmRange part)
    {
        if (_parts.Count < HarmList<HarmRange>.MostParts || HarmValues.IsAddedUp(_parts, part))
        {
            CheckedAmount.Check(part);
            _parts = HarmValues.Combine(_parts, part);
        }
    }
}
