// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.Simulation.Rules;

/// <summary>The claims that a rule asks for when it is attached. The runner owns the list and uses it again.</summary>
public sealed class ClaimList
{
    private readonly List<Claim> _claims = [];

    /// <summary>How many were added.</summary>
    public int Count => _claims.Count;

    /// <exception cref="ArgumentException"><paramref name="claim"/> has no kind, as the default has none.</exception>
    public void Add(in Claim claim)
    {
        if (claim.Kind is null)
        {
            throw new ArgumentException("A claim has no kind.", nameof(claim));
        }
        _claims.Add(claim);
    }

    internal void Clear() => _claims.Clear();

    internal ClaimSet Take()
    {
        ClaimSet claims = ClaimSet.From(System.Runtime.InteropServices.CollectionsMarshal.AsSpan(_claims));
        _claims.Clear();
        return claims;
    }
}
