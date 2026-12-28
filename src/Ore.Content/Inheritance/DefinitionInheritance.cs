// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Buffers;
using System.Runtime.ExceptionServices;
using System.Text.Json;

namespace Ore.Content.Inheritance;

/// <summary>
/// Reads definitions that may inherit. An entry names its parent in <c>inherits</c>, and its values are laid over the
/// parent's as JSON Merge Patch (RFC 7396) lays a patch over a document: objects merge member by member, null removes a
/// member, and anything else replaces it, lists included. A member chosen to be replaced whole is taken as written.
/// Several parents are laid in their order, each definition above them once and before all that inherit from it.
/// </summary>
internal sealed class DefinitionInheritance(ContentReader reader, MergeMarks marks)
{
    public const string IdMember = "id";
    public const string ParentMember = "inherits";
    public const string FormerIdsMember = "formerIds";

    private readonly ArrayBufferWriter<byte> _written = new();

    /// <param name="Record">The record, or null when there is none.</param>
    /// <param name="Problem">Why the values do not fit the record.</param>
    /// <param name="Error">An error in the program, to be thrown when it is the definition's turn.</param>
    private readonly record struct Outcome<T>(T? Record, ContentProblem? Problem, ExceptionDispatchInfo? Error)
        where T : class;

    /// <summary>The definitions that could be read, none of them below one that could not. Everything wrong is added to
    /// <paramref name="problems"/>.</summary>
    /// <param name="entries">The entries of the folder.</param>
    /// <param name="layers">What is laid over some of them, each as a definition of its own.</param>
    /// <param name="declared">Gets the id of every entry that has one, also of those that could not be read.</param>
    /// <param name="problems">Gets what is wrong.</param>
    public List<(T Definition, DefinitionSource Source)> Read<T>(
        IReadOnlyList<ContentEntry> entries, IReadOnlyList<DefinitionLayer> layers, ISet<DefinitionId> declared, List<ContentProblem> problems)
        where T : class, IDefinition
    {
        List<(T, DefinitionSource)> definitions = [];
        Dictionary<DefinitionId, Declaration> byId = [];
        HashSet<(DefinitionSource, string)> reported = [];
        List<Declaration> declarations = Declare<T>(entries, byId, problems);
        foreach (DefinitionLayer layer in layers)
        {
            Declaration declaration = new(new DefinitionSource(layer.Entry, layer.Id) { Marks = marks }, marks.WriteOut(layer.Values, _written), layer.Parents) { IsLayer = true };
            if (declaration.ParentIds.All(byId.ContainsKey) && byId.TryAdd(layer.Id, declaration))
            {
                declarations.Add(declaration);
            }
        }
        List<Declaration> ordered = Order(declarations, byId, problems);
        // The folder of a layer reports for the entry itself where its parents disagree.
        foreach (Declaration declaration in ordered.Where(static one => !one.IsLayer))
        {
            DeclarationConflicts.Find(declaration, marks, problems);
        }
        Outcome<T>[] outcomes = BuildAll<T>(ordered);

        // A fault is reported for the first definition that shows it, so this goes in order.
        for (int index = 0; index < outcomes.Length; index++)
        {
            Declaration next = ordered[index];
            T? definition = Accept(next, outcomes[index], reported, problems);
            next.Failed = definition is null || next.Parents.Exists(static parent => parent.Failed);
            if (definition is not null && next.Source.Id is null)
            {
                problems.Add(next.Source.Entry.Problem(ContentErrors.Invalid, "The definition has no id."));
            }
            else if (!next.Failed)
            {
                definitions.Add((definition!, next.Source));
            }
        }
        declared.UnionWith(byId.Keys);
        return definitions;
    }

    // The declarations that can be read, each after its parents.
    private static List<Declaration> Order(
        List<Declaration> declarations, Dictionary<DefinitionId, Declaration> byId, List<ContentProblem> problems)
    {
        List<Declaration> ordered = new(declarations.Count);
        Stack<Declaration> chain = [];
        foreach (Declaration declaration in declarations)
        {
            if (declaration.State == DeclarationState.Waiting)
            {
                declaration.State = DeclarationState.Walking;
                chain.Push(declaration);
            }
            while (chain.TryPeek(out Declaration? next))
            {
                if (next.Parents.Count < next.ParentIds.Count && !next.IsLost)
                {
                    Climb(next, byId, chain, problems);
                    continue;
                }
                chain.Pop();
                if (next.IsLost || next.Parents.Exists(static parent => parent.State == DeclarationState.Broken))
                {
                    next.State = DeclarationState.Broken;
                    continue;
                }
                next.State = DeclarationState.Read;
                Place(next);
                ordered.Add(next);
            }
        }
        return ordered;
    }

