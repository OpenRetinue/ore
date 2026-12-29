// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Buffers;
using System.Collections;
using System.Collections.Concurrent;
using System.Globalization;
using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using Ore.Content.Formulas;

namespace Ore.Content.References;

/// <summary>
/// Finds the references in records by the members and elements that JSON fills, with the JSON path of each. What a
/// converter of the game's own reads is not looked into. One of this module says what it holds by
/// <see cref="IHoldsReferences"/>.
/// </summary>
internal sealed class ReferenceWalk(JsonSerializerOptions options)
{
    // The characters for which .NET writes a name in brackets.
    private static readonly SearchValues<char> Special =
        SearchValues.Create(". '/\"[]()\t\n\r\f\b\\\u0085\u2028\u2029");

    private readonly ConcurrentDictionary<Type, IReadOnlySet<Type>> _kinds = [];
    private readonly ConcurrentDictionary<Type, JsonTypeInfo> _infos = [];
    private readonly ConcurrentDictionary<Type, JsonPropertyInfo[]> _filled = [];
    private Interest? _references;
    private Interest? _containers;
    private readonly ConcurrentDictionary<JsonPropertyInfo, bool> _allowNull = [];

    /// <summary>The kinds of definition that a record of a type can refer to, itself or through what it holds.</summary>
    public IReadOnlySet<Type> KindsIn(Type type) => _kinds.TryGetValue(type, out IReadOnlySet<Type>? known) ? known : _kinds.GetOrAdd(type, FindKinds);

    /// <summary>Calls <paramref name="found"/> with each reference in a record and its path.</summary>
    public void Visit(object record, Type type, Action<IDefinitionReference, Func<string>> found) =>
        Visit(record, type, [], found);

    /// <summary>Finds every value in some records, except the plain ones unless they are asked for.</summary>
    public ValueIndex Index(IReadOnlyList<(object Record, DefinitionSource Source)> records, bool withPlain)
    {
        HashSet<Type> leftOut = [];
        Interest interest = new(this, declared => withPlain || !TryLeaveOut(declared, leftOut));
        ValueIndex index = new(wanted => !leftOut.Any(type => wanted.IsAssignableFrom(type) || type.IsAssignableFrom(wanted)));
        // One for each thread and not for each record, since there are thousands.
        using ThreadLocal<Func<object, IndexedValue[]>> walks = new(() => WalkInto(interest));
        IndexedValue[][] values = SideBySide.Select(records, one => walks.Value!(one.Record));
        for (int record = 0; record < values.Length; record++)
        {
            index.Add(new IndexedRecord(this, records[record].Source, values[record]));
        }
        return index;
    }

    // Finds the values in one record after the other.
    private Func<object, IndexedValue[]> WalkInto(Interest interest)
    {
        List<Step> steps = [];
        List<IndexedValue> values = [];
        Stack<(int Value, int Depth)> open = [];
        Func<object, Type, List<Step>, bool> enter = (value, _, path) =>
        {
            (int parent, int depth) = open.TryPeek(out (int, int) holder) ? holder : (-1, 0);
            values.Add(new(value, parent, values.Count + 1, path.Count > depth ? path[^1] : null));
            if (value is IDefinitionReference)
            {
                return false;
            }
            open.Push((values.Count - 1, path.Count));
            return true;
        };
        Action leave = () =>
        {
            int left = open.Pop().Value;
            values[left] = values[left] with { End = values.Count };
        };
        return record =>
        {
            values.Clear();
            Walk(record, record.GetType(), steps, enter, interest, leave);
            return [.. values];
        };
    }

