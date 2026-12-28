// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;

using Ore.Simulation.Actors;

namespace Ore.Simulation.Combat;

/// <summary>The parts of some harm, at most <see cref="MostParts"/>. It is a value: it is copied and compared with its content,
/// and takes no memory of its own. <c>[first, second]</c> makes one.</summary>
[CollectionBuilder(typeof(HarmList), nameof(HarmList.Create))]
public struct HarmList<T> : IEquatable<HarmList<T>>
    where T : struct
{
    /// <summary>The most parts that some harm can have.</summary>
    internal const int MostParts = 8;

    private Places _places;

    internal HarmList(ReadOnlySpan<T> parts)
    {
        if (parts.Length > MostParts)
        {
            throw new ArgumentException($"Harm has at most {MostParts} parts, and not {parts.Length}.", nameof(parts));
        }
        Count = parts.Length;
        parts.CopyTo(_places);
    }

    /// <summary>How many parts there are, at most <see cref="MostParts"/>.</summary>
    public int Count { get; private set; }

    /// <summary>A part by its place, from 0.</summary>
    public readonly T this[int index]
    {
        get
        {
            ArgumentOutOfRangeException.ThrowIfNegative(index);
            ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, Count);
            return _places[index];
        }
    }

    /// <summary>Whether both have equal parts in the same order.</summary>
    public static bool operator ==(in HarmList<T> left, in HarmList<T> right) => left.Equals(right);

    /// <summary>Whether they differ in a part or in the order.</summary>
    public static bool operator !=(in HarmList<T> left, in HarmList<T> right) => !left.Equals(right);

    /// <summary>Whether both have equal parts in the same order.</summary>
    public readonly bool Equals(HarmList<T> other)
    {
        if (Count != other.Count)
        {
            return false;
        }
        for (int index = 0; index < Count; index++)
        {
            if (!EqualityComparer<T>.Default.Equals(_places[index], other._places[index]))
            {
                return false;
            }
        }
        return true;
    }

    /// <inheritdoc/>
    public override readonly bool Equals(object? obj) => obj is HarmList<T> other && Equals(other);

    /// <inheritdoc/>
    public override readonly int GetHashCode()
    {
        HashCode hash = default;
        foreach (T part in this)
        {
            hash.Add(part);
        }
        return hash.ToHashCode();
    }

    /// <summary>Goes through a copy of the parts, for <c>foreach</c>.</summary>
    public readonly Enumerator GetEnumerator() => new(this);

    /// <summary>The parts, read where they are, without a copy.</summary>
    [UnscopedRef]
    public readonly ReadOnlySpan<T> AsSpan() => ((ReadOnlySpan<T>)_places)[..Count];

    /// <summary>The same parts with one more.</summary>
    /// <exception cref="InvalidOperationException">There are the most parts already.</exception>
    public readonly HarmList<T> With(T part)
    {
        HarmList<T> parts = this;
        parts.Add(part);
        return parts;
    }

    internal void Add(in T part)
    {
        if (Count == MostParts)
        {
            throw new InvalidOperationException($"Harm has at most {MostParts} parts.");
        }
        _places[Count++] = part;
    }

    /// <summary>Goes through a copy of the parts.</summary>
    [SuppressMessage("Design", "CA1815:Override equals and operator equals on value types", Justification = "A foreach enumerator is never compared.")]
    public struct Enumerator
    {
        private readonly HarmList<T> _parts;
        private int _index;

        internal Enumerator(in HarmList<T> parts)
        {
            _parts = parts;
            _index = -1;
        }

        /// <summary>The part that the last <see cref="MoveNext"/> came to.</summary>
        public readonly T Current => _parts[_index];

        /// <summary>Goes to the next part, or returns false after the last one.</summary>
        public bool MoveNext() => ++_index < _parts.Count;
    }

    [InlineArray(MostParts)]
    private struct Places
    {
        private T _first;
    }
}

/// <summary>Makes lists of parts.</summary>
public static class HarmList
{
    /// <exception cref="ArgumentException">There are more parts than some harm can have.</exception>
    public static HarmList<T> Create<T>(ReadOnlySpan<T> parts)
        where T : struct => new(parts);
}