    // Finds the next parent, and puts it on the chain if it is not read yet.
    private static void Climb(
        Declaration current, Dictionary<DefinitionId, Declaration> byId, Stack<Declaration> chain, List<ContentProblem> problems)
    {
        DefinitionId parentId = current.ParentIds[current.Parents.Count];
        if (!byId.TryGetValue(parentId, out Declaration? parent))
        {
            current.IsLost = true;
            problems.Add(current.Source.Entry.Problem(
                ContentErrors.UnknownParent, $"No definition has the id '{parentId}'.", $"$.{ParentMember}"));
            return;
        }
        current.Parents.Add(parent);
        if (parent.State == DeclarationState.Walking)
        {
            current.IsLost = true;
            IEnumerable<Declaration> cycle =
                chain.TakeWhile(member => member != parent).Append(parent).Reverse().Append(parent);
            problems.Add(parent.Source.Entry.Problem(
                ContentErrors.Cycle,
                $"The parents form a cycle: {string.Join(", ", cycle.Select(member => member.Source.Id))}.",
                $"$.{ParentMember}"));
        }
        else if (parent.State == DeclarationState.Waiting)
        {
            parent.State = DeclarationState.Walking;
            chain.Push(parent);
        }
    }

    private static void Place(Declaration declaration)
    {
        List<Declaration> above = [];
        HashSet<Declaration> placed = [];
        foreach (Declaration parent in declaration.Parents)
        {
            above.AddRange(parent.Above.Append(parent).Where(placed.Add));
            declaration.Depth = Math.Max(declaration.Depth, parent.Depth + 1);
        }
        if (above.Count > 0)
        {
            declaration.Parents[0].IsParent = true;
        }
        declaration.Above = above;
        declaration.Source.Parents = declaration.Parents.Select(static parent => parent.Source).ToArray();
        declaration.Source.Above = above.Select(static one => one.Source).ToArray();
    }

    // A definition needs the values of its parent, so those with as many parents above them are read at the same time.
    private Outcome<T>[] BuildAll<T>(List<Declaration> ordered)
        where T : class
    {
        var outcomes = new Outcome<T>[ordered.Count];
        foreach (IGrouping<int, int> level in Enumerable.Range(0, ordered.Count)
            .GroupBy(index => ordered[index].Depth)
            .OrderBy(level => level.Key))
        {
            int[] indices = [.. level];
#pragma warning disable RS0030 // Content loads before any step, and each index is written once and read in order afterwards.
            Parallel.For(
                0,
                indices.Length,
                () => new MergeBuffer(),
                (at, _, buffer) =>
                {
                    outcomes[indices[at]] = Build<T>(ordered[indices[at]], buffer);
                    return buffer;
                },
                buffer => buffer.Dispose());
#pragma warning restore RS0030
        }
        return outcomes;
    }

    private Outcome<T> Build<T>(Declaration declaration, MergeBuffer buffer)
        where T : class
    {
        ContentEntry entry = declaration.Source.Entry;
        try
        {
            if (declaration.IsWholeEntry)
            {
                List<ContentProblem> problems = [];
                T? record = reader.ReadEntry<T>(declaration.Written, problems);
                return new(record, problems.SingleOrDefault(), null);
            }
            Declaration? first = declaration.Parents.FirstOrDefault();
            JsonElement inherited = first?.Values ?? JsonElement.Parse("{}");
            OtherCase? otherCase = null;
            foreach (Declaration layer in declaration.Above.Skip(first is null ? 0 : first.Above.Count + 1))
            {
                JsonElement before = inherited;
                inherited = JsonElement.Parse(buffer.Merge(inherited, layer.Body, marks), ContentReader.DocumentOptions);
                otherCase ??= buffer.MayDifferInCase ? MergeBuffer.FindOtherCase(before, layer.Body, marks, "$") : null;
            }
            ReadOnlySpan<byte> values = buffer.Merge(inherited, declaration.Body, marks);
            if (declaration.IsParent)
            {
                declaration.Values = JsonElement.Parse(values, ContentReader.DocumentOptions);
            }
            otherCase ??= buffer.MayDifferInCase ? MergeBuffer.FindOtherCase(inherited, declaration.Body, marks, "$") : null;
            if (otherCase is { } found)
            {
                string message = $"'{found.Name}' is written '{found.OtherName}' in '{declaration.Source.WriterOf(found.OtherAt)?.Id}'. Write it the same.";
                return new(null, entry.Problem(ContentErrors.Invalid, message) with { JsonPath = found.At }, null);
            }
            return new(reader.Read<T>(values, entry.Path), null, null);
        }
        catch (ContentException error)
        {
            return new(null, error.Problem, null);
        }
        catch (Exception error)
        {
            return new(null, null, ExceptionDispatchInfo.Capture(error));
        }
    }

