// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Runtime.InteropServices;

namespace Ore.Navigation.DotRecast;

/// <summary>Arrays of plain values in a file, each with its length first.</summary>
internal static class BinaryArrays
{
    public static void WriteArray<T>(this BinaryWriter writer, ReadOnlySpan<T> values)
        where T : unmanaged
    {
        writer.Write(values.Length);
        writer.Write(MemoryMarshal.AsBytes(values));
    }

    public static void WriteArray<T>(this BinaryWriter writer, T[] values)
        where T : unmanaged => writer.WriteArray<T>(values.AsSpan());

    // Reads in parts, so that a damaged length ends with the file and does not ask for all memory.
    public static T[] ReadArray<T>(this BinaryReader reader)
        where T : unmanaged
    {
        int length = reader.ReadInt32();
        if (length < 0)
        {
            throw new InvalidDataException("The navigation mesh is damaged: a list has a negative length.");
        }
        List<T> values = [];
        Span<T> part = new T[Math.Min(length, 4096)];
        while (values.Count < length)
        {
            Span<T> next = part[..Math.Min(part.Length, length - values.Count)];
            reader.BaseStream.ReadExactly(MemoryMarshal.AsBytes(next));
            values.AddRange(next);
        }
        return [.. values];
    }
}
