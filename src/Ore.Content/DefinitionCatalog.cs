// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using Ore.Content.Catalogs;
using Ore.Content.Inheritance;

namespace Ore.Content;

/// <summary>The definitions of one kind, found by id.</summary>
public sealed class DefinitionCatalog<T> : ICatalogEntry, IDefinitionSet
    where T : class, IDefinition
{
    private readonly ContentCatalog _catalog;
    private readonly string _folder;
    private readonly bool _optional;
    private readonly IReadOnlyList<string> _replacedWhole;
    private readonly Func<T, IEnumerable<DefinitionFault>>? _check;
    private readonly Dictionary<DefinitionId, T> _byId = [];
    private readonly Dictionary<DefinitionId, IReadOnlyList<DefinitionId>> _parents = [];
    private readonly Dictionary<DefinitionId, string> _paths = [];
    private Dictionary<DefinitionId, DefinitionSource> _sources = [];
    private readonly HashSet<DefinitionId> _declared = [];
    private readonly Dictionary<DefinitionId, DefinitionId> _former = [];
    private readonly List<(string Folder, string Parent, string Member)> _layers = [];
    private List<(T Definition, DefinitionSource Source)> _read = [];
    private IReadOnlyList<T>? _all;
    private bool _isComplete;

    internal DefinitionCatalog(
        ContentCatalog catalog, string folder, bool optional, IReadOnlyList<string> replacedWhole, Func<T, IEnumerable<DefinitionFault>>? check)
    {
        _catalog = catalog;
        _folder = folder;
        _optional = optional;
        _replacedWhole = replacedWhole;
        _check = check;
    }

    /// <summary>Every definition, in the order of their ids.</summary>
    /// <exception cref="InvalidOperationException">The catalog is not loaded.</exception>
    public IReadOnlyList<T> All => _all ?? throw NotLoaded();

    Type ICatalogEntry.RecordType => typeof(T);

    IEnumerable<(object Record, DefinitionSource Source)> ICatalogEntry.Kept => _byId.Select(one => ((object)one.Value, _sources[one.Key]));

    void ICatalogEntry.ForgetSources() => (_sources, _read) = ([], []);

    Type IDefinitionSet.Kind => typeof(T);

    string IDefinitionSet.Folder => _folder;

    /// <summary>Whether everything in the folder could be read.</summary>
    internal bool HasAll => _isComplete && _declared.All(_byId.ContainsKey);

    /// <exception cref="KeyNotFoundException">No definition has the id.</exception>
    public T this[DefinitionId id] => TryGet(id, out T? definition)
        ? definition
        : throw new KeyNotFoundException($"The folder '{_folder}' has no definition with the id '{id}'.");

    /// <exception cref="InvalidOperationException">The catalog is not loaded.</exception>
    public bool TryGet(DefinitionId id, [NotNullWhen(true)] out T? definition) =>
        _all is null ? throw NotLoaded() : _byId.TryGetValue(id, out definition);

    /// <summary>The id of today for one from a save: that of the definition which has it among its former ids, or else the same id. An id that a
    /// definition has today stays as it is.</summary>
    /// <exception cref="InvalidOperationException">The catalog is not loaded.</exception>
    public DefinitionId CurrentIdOf(DefinitionId saved) => !TryGet(saved, out _) && _former.TryGetValue(saved, out DefinitionId current) ? current : saved;

    /// <summary>Entries from a save, each under the id of today as in <see cref="CurrentIdOf"/>. If entries under several ids become those of one
    /// definition, only those under its present id are kept, or without any those under the former id that comes first.</summary>
    /// <param name="entries">The entries. Several may have the same id.</param>
    /// <param name="idOf">The id of an entry.</param>
    /// <param name="withId">An entry under another id.</param>
    /// <exception cref="InvalidOperationException">The catalog is not loaded.</exception>
    public IReadOnlyList<TEntry> WithCurrentIds<TEntry>(
        IReadOnlyList<TEntry> entries, Func<TEntry, DefinitionId> idOf, Func<TEntry, DefinitionId, TEntry> withId)
    {
        ArgumentNullException.ThrowIfNull(entries);
        ArgumentNullException.ThrowIfNull(idOf);
        ArgumentNullException.ThrowIfNull(withId);
        Dictionary<DefinitionId, DefinitionId> kept = [];
        foreach (DefinitionId saved in entries.Select(idOf))
        {
            DefinitionId current = CurrentIdOf(saved);
            if (current == saved || !kept.ContainsKey(current))
            {
                kept[current] = saved;
            }
        }
        List<TEntry> all = [];
        foreach (TEntry entry in entries)
        {
            DefinitionId saved = idOf(entry);
            DefinitionId current = CurrentIdOf(saved);
            if (kept[current] == saved)
            {
                all.Add(current == saved ? entry : withId(entry, current));
            }
        }
        return all;
    }

    /// <summary>The ids of the definitions that a definition names as its parents, in their order.</summary>
    /// <exception cref="KeyNotFoundException">No definition has the id.</exception>
    public IReadOnlyList<DefinitionId> ParentsOf(DefinitionId id) => _parents.TryGetValue(id, out IReadOnlyList<DefinitionId>? parents)
        ? parents
        : throw new KeyNotFoundException($"The folder '{_folder}' has no definition with the id '{id}'.");

    /// <summary>The file that a definition is in.</summary>
    /// <exception cref="KeyNotFoundException">No definition has the id.</exception>
    public string PathOf(DefinitionId id) => _paths.TryGetValue(id, out string? path) ? path
        : throw new KeyNotFoundException($"The folder '{_folder}' has no definition with the id '{id}'.");

    /// <summary>Lets the entries of another folder change one member of a definition: what an entry has there is laid over the definition that
    /// it names, as with <c>inherits</c>. The definition itself stays as it is. An entry that names none has one with this member alone. What is wrong with that folder otherwise is not reported
    /// here.</summary>
    /// <param name="folder">The other folder.</param>
    /// <param name="parent">The member of its entries that names the definition.</param>
    /// <param name="member">The member that is changed.</param>
    /// <returns>Finds the changed definition by the id of the entry. It is null if the entry changes nothing.</returns>
    /// <exception cref="InvalidOperationException">The catalog is already loaded.</exception>
    public Func<DefinitionId, T?> AddLayers(string folder, string parent, string member)
    {
        ArgumentNullException.ThrowIfNull(folder);
        ArgumentNullException.ThrowIfNull(parent);
        ArgumentNullException.ThrowIfNull(member);
        if (_all is not null)
        {
            throw new InvalidOperationException($"The definitions in {_folder} are already loaded.");
        }
        folder = folder.TrimEnd('/');
        _layers.Add((folder, parent, member));
        return id => TryGet(LayerOf(folder, id), out T? changed) ? changed : null;
    }

    void ICatalogEntry.Load(List<ContentProblem> problems)
    {
        DefinitionInheritance inheritance = new(_catalog.Reader, FindMarks(_catalog.Reader));
        _byId.Clear();
        _parents.Clear();
        _paths.Clear();
        _sources.Clear();
        _declared.Clear();
        _former.Clear();
        int before = problems.Count;
        IReadOnlyList<ContentEntry> entries = _catalog.ReadEntries(_folder, _optional, problems);
        _isComplete = problems.Count == before;
        List<DefinitionLayer> layers = ReadLayers();
        _read = inheritance.Read<T>(entries, layers, _declared, problems);
        foreach ((T definition, DefinitionSource source) in _read)
        {
            DefinitionId id = source.Id!.Value;
            if (ContentSources.SourceOf(source.Entry.Path, _folder) is { } mod && !id.Value.StartsWith(mod + ":", StringComparison.OrdinalIgnoreCase))
            {
                problems.Add(source.Entry.Problem(ContentErrors.Invalid, $"The id '{id}' is in a file of '{mod}', so it has to begin with '{mod}:'.", "$.id"));
            }
            _byId.Add(id, definition);
            _paths.Add(id, source.Entry.Path);
            _sources.Add(id, source);
            _parents.Add(id, source.Parents.Select(static parent => parent.Id!.Value).ToArray());
            foreach (DefinitionId former in source.FormerIds.Where(former => !_former.TryAdd(former, id)))
            {
                problems.Add(source.Entry.Problem(
                    ContentErrors.Duplicate, $"The former id '{former}' is already one of '{_former[former]}'.", $"$.{DefinitionInheritance.FormerIdsMember}"));
            }
        }
        HashSet<DefinitionId> changed = [.. layers.Select(static layer => layer.Id)];
        _all = [.. _byId.Values.Where(definition => !changed.Contains(definition.Id)).OrderBy(definition => definition.Id.Value, StringComparer.OrdinalIgnoreCase)];
    }

    void ICatalogEntry.Resolve(List<ContentProblem> problems)
    {
        HashSet<(DefinitionSource, string, DefinitionId)> reported = [];
        foreach ((T definition, DefinitionSource source) in _read)
        {
            _catalog.Resolve(definition, source, reported, problems);
        }
        if (_check is null)
        {
            _read = [];
        }
    }

    void ICatalogEntry.CheckLoaded(List<ContentProblem> problems)
    {
        HashSet<(DefinitionSource, DefinitionFault)> reported = [];
        foreach ((T definition, DefinitionSource source) in _read)
        {
            using LoadReport.Scope? scope = _catalog.Report?.Enter(_check!.Method.Module.Assembly);
            foreach (DefinitionFault fault in _check!(definition))
            {
                DefinitionSource writer = source.WriterOf(fault.JsonPath) ?? source;
                if (reported.Add((writer, fault)))
                {
                    problems.Add(writer.Entry.Problem(ContentErrors.Invalid, fault.Message, fault.JsonPath));
                }
            }
        }
        _read = [];
    }

    bool IDefinitionSet.TryGet(DefinitionId id, [NotNullWhen(true)] out IDefinition? definition)
    {
        bool found = TryGet(id, out T? own);
        definition = own;
        return found;
    }

    bool IDefinitionSet.TryGetSaved(DefinitionId id, [NotNullWhen(true)] out IDefinition? definition) => ((IDefinitionSet)this).TryGet(CurrentIdOf(id), out definition);

    bool IDefinitionSet.IsExplained(DefinitionId id) => !_isComplete || _declared.Contains(id);

    // No entry of the folder itself is likely to have such an id, and one that has it goes first.
    private static DefinitionId LayerOf(string folder, DefinitionId id) =>
        new(id.Value.Insert(id.Value.IndexOf(':', StringComparison.Ordinal) + 1, folder + "/"));

    private List<DefinitionLayer> ReadLayers()
    {
        List<DefinitionLayer> layers = [];
        foreach ((string folder, string parent, string member) in _layers)
        {
            Dictionary<DefinitionId, (ContentEntry Entry, JsonElement Body)> bodies = [];
            foreach (ContentEntry entry in _catalog.ReadEntries(folder, optional: true, []))
            {
                if (TryReadBody(entry) is { } body && DefinitionInheritance.IdIn(body, DefinitionInheritance.IdMember) is { } id)
                {
                    bodies.TryAdd(id, (entry, body));
                }
            }
            Dictionary<(DefinitionId, DefinitionId?), DefinitionId?> made = [];
            foreach (DefinitionId id in bodies.Keys)
            {
                if (TryFindWhat(id, [], out DefinitionId? what))
                {
                    AddLayer(id, what);
                }
            }

            IEnumerable<DefinitionId> ParentsIn(JsonElement body) => (DefinitionInheritance.ParentsOf(body) ?? []).Where(bodies.ContainsKey);

            // What an entry is made from, or else what an entry that it inherits from is made from. False if what is written there is no id, which is
            // reported where the entry itself is read.
            bool TryFindWhat(DefinitionId id, HashSet<DefinitionId> seen, out DefinitionId? what)
            {
                what = null;
                JsonElement body = bodies[id].Body;
                if (body.TryGetProperty(parent, out JsonElement named))
                {
                    if (named.ValueKind == JsonValueKind.Null)
                    {
                        return true;
                    }
                    what = DefinitionInheritance.IdIn(body, parent);
                    return what is not null;
                }
                if (seen.Add(id))
                {
                    foreach (DefinitionId from in ParentsIn(body))
                    {
                        if (!TryFindWhat(from, seen, out what))
                        {
                            return false;
                        }
                        if (what is not null)
                        {
                            break;
                        }
                    }
                }
                return true;
            }

            // The layer of an entry over what it is made from. One that inherits is laid over the layers of its parents, so these come first. A parent
            // that is made from something else gets a layer of its own over this.
            DefinitionId? AddLayer(DefinitionId id, DefinitionId? what)
            {
                if (made.TryGetValue((id, what), out DefinitionId? known))
                {
                    return known;
                }
                made[(id, what)] = null;
                (ContentEntry entry, JsonElement body) = bodies[id];
                bool isChanged = body.TryGetProperty(member, out JsonElement values) && values.ValueKind != JsonValueKind.Null;
                List<DefinitionId> inherited = [.. ParentsIn(body).Select(from => AddLayer(from, what)).OfType<DefinitionId>()];
                if (!isChanged && inherited.Count == 0)
                {
                    return null;
                }
                DefinitionId layerId = TryFindWhat(id, [], out DefinitionId? own) && what == own ? LayerOf(folder, id)
                    : new($"{LayerOf(folder, id)}/on/{what?.Value.Replace(':', '/')}");
                Dictionary<string, object> changed = new() { [DefinitionInheritance.IdMember] = layerId.Value };
                if (isChanged)
                {
                    changed[member] = values;
                }
                if (inherited.Count == 0 && what is { } below)
                {
                    inherited.Add(below);
                }
                layers.Add(new(entry, layerId, inherited, JsonSerializer.SerializeToElement(changed)));
                return made[(id, what)] = layerId;
            }
        }
        return layers;
    }

    private static JsonElement? TryReadBody(ContentEntry entry)
    {
        try
        {
            JsonElement body = ContentReader.BodyOf(entry);
            return body.ValueKind == JsonValueKind.Object ? body : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private InvalidOperationException NotLoaded() => new($"The definitions in {_folder} are not loaded yet.");

    private MergeMarks FindMarks(ContentReader reader)
    {
        if (!reader.HasMember(typeof(T), DefinitionInheritance.IdMember) || reader.HasMember(typeof(T), DefinitionInheritance.ParentMember)
            || reader.HasMember(typeof(T), DefinitionInheritance.FormerIdsMember))
        {
            throw new InvalidOperationException($"{typeof(T).Name} needs a member 'id' and may have none called 'inherits' or 'formerIds'.");
        }
        MergeMarks marks = new();
        reader.AddMarks(marks, typeof(T));
        foreach (string path in _replacedWhole)
        {
            if (!reader.HasMember(typeof(T), path))
            {
                throw new InvalidOperationException($"{typeof(T).Name} has no member '{path}'.");
            }
            marks.At(path).Whole = true;
        }
        return marks;
    }
}