    private List<Declaration> Declare<T>(
        IReadOnlyList<ContentEntry> entries, Dictionary<DefinitionId, Declaration> byId, List<ContentProblem> problems)
        where T : class
    {
        List<Declaration> declarations = [];
        var bodies = new (JsonElement Body, JsonElement? Written, Exception? Error)[entries.Count];
#pragma warning disable RS0030 // Content loads before any step, and each index is written once and read in order afterwards.
        Parallel.For(
            0,
            bodies.Length,
            static () => new ArrayBufferWriter<byte>(),
            (index, _, buffer) =>
            {
                bodies[index] = Parse(entries[index], buffer);
                return buffer;
            },
            static _ => { });
#pragma warning restore RS0030
        for (int index = 0; index < bodies.Length; index++)
        {
            ContentEntry entry = entries[index];
            if (DeclarationOf<T>(entry, bodies[index].Body, bodies[index].Written, bodies[index].Error, problems) is not { } declaration)
            {
                continue;
            }
            if (declaration.Source.Id is { } id && !byId.TryAdd(id, declaration))
            {
                ContentEntry first = byId[id].Source.Entry;
                problems.Add(entry.Problem(
                    ContentErrors.Duplicate,
                    $"The id '{id}' is already used in {first.Path}, line {first.Start.Line + 1}."));
                continue;
            }
            declarations.Add(declaration);
        }
        return declarations;
    }

    // Without what is written out if that fails, so that it is done again and fails when it is the entry's turn.
    private (JsonElement Body, JsonElement? Written, Exception? Error) Parse(ContentEntry entry, ArrayBufferWriter<byte> buffer)
    {
        JsonElement body;
        try
        {
            body = ContentReader.BodyOf(entry);
        }
        catch (Exception error)
        {
            return (default, null, error);
        }
        try
        {
            return (body, marks.WriteOut(body, buffer), null);
        }
        catch (Exception)
        {
            return (body, null, null);
        }
    }

    // A declaration that is wrong keeps its id, so that what inherits from it is not told that its parent is unknown.
    private Declaration? DeclarationOf<T>(
        ContentEntry entry, JsonElement body, JsonElement? written, Exception? error, List<ContentProblem> problems)
        where T : class
    {
        if (error is JsonException repeated)
        {
            using JsonDocument document = JsonDocument.Parse(entry.Text, ContentReader.DocumentOptions);
            JsonElement root = document.RootElement;
            bool isObject = root.ValueKind == JsonValueKind.Object;
            bool hasMore = isObject && (root.TryGetProperty(ParentMember, out _) || root.TryGetProperty(FormerIdsMember, out _));
            // Reading the record gives the place of the member, but a record refuses `inherits` and `formerIds` first.
            if (hasMore || reader.ReadEntry<T>(entry, problems) is not null)
            {
                problems.Add(entry.Problem(ContentErrors.Invalid, repeated.Message));
            }
            JsonElement id = default;
            bool isNamed =
                isObject && root.TryGetProperty(IdMember, out id) && id.ValueKind == JsonValueKind.String;
            return new Declaration(new DefinitionSource(entry, IdOf(isNamed ? id.GetString() : null)), default, [])
            {
                State = DeclarationState.Broken,
            };
        }
        if (error is not null)
        {
            ExceptionDispatchInfo.Throw(error);
        }
        if (body.ValueKind != JsonValueKind.Object)
        {
            reader.ReadEntry<T>(entry, problems);
            return null;
        }
        ContentEntry record = entry;
        List<DefinitionId>? formerIds = [];
        if (body.TryGetProperty(FormerIdsMember, out JsonElement former))
        {
            formerIds = former.ValueKind == JsonValueKind.Array ? IdsIn(former) : null;
            if (formerIds is null)
            {
                problems.Add(entry.Problem(ContentErrors.Invalid, "The former ids are a list of different ids.", $"$.{FormerIdsMember}"));
            }
            record = entry.Without(FormerIdsMember);
            body = ContentReader.BodyOf(record);
            written = null;
        }
        DefinitionSource source = new(entry, IdIn(body, IdMember)) { FormerIds = formerIds ?? [], Marks = marks };
        IReadOnlyList<DefinitionId>? parents = ParentsOf(body);
        if (parents is null)
        {
            problems.Add(entry.Problem(
                ContentErrors.Invalid, "A parent is named by its id, and several by a list of different ids.", $"$.{ParentMember}"));
        }
        return new Declaration(source, written ?? marks.WriteOut(body, _written), parents ?? [])
        {
            State = parents is null ? DeclarationState.Broken : DeclarationState.Waiting,
            Written = record,
        };
    }

