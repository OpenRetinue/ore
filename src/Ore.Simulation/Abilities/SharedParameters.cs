// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.Rules;

namespace Ore.Simulation.Abilities;

/// <summary>The values that parameters are made from.</summary>
internal interface IMakesParameters<TParameters>
    where TParameters : RuleParameters
{
    TParameters Make();
}

/// <summary>Gives the same object for the same values, as long as no other values took its place. Parameters never change, so any number of uses can have them.</summary>
/// <remarks>Each world has its own, see <see cref="WorldView.PerWorld{T}()"/>.</remarks>
internal sealed class SharedParameters<TValues, TParameters>
    where TValues : struct, IMakesParameters<TParameters>, IEquatable<TValues>
    where TParameters : RuleParameters
{
    private const int PlaceBits = 8;

    // By hash, with one place for all values that share it, so that it never grows. It is small, since the first step that needs it makes it.
    private readonly (TValues Values, TParameters? Made)[] _places = new (TValues, TParameters?)[1 << PlaceBits];

    [NoAllocation]
    public TParameters Get(in TValues values)
    {
        ref (TValues Values, TParameters? Made) place = ref _places[PlaceOf(values.GetHashCode())];
        if (place.Made is not { } made || !place.Values.Equals(values))
        {
            made = Make(values);
            place = (values, made);
        }
        return made;
    }

    // The upper bits of the product depend on all bits of the hash.
    private static int PlaceOf(int hash) => (int)(((uint)hash * 2_654_435_769u) >> (32 - PlaceBits));

    // Only for values that have no place.
    [IgnoreAllocation]
    private static TParameters Make(in TValues values) => values.Make();
}
