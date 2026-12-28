// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.Simulation.Rules;

/// <summary>The claims of one request, with the first kept without an array, since most ask for one or none.</summary>
internal readonly struct ClaimSet : IEquatable<ClaimSet>
{
    private readonly Claim _first;
    private readonly Claim[]? _others;

    private ClaimSet(in Claim first, Claim[]? others)
    {
        _first = first;
        _others = others;
        Count = 1 + (others?.Length ?? 0);
    }

    public int Count { get; }

    public Claim this[int index] => index == 0 && Count > 0 ? _first : _others![index - 1];

    public static ClaimSet From(ReadOnlySpan<Claim> claims) =>
        claims.IsEmpty ? default : new(in claims[0], claims.Length > 1 ? claims[1..].ToArray() : null);

    public Enumerator GetEnumerator() => new(this);

    public bool Equals(ClaimSet other) => Count == other.Count && _first == other._first && _others == other._others;

    public override bool Equals(object? obj) => obj is ClaimSet other && Equals(other);

    public override int GetHashCode() => HashCode.Combine(Count, _first);

    public struct Enumerator(ClaimSet claims)
    {
        private int _index = -1;

        public readonly Claim Current => claims[_index];

        public bool MoveNext() => ++_index < claims.Count;
    }
}