    // Numbers, text and ids, and lists and tables of them: most of what a record holds, and hardly ever looked for.
    private bool TryLeaveOut(Type declared, HashSet<Type> leftOut)
    {
        JsonTypeInfo info = InfoOf(declared);
        JsonTypeInfo[] values = info.Kind is JsonTypeInfoKind.Enumerable or JsonTypeInfoKind.Dictionary
            ? [.. new[] { info.KeyType, info.ElementType }.OfType<Type>().Select(InfoOf)]
            : [info];
        if (!values.All(static value => value.Kind == JsonTypeInfoKind.None && (value.Type.IsValueType || value.Type == typeof(string))))
        {
            return false;
        }
        lock (leftOut)
        {
            leftOut.UnionWith(values.Append(info).Select(static left => left.Type));
        }
        return true;
    }

    // Apart from where it is asked for, so that only a value that is found costs a closure.
    private Func<string> PathOf(List<Step> path) => () => TextOf(path);

    /// <summary>The path of the first null in a list or a table that has no place for one, or null.</summary>
    public string? FindNullEntry(object record, Type type)
    {
        string? found = null;
        Walk(record, type, [], (value, itsType, path) =>
        {
            if (found is not null || value is IDefinitionReference)
            {
                return false;
            }
            JsonTypeInfo info = InfoOf(itsType);
            if (info.ElementType is { } element && InfoOf(element).Kind == JsonTypeInfoKind.None && element.IsValueType)
            {
                return false;
            }
            if (FindNullIn(value, info) is { } step && !(path.Count > 0 && path[^1].Member is { } member && _allowNull.GetOrAdd(member, AllowsNullEntries)))
            {
                found = TextOf([.. path, step]);
            }
            return found is null;
        }, _containers ??= new Interest(this, declared => InfoOf(declared).Kind != JsonTypeInfoKind.None));
        return found;
    }

    private static Step? FindNullIn(object value, JsonTypeInfo info)
    {
        if (info.Kind == JsonTypeInfoKind.Dictionary)
        {
            // Its own enumerator, since one for all kinds of collection boxes each entry.
            IDictionaryEnumerator entry = ((IDictionary)value).GetEnumerator();
            while (entry.MoveNext())
            {
                if (entry.Value is null)
                {
                    return new Step(Key: entry.Key, KeyType: info.KeyType);
                }
            }
        }
        else if (info.Kind == JsonTypeInfoKind.Enumerable)
        {
            int index = 0;
            foreach (object? element in (IEnumerable)value)
            {
                if (element is null)
                {
                    return new Step(Index: index);
                }
                index++;
            }
        }
        return null;
    }

    private static bool AllowsNullEntries(JsonPropertyInfo member)
    {
        NullabilityInfoContext context = new();
        NullabilityInfo? of = member.AttributeProvider switch
        {
            PropertyInfo property => context.Create(property),
            FieldInfo field => context.Create(field),
            _ => null,
        };
        return (of?.ElementType ?? of?.GenericTypeArguments.LastOrDefault())?.ReadState != NullabilityState.NotNull;
    }

    private void Visit(object? value, Type type, List<Step> path, Action<IDefinitionReference, Func<string>> found) =>
        Walk(value, type, path, (one, itsType, here) =>
        {
            if (one is IDefinitionReference reference)
            {
                found(reference, PathOf(here));
                return false;
            }
            if (KindsIn(itsType).Count == 0)
            {
                return false;
            }
            if (one is IHoldsReferences holder)
            {
                foreach (IDefinitionReference inside in holder.References)
                {
                    found(inside, PathOf(here));
                }
                return false;
            }
            if (one is IHoldsFormulas given)
            {
                foreach (IDefinitionReference inside in given.Formulas.SelectMany(static formula => formula.References))
                {
                    found(inside, PathOf(here));
                }
                return false;
            }
            return true;
        }, _references ??= new Interest(this, MayRefer));

    private bool MayRefer(Type type) =>
        KindsIn(type).Count > 0 || typeof(IDefinitionReference).IsAssignableFrom(type) || type.IsAssignableFrom(typeof(IDefinitionReference));

