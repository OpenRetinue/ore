// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Collections;
using System.Reflection;
using System.Runtime.CompilerServices;
using Ore.Simulation.State;

namespace Ore.Benchmarks;

/// <summary>Follows every reference from one object and says how much hangs on each field of the types of ORE. What several fields hold counts for the one that is found first. Memory
/// outside of the managed heap, statics and weak tables are not seen.</summary>
internal sealed class HeapWalk
{
    private const BindingFlags OwnFields = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
    private const int ObjectBytes = 16;

    private readonly Dictionary<Type, Shape> _shapes = [];
    private readonly HashSet<object> _seen = new(ReferenceEqualityComparer.Instance);
    private readonly Queue<(object What, string Holder)> _open = new();
    private readonly Dictionary<string, Held> _held = [];

    /// <summary>What hangs on one field.</summary>
    /// <param name="Bytes">About how many bytes.</param>
    /// <param name="Entries">How many entries its collections have together.</param>
    public readonly record struct Held(long Bytes, long Entries);

    private sealed record Shape(FieldInfo[] ToFollow, long Bytes, PropertyInfo? Count, bool IsOfOre);

    /// <summary>What hangs on each field, by the name of its type and its own. The store of a kind of state has the name of the kind.</summary>
    public static IReadOnlyDictionary<string, Held> Of(object root)
    {
        HeapWalk walk = new();
        walk.Meet(root, root.GetType().Name);
        while (walk._open.TryDequeue(out (object What, string Holder) next))
        {
            walk.Follow(next.What, next.Holder);
        }
        return walk._held;
    }

    private void Meet(object? what, string holder)
    {
        if (what is not (null or MemberInfo or Assembly or Module or Thread or Pointer) && _seen.Add(what))
        {
            _open.Enqueue((what, holder));
        }
    }

    private void Follow(object what, string holder)
    {
        Type type = what.GetType();
        switch (what)
        {
            case string text:
                Add(holder, ObjectBytes + (sizeof(char) * text.Length), 0);
                break;
            case Array array:
                Type element = type.GetElementType()!;
                Add(holder, ObjectBytes + sizeof(long) + ((long)array.Length * SizeOf(element)), 0);
                if (HasReferences(element))
                {
                    foreach (object? one in array)
                    {
                        MeetValue(one, element, holder);
                    }
                }
                break;
            default:
                Shape shape = ShapeOf(type);
                Add(holder, ObjectBytes + shape.Bytes, shape.Count?.GetValue(what) is int count ? count : 0);
                FollowFields(what, shape, holder);
                break;
        }
    }

    private void FollowFields(object what, Shape shape, string holder)
    {
        bool names = shape.IsOfOre && !what.GetType().IsValueType;
        string? owner = names ? NameOf(what, shape, holder) : null;
        foreach (FieldInfo field in shape.ToFollow)
        {
            MeetValue(field.GetValue(what), field.FieldType, names ? owner + "." + field.Name : holder);
        }
    }

    // A struct is boxed anew each time, so it is followed at once.
    private void MeetValue(object? value, Type declared, string holder)
    {
        if (value is null)
        {
            return;
        }
        if (declared.IsValueType)
        {
            FollowFields(value, ShapeOf(value.GetType()), holder);
        }
        else
        {
            Meet(value, holder);
        }
    }

    private void Add(string holder, long bytes, long entries)
    {
        Held before = _held.GetValueOrDefault(holder);
        _held[holder] = new(before.Bytes + bytes, before.Entries + entries);
    }

    // A part of the store of a kind has the name of the kind too.
    private static string NameOf(object what, Shape shape, string holder)
    {
        string name = NameOf(what.GetType());
        return shape.ToFollow.Select(field => field.FieldType.IsAssignableTo(typeof(StateKind)) ? field.GetValue(what) as StateKind : null).FirstOrDefault(static kind => kind is not null) is { } kind
            ? $"{name}({kind.Name})"
            : holder.IndexOf('(', StringComparison.Ordinal) is var from and >= 0 ? name + holder[from..(holder.LastIndexOf(')') + 1)]
            : name;
    }

    private static string NameOf(Type type) =>
        type.IsGenericType ? $"{type.Name.Split('`')[0]}<{string.Join(", ", type.GetGenericArguments().Select(NameOf))}>" : type.Name;

    private Shape ShapeOf(Type type)
    {
        if (_shapes.TryGetValue(type, out Shape? known))
        {
            return known;
        }
        List<FieldInfo> all = [];
        for (Type? of = type; of is not null; of = of.BaseType)
        {
            all.AddRange(of.GetFields(OwnFields));
        }
        bool isOfOre = type.Namespace?.StartsWith("Ore.", StringComparison.Ordinal) == true;
        return _shapes[type] = new(
            [.. all.Where(static field => HasReferences(field.FieldType))],
            all.Sum(static field => (long)SizeOf(field.FieldType)),
            isOfOre || !type.IsAssignableTo(typeof(IEnumerable)) ? null : type.GetProperty("Count", typeof(int)),
            isOfOre);
    }

    private static int SizeOf(Type type) => type.IsPointer || type.IsFunctionPointer ? IntPtr.Size : RuntimeHelpers.SizeOf(type.TypeHandle);

    private static bool HasReferences(Type type) =>
        !type.IsPointer && !type.IsFunctionPointer && !type.IsPrimitive && !type.IsEnum
        && (!type.IsValueType || type.GetFields(OwnFields).Any(static field => HasReferences(field.FieldType)));
}