    // Null if they are not written as they should be.
    internal static List<DefinitionId>? ParentsOf(JsonElement body) => body.TryGetProperty(ParentMember, out JsonElement written) ? IdsIn(written) : [];

    private static List<DefinitionId>? IdsIn(JsonElement written)
    {
        List<DefinitionId> ids = [];
        foreach (JsonElement one in written.ValueKind == JsonValueKind.Array ? [.. written.EnumerateArray()] : (JsonElement[])[written])
        {
            if (one.ValueKind != JsonValueKind.String || IdOf(one.GetString()) is not { } id || ids.Contains(id))
            {
                return null;
            }
            ids.Add(id);
        }
        return ids.Count > 0 ? ids : null;
    }

    /// <summary>The id of an entry, if it has one that can be read.</summary>
    public static bool TryReadId(ContentEntry entry, out DefinitionId id)
    {
        id = default;
        try
        {
            JsonElement body = ContentReader.BodyOf(entry);
            DefinitionId? found = body.ValueKind == JsonValueKind.Object ? IdIn(body, IdMember) : null;
            id = found.GetValueOrDefault();
            return found is not null;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    /// <summary>The id that a member names, or null if it is not one.</summary>
    public static DefinitionId? IdIn(JsonElement body, string member) => IdOf(TextOf(body, member));

    private static string? TextOf(JsonElement body, string member) =>
        body.TryGetProperty(member, out JsonElement value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;

    // An id that is not usable is null here, and reading the record then says what is wrong with it.
    private static DefinitionId? IdOf(string? text) => DefinitionId.TryCreate(text, out DefinitionId id) ? id : null;

    // The record, or null after its problem was added, unless that is reported already.
    private static T? Accept<T>(
        Declaration declaration, Outcome<T> outcome, HashSet<(DefinitionSource, string)> reported,
        List<ContentProblem> problems)
        where T : class
    {
        outcome.Error?.Throw();
        if (outcome.Problem is not { } problem)
        {
            return outcome.Record;
        }
        ContentEntry entry = declaration.Source.Entry;
        string at = problem.JsonPath!;
        if (declaration.IsWholeEntry)
        {
            problems.Add(problem);
            declaration.Fault = "$" + at[entry.JsonPath.Length..];
            reported.Add((declaration.Source, declaration.Fault));
            return null;
        }
        declaration.Fault = at;
        NearestValue own = entry.Nearest(at);
        // A parent failed there too, and this entry wrote nothing there or only added to an object, such as one
        // that lacks a member. The fault is the parent's.
        if (declaration.Parents.Exists(parent => parent.Fault == at) && (own.Path != at || own.IsObject))
        {
            return null;
        }
        (DefinitionSource source, string part) = OriginOf(declaration, at);
        if (reported.Add((source, at)))
        {
            string inherited = part != at && source.WriterOf(at) is { } writer && writer != source
                ? $" The value is inherited from '{writer.Id}'."
                : "";
            problems.Add(source.Entry.Problem(ContentErrors.Invalid, problem.Message + inherited, part));
        }
        return null;
    }

    // Where a fault came in. A parent that could be read is not at fault, so only the definitions below the nearest one
    // that could are looked at: the one that wrote the value or, when the value is from above them, the one that wrote
    // the most of the way to it and so made it unfit. The first to do so counts.
    private static (DefinitionSource Source, string Part) OriginOf(Declaration declaration, string at)
    {
        (DefinitionSource Source, string Part) origin = (declaration.Source, "");
        HashSet<Declaration> looked = [declaration];
        foreach (Declaration next in declaration.Above.Append(declaration).Reverse().Where(looked.Contains))
        {
            looked.UnionWith(next.Parents.Where(static parent => parent.Fault is not null));
            string part = next.Source.Entry.Nearest(at).Path;
            if (part == at)
            {
                return (next.Source, at);
            }
            if (part.Length >= origin.Part.Length)
            {
                origin = (next.Source, part);
            }
        }
        return origin;
    }
}