    // Goes into a value as long as enter says so, and to what is in it where its declared type is of interest. What was entered is left once.
    private void Walk(object? value, Type type, List<Step> path, Func<object, Type, List<Step>, bool> enter, Interest interest, Action? leave = null)
    {
        if (value is null || !enter(value, type, path))
        {
            return;
        }
        JsonTypeInfo info = InfoOf(type);
        switch (info.Kind)
        {
            case JsonTypeInfoKind.Object:
                foreach (JsonPropertyInfo member in interest.MembersOf(value.GetType()))
                {
                    path.Add(new Step(member));
                    Walk(member.Get!(value), member.PropertyType, path, enter, interest, leave);
                    path.RemoveAt(path.Count - 1);
                }
                break;
            case JsonTypeInfoKind.Enumerable when interest.Has(info.ElementType!):
                if (value is IList list)
                {
                    for (int index = 0; index < list.Count; index++)
                    {
                        path.Add(new Step(Index: index));
                        Walk(list[index], info.ElementType!, path, enter, interest, leave);
                        path.RemoveAt(path.Count - 1);
                    }
                    break;
                }
                // A set leaves out what is repeated, so a place in it is not the place in the list that was read.
                foreach (object? element in (IEnumerable)value)
                {
                    Walk(element, info.ElementType!, path, enter, interest, leave);
                }
                break;
            case JsonTypeInfoKind.Dictionary when interest.Has(info.KeyType!) || interest.Has(info.ElementType!):
                IDictionaryEnumerator entry = ((IDictionary)value).GetEnumerator();
                while (entry.MoveNext())
                {
                    path.Add(new Step(Key: entry.Key, KeyType: info.KeyType));
                    if (interest.Has(info.KeyType!))
                    {
                        Walk(entry.Key, info.KeyType!, path, enter, interest, leave);
                    }
                    if (interest.Has(info.ElementType!))
                    {
                        Walk(entry.Value, info.ElementType!, path, enter, interest, leave);
                    }
                    path.RemoveAt(path.Count - 1);
                }
                break;
        }
        leave?.Invoke();
    }

    private HashSet<Type> FindKinds(Type root)
    {
        HashSet<Type> kinds = [];
        HashSet<Type> seen = [root];
        Queue<Type> waiting = new(seen);
        while (waiting.TryDequeue(out Type? type))
        {
            if (type.IsGenericType && type.GetGenericTypeDefinition() == typeof(DefinitionReference<>))
            {
                kinds.Add(type.GetGenericArguments()[0]);
                continue;
            }
            JsonTypeInfo info = InfoOf(type);
            if (info.Converter is IReadsReferences converter)
            {
                kinds.UnionWith(converter.Kinds);
                continue;
            }
            if (typeof(IHoldsFormulas).IsAssignableFrom(type))
            {
                if (seen.Add(typeof(Formula)))
                {
                    waiting.Enqueue(typeof(Formula));
                }
                continue;
            }
            RefuseWhatIsHidden(type, info);
            List<Type?> inside = [info.KeyType, info.ElementType];
            if (info.Kind == JsonTypeInfoKind.Object)
            {
                inside.AddRange(MembersOf(type).Select(member => member.PropertyType));
                inside.AddRange(info.PolymorphismOptions?.DerivedTypes.Select(derived => derived.DerivedType) ?? []);
            }
            foreach (Type next in inside.OfType<Type>().Where(seen.Add))
            {
                waiting.Enqueue(next);
            }
        }
        return kinds;
    }

    // What a converter of the game reads is not looked into, so a reference in it would never get its definition and throw in play.
    private static void RefuseWhatIsHidden(Type type, JsonTypeInfo info)
    {
        if (info.Kind == JsonTypeInfoKind.None && IsOfTheGame(info.Converter) && HoldsReference(type, []))
        {
            throw Hidden(type, info.Converter);
        }
        if (info.Kind == JsonTypeInfoKind.Object
            && info.Properties.FirstOrDefault(static member => member.CustomConverter is { } own and not (IReadsElements or IReadsReferences) && IsOfTheGame(own)
                && !typeof(IHoldsFormulas).IsAssignableFrom(member.PropertyType) && HoldsReference(member.PropertyType, [])) is { } hiding)
        {
            throw Hidden(hiding.PropertyType, hiding.CustomConverter!);
        }
    }

    private static InvalidOperationException Hidden(Type type, JsonConverter converter) => new(
        $"{converter.GetType().Name} reads a {type.Name}, which can hold a reference or a formula that nobody would find. Let JSON read the record itself, with a {nameof(ShortFormAttribute)} if a value alone may stand for it, or let it be an {nameof(IHoldsFormulas)}.");

    private static bool IsOfTheGame(JsonConverter converter) => converter.GetType().Assembly != typeof(JsonSerializer).Assembly;

    private static bool HoldsReference(Type type, HashSet<Type> seen)
    {
        type = Nullable.GetUnderlyingType(type) ?? type;
        return typeof(IDefinitionReference).IsAssignableFrom(type) || typeof(IHoldsReferences).IsAssignableFrom(type)
            || (seen.Add(type) && ((type.GetElementType() is { } element && HoldsReference(element, seen))
                || type.GetGenericArguments().Any(inside => HoldsReference(inside, seen))
                || (type.Assembly != typeof(object).Assembly
                    && type.GetProperties(BindingFlags.Instance | BindingFlags.Public).Any(member => HoldsReference(member.PropertyType, seen)))));
    }

    // The options check a type each time.
    private JsonTypeInfo InfoOf(Type type) => _infos.TryGetValue(type, out JsonTypeInfo? known) ? known
        : _infos.GetOrAdd(type, ContentReader.InfoOf(options, Nullable.GetUnderlyingType(type) ?? type));

    private JsonPropertyInfo[] MembersOf(Type type) =>
        _filled.TryGetValue(type, out JsonPropertyInfo[]? known) ? known : _filled.GetOrAdd(type, [.. InfoOf(type).Properties.Where(IsFilled)]);

    // A member that is worked out from others has a getter alone.
    private static bool IsFilled(JsonPropertyInfo member) =>
        member.Get is not null && member.CustomConverter is null or IReadsElements
            && (member.Set is not null || member.AssociatedParameter is not null);

    /// <summary>The JSON path that the steps lead to.</summary>
    public string TextOf(List<Step> path)
    {
        StringBuilder text = new("$");
        foreach (Step step in path)
        {
            string? name = step.Key is null
                ? step.Member?.Name
                : JsonSerializer.SerializeToNode(step.Key, step.KeyType!, options)!.ToString();
            _ = name is null ? text.Append(CultureInfo.InvariantCulture, $"[{step.Index}]") : text.Append(StepOf(name));
        }
        return text.ToString();
    }

    /// <summary>The JSON path of a member of the value at a path.</summary>
    public static string PathOf(string path, string member) => path + StepOf(member);

    private static string StepOf(string name) => name.AsSpan().ContainsAny(Special) ? $"['{name}']" : $".{name}";

    /// <summary>What a walk goes into, by its declared type. A person has dozens of members, of which most are of no interest, and there are
    /// thousands of them.</summary>
    private sealed class Interest(ReferenceWalk walk, Func<Type, bool> has)
    {
        private readonly ConcurrentDictionary<Type, bool> _has = [];
        private readonly ConcurrentDictionary<Type, JsonPropertyInfo[]> _members = [];

        public bool Has(Type type) => _has.TryGetValue(type, out bool known) ? known : _has.GetOrAdd(type, has);

        public JsonPropertyInfo[] MembersOf(Type type) => _members.TryGetValue(type, out JsonPropertyInfo[]? known) ? known
            : _members.GetOrAdd(type, [.. walk.MembersOf(type).Where(member => Has(member.PropertyType))]);
    }

    // A member, a key or an index.
    internal readonly record struct Step(JsonPropertyInfo? Member = null, object? Key = null, Type? KeyType = null, int Index = 0);
}
