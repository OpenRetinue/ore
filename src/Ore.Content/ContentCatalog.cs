// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using Ore.Content.Catalogs;
using Ore.Content.Inheritance;
using Ore.Content.References;

namespace Ore.Content;

/// <summary>
/// The content a game reads. The game registers each record, family of records and folder of definitions once, then
/// loads them together, so that every problem is found at once. A catalog shares nothing with another one.
/// </summary>
public sealed class ContentCatalog
{
    private readonly IContentFiles _files;
    private readonly Dictionary<Type, JsonPolymorphismOptions> _variants = [];
    private readonly List<JsonConverter> _converters = [];
    private readonly List<ICatalogEntry> _entries = [];
    private readonly HashSet<string> _paths = new(StringComparer.Ordinal);
    private readonly Dictionary<Type, IDefinitionSet> _referredTo = [];
    private ContentReader? _reader;
    private readonly List<(IDefinitionReference Reference, DefinitionSource Source, string Where)> _toCheck = [];
    private bool _isLoaded;

    internal LoadReport? Report { get; private set; }

    private bool _isLoading;
    private Dictionary<string, ReadFolder>? _readFolders;
    private ValueIndex? _index;
    private bool _hasForgotten;

    /// <summary>Makes its own reader, once all variants and converters are added.</summary>
    public ContentCatalog(IContentFiles files)
    {
        ArgumentNullException.ThrowIfNull(files);
        _files = files;
    }

    /// <summary>Reads with a reader that was made beforehand, so the variants and converters it needs are already in it.</summary>
    public ContentCatalog(IContentFiles files, ContentReader reader)
        : this(files)
    {
        ArgumentNullException.ThrowIfNull(reader);
        _reader = reader;
    }

    /// <summary>What reads the content. Nothing can be added to it once it was used.</summary>
    public ContentReader Reader => _reader ??= new ContentReader(_variants, _converters);

    /// <summary>Adds a record that can stand wherever content has a <typeparamref name="TBase"/>.</summary>
    /// <param name="name">What content calls it.</param>
    /// <param name="member">The member that holds this name. It is the same for all variants of a base.</param>
    /// <exception cref="ArgumentException">The base has another member, or has the name or the type already.</exception>
    /// <exception cref="InvalidOperationException">The reader is already in use.</exception>
    public void AddVariant<TBase, T>(string name, string member = "kind")
        where TBase : class
        where T : TBase
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        CheckThatReaderIsOpen();
        if (!_variants.TryGetValue(typeof(TBase), out JsonPolymorphismOptions? variants))
        {
            _variants.Add(typeof(TBase), variants = new JsonPolymorphismOptions { TypeDiscriminatorPropertyName = member });
        }
        if (variants.TypeDiscriminatorPropertyName != member)
        {
            throw new ArgumentException(
                $"The variants of {typeof(TBase).Name} are named in '{variants.TypeDiscriminatorPropertyName}', not in '{member}'.", nameof(member));
        }
        if (variants.DerivedTypes.Any(other => other.DerivedType == typeof(T) || name.Equals(other.TypeDiscriminator)))
        {
            throw new ArgumentException($"'{name}' or {typeof(T).Name} is already a variant of {typeof(TBase).Name}.", nameof(name));
        }
        variants.DerivedTypes.Add(new JsonDerivedType(typeof(T), name));
    }

    /// <summary>Adds all variants of a base at once.</summary>
    /// <exception cref="ArgumentException">The base has variants already.</exception>
    /// <exception cref="InvalidOperationException">The reader is already in use.</exception>
    public void AddVariants(Type baseType, JsonPolymorphismOptions variants)
    {
        ArgumentNullException.ThrowIfNull(baseType);
        ArgumentNullException.ThrowIfNull(variants);
        CheckThatReaderIsOpen();
        if (!_variants.TryAdd(baseType, variants))
        {
            throw new ArgumentException($"{baseType.Name} has variants already.", nameof(baseType));
        }
    }

    /// <summary>Adds a converter for a type that JSON has no form for.</summary>
    /// <exception cref="InvalidOperationException">The reader is already in use.</exception>
    public void AddConverter(JsonConverter converter)
    {
        ArgumentNullException.ThrowIfNull(converter);
        CheckThatReaderIsOpen();
        _converters.Add(converter);
    }

    /// <summary>Registers the record in the file at <paramref name="path"/>.</summary>
    /// <param name="path">The file.</param>
    /// <param name="optional">Whether the file may be absent.</param>
    public ContentRecord<T> AddRecord<T>(string path, bool optional = false)
        where T : class
    {
        Claim(path);
        return Add(new ContentRecord<T>(this, path, optional));
    }

    /// <summary>Registers many records of one kind, each in its own file.</summary>
    /// <param name="pathOf">The file of a name.</param>
    /// <param name="names">The names there are, asked for at each <see cref="CheckFamilies"/>.</param>
    /// <param name="optional">Whether a name's file may be absent.</param>
    public ContentRecordFamily<T> AddFamily<T>(
        Func<string, string> pathOf, Func<IEnumerable<string>> names, bool optional = false)
        where T : class
    {
        ArgumentNullException.ThrowIfNull(pathOf);
        ArgumentNullException.ThrowIfNull(names);
        return Add(new ContentRecordFamily<T>(this, pathOf, names, optional));
    }

    /// <summary>Registers the definitions in the <c>.json</c> files under <paramref name="folder"/>, each file a
    /// list.</summary>
    /// <param name="folder">The folder.</param>
    /// <param name="optional">Whether the folder may hold no such file.</param>
    /// <param name="replacedWhole">The members, such as <c>stats.skills</c>, whose object a definition takes as written
    /// instead of merging it with its parent's. In a path, <c>*</c> stands for every key of a table.</param>
    /// <param name="check">Finds what is wrong with a definition beyond its form. It is asked once everything is loaded and no other
    /// problem was found, so it can look at all content.</param>
    /// <exception cref="ArgumentException">The folder is already registered, or is inside another one or around it.</exception>
    public DefinitionCatalog<T> AddDefinitions<T>(
        string folder,
        bool optional = false,
        IEnumerable<string>? replacedWhole = null,
        Func<T, IEnumerable<DefinitionFault>>? check = null)
        where T : class, IDefinition
    {
        ArgumentNullException.ThrowIfNull(folder);
        folder = folder.TrimEnd('/');
        Claim(folder);
        return Add(new DefinitionCatalog<T>(this, folder, optional, [.. replacedWhole ?? []], check));
    }

    /// <summary>Lets formulas name what definitions have and nobody defines, such as the marks of things. A name that none of them has is a
    /// problem where it is read.</summary>
    /// <param name="definitions">Who has it.</param>
    /// <param name="find">What one of them has.</param>
    /// <param name="make">Stands for one name.</param>
    /// <param name="deny">What to say of a name that none of them has.</param>
    /// <param name="others">Names that are there besides.</param>
    public void AddNamesOf<TOwner, T>(
        DefinitionCatalog<TOwner> definitions, Func<TOwner, IEnumerable<DefinitionId>> find, Func<DefinitionId, T> make, Func<DefinitionId, string> deny,
        Func<IEnumerable<DefinitionId>>? others = null)
        where TOwner : class, IDefinition
        where T : class, IDefinition =>
        Add(new NamesOfDefinitions<T>(
            ((IDefinitionSet)definitions).Folder, () => definitions.HasAll, () => definitions.All.SelectMany(find).Concat(others?.Invoke() ?? []), make, deny));

    /// <summary>Lets formulas name what a record has, such as the stances of a game.</summary>
    /// <param name="record">Who has it.</param>
    /// <param name="find">What it has.</param>
    /// <param name="make">Stands for one name.</param>
    /// <param name="deny">What to say of a name that it does not have.</param>
    public void AddNamesOf<TOwner, T>(
        ContentRecord<TOwner> record, Func<TOwner, IEnumerable<DefinitionId>> find, Func<DefinitionId, T> make, Func<DefinitionId, string> deny)
        where TOwner : class
        where T : class, IDefinition =>
        Add(new NamesOfDefinitions<T>(record.Path, () => record.IsLoaded, () => record.IsLoaded && record.ValueOrDefault is { } owner ? find(owner) : [], make, deny));

    /// <summary>Lets formulas name what only the function that they ask can judge, such as a position that one thing has and another has not. Every name
    /// is taken, so the function needs a check.</summary>
    /// <param name="make">Stands for one name.</param>
    public void AddFreeNames<T>(Func<DefinitionId, T> make)
        where T : class, IDefinition
    {
        ArgumentNullException.ThrowIfNull(make);
        Add(new FreeNames<T>(make));
    }

    /// <summary>
    /// Reads every record and definition and returns every problem, ordered by path and then by place; none when all of
    /// it can be used. The members of a family are not read: see <see cref="CheckFamilies"/>.
    /// </summary>
    /// <remarks>A record that cannot be read gives one problem, so correcting it can bring up another. One that refers to
    /// a missing definition is kept, with a problem for each such reference. Loading again drops what was loaded before.
    /// To keep the current content until a new version has no problems, load that into a second catalog.</remarks>
    /// <param name="progress">Is told of each folder and record that is done, on the thread that loads.</param>
    /// <exception cref="InvalidOperationException">A record can refer to a kind of definition that is registered for several folders. A definition has no member <c>id</c>, or has one called <c>inherits</c> or <c>formerIds</c>, or lacks one that is to be replaced
    /// whole.</exception>
    public IReadOnlyList<ContentProblem> Load(IProgress<LoadProgress>? progress = null) => LoadWith(progress is null ? null : new LoadReport(progress));

    /// <summary>Does what <see cref="Load"/> does, as a part of a load that has begun before.</summary>
    /// <param name="report">Is told of each folder and record that is done.</param>
    /// <inheritdoc cref="Load" path="/exception"/>
    public IReadOnlyList<ContentProblem> LoadWith(LoadReport? report)
    {
        Report = report;
        _isLoaded = true;
        _index = null;
        _hasForgotten = false;
        _toCheck.Clear();
        FindReferredTo();
        List<ContentProblem> problems = [];
        _readFolders = [];
        try
        {
            ForEachEntry(LoadStage.Read, entry => entry.Load(problems));
        }
        finally
        {
            _readFolders = null;
        }
        _isLoading = true;
        try
        {
            ForEachEntry(LoadStage.Resolve, entry => entry.Resolve(problems));
        }
        finally
        {
            _isLoading = false;
            _index = null;
        }
        if (problems.Count == 0)
        {
            CheckReferences(problems);
            ForEachEntry(LoadStage.Check, entry => entry.CheckLoaded(problems));
        }
        _toCheck.Clear();
        problems.Sort(ContentProblem.ByPlace);
        return problems;
    }

    private void ForEachEntry(LoadStage stage, Action<ICatalogEntry> action)
    {
        Report?.Begin(stage, _entries.Count);
        for (int index = 0; index < _entries.Count; index++)
        {
            action(_entries[index]);
            Report?.Tell(index + 1);
        }
    }

    // What is asked of a definition that a formula names can look at all content, so it waits until everything is resolved.
    private void CheckReferences(List<ContentProblem> problems)
    {
        HashSet<(DefinitionSource, string, string)> reported = [];
        foreach ((IDefinitionReference reference, DefinitionSource source, string where) in _toCheck)
        {
            if (reference.FindFault() is { } fault)
            {
                DefinitionSource writer = source.WriterOf(where) ?? source;
                if (reported.Add((writer, where, fault)))
                {
                    problems.Add(writer.Entry.Problem(ContentErrors.Invalid, fault, where));
                }
            }
        }
    }

    /// <summary>
    /// Reads every member of every family and returns every problem, in the order of <see cref="Load"/>, which comes
    /// first. Nothing is kept. It is for tools and tests, since there may be many members.
    /// </summary>
    /// <exception cref="InvalidOperationException">A member holds a reference and the catalog is not loaded.</exception>
    public IReadOnlyList<ContentProblem> CheckFamilies()
    {
        List<ContentProblem> problems = [];
        foreach (ICatalogEntry entry in _entries)
        {
            entry.Check(problems);
        }
        problems.Sort(ContentProblem.ByPlace);
        return problems;
    }

    /// <summary>Gives the references in a record from elsewhere, such as a save, the definitions last loaded. One without is
    /// added to <paramref name="problems"/>.</summary>
    /// <param name="record">The record.</param>
    /// <param name="path">Where it came from, for messages.</param>
    /// <param name="problems">Gets every problem.</param>
    /// <exception cref="InvalidOperationException">It refers to a kind of definition that is registered for no folder, or
    /// for several.</exception>
    public void Resolve<T>(T record, string path, ICollection<ContentProblem> problems)
        where T : class =>
        Resolve(record, path, problems, isSaved: false);

    /// <summary>Does what <see cref="Resolve{T}(T, string, ICollection{ContentProblem})"/> does for a record from a save, in which a definition may
    /// have a former id. Such a reference gets the id of today.</summary>
    /// <inheritdoc cref="Resolve{T}(T, string, ICollection{ContentProblem})" path="/param"/>
    /// <returns>Whether a reference got another id. The keys of a table then have to be written and read again, since it holds them by their
    /// former ids.</returns>
    /// <inheritdoc cref="Resolve{T}(T, string, ICollection{ContentProblem})" path="/exception"/>
    public bool ResolveSaved<T>(T record, string path, ICollection<ContentProblem> problems)
        where T : class =>
        Resolve(record, path, problems, isSaved: true);

    private bool Resolve<T>(T record, string path, ICollection<ContentProblem> problems, bool isSaved)
        where T : class
    {
        ArgumentNullException.ThrowIfNull(record);
        ArgumentNullException.ThrowIfNull(problems);
        bool isRenamed = false;
        Reader.References.Visit(record, typeof(T), (reference, pathOf) =>
        {
            IDefinitionSet set = SetOf(reference.Kind);
            if (isSaved ? set.TryGetSaved(reference.Id, out IDefinition? definition) : set.TryGet(reference.Id, out definition))
            {
                if (reference.Id == definition.Id)
                {
                    reference.Resolve(definition);
                }
                else
                {
                    reference.Rename(definition);
                    isRenamed = true;
                }
                if (reference.FindFault() is { } fault)
                {
                    problems.Add(new ContentProblem { Path = path, Code = ContentErrors.Invalid, Message = fault, JsonPath = pathOf() });
                }
                return;
            }
            problems.Add(new ContentProblem
            {
                Path = path,
                Code = ContentErrors.UnknownDefinition,
                Message = set.Deny(reference.Id),
                JsonPath = pathOf(),
            });
        });
        return isRenamed;
    }

    /// <summary>The ids in a folder of definitions, before anything is loaded, such as for names that formulas can use. What is wrong there is not
    /// reported here, and <see cref="Load"/> reports it.</summary>
    public IReadOnlyList<DefinitionId> FindIds(string folder)
    {
        ArgumentNullException.ThrowIfNull(folder);
        List<DefinitionId> ids = [];
        foreach (ContentEntry entry in ReadEntries(folder.TrimEnd('/'), optional: true, []))
        {
            if (DefinitionInheritance.TryReadId(entry, out DefinitionId id) && !ids.Contains(id))
            {
                ids.Add(id);
            }
        }
        return ids;
    }

    /// <summary>Finds every <typeparamref name="T"/> in what was loaded last, wherever it stands, such as the parameters of one rule. Those in a family are
    /// not among them.</summary>
    /// <param name="nested">Whether to look inside what is found too, for one that stands in another.</param>
    /// <exception cref="InvalidOperationException"><see cref="ForgetFound"/> was called since the last load, as a game does once it is built.</exception>
    public IReadOnlyList<FoundValue<T>> FindAll<T>(bool nested = false)
        where T : class
    {
        if (_hasForgotten)
        {
            throw new InvalidOperationException("The text of the content is let go once the game is built. Look for values in a last step of the setup.");
        }
        _index ??= Reader.References.Index(_entries.SelectMany(static entry => entry.Kept), withPlain: false);
        if (!_index.Covers(typeof(T)))
        {
            _index = Reader.References.Index(_entries.SelectMany(static entry => entry.Kept), withPlain: true);
        }
        return _index.FindAll<T>(nested);
    }

    /// <summary>Lets go of the text of the files and of what the reader shares, once the checks are done. <see cref="FindAll"/> works again after the next load, and all else that was loaded
    /// stays.</summary>
    public void ForgetFound()
    {
        _index = null;
        _hasForgotten = true;
        foreach (ICatalogEntry entry in _entries)
        {
            entry.ForgetSources();
        }
        _reader?.ForgetShared();
    }

    /// <summary>The definition of a kind with an id, or null if there is none. A kind that is registered for no folder stands for the one
    /// that is built upon it.</summary>
    /// <exception cref="InvalidOperationException">The kind is registered for no folder, or for several.</exception>
    public IDefinition? Find(Type kind, DefinitionId id)
    {
        ArgumentNullException.ThrowIfNull(kind);
        return SetOf(kind).TryGet(id, out IDefinition? definition) ? definition : null;
    }

    /// <summary>What to say of an id that <see cref="Find"/> does not find.</summary>
    /// <exception cref="InvalidOperationException">As for <see cref="Find"/>.</exception>
    public string Deny(Type kind, DefinitionId id)
    {
        ArgumentNullException.ThrowIfNull(kind);
        return SetOf(kind).Deny(id);
    }

    /// <summary>The record in a file, or null when the file is absent, and where it was written.</summary>
    internal (T? Record, DefinitionSource? Source) Read<T>(string path)
        where T : class
    {
        if (ReadFile(path) is not { } source)
        {
            return default;
        }
        T record = Reader.Read<T>(source);
        return (record, new DefinitionSource(ContentReader.EntryOf(source), null));
    }

    /// <summary>Gives the references in a record their definitions. One without is added to
    /// <paramref name="problems"/> where it was written, unless another problem explains it.</summary>
    internal void Resolve<T>(
        T record, DefinitionSource? source, HashSet<(DefinitionSource, string, DefinitionId)> reported,
        ICollection<ContentProblem> problems)
        where T : class
    {
        if (source is null || !CanRefer<T>())
        {
            return;
        }
        Reader.References.Visit(record, typeof(T), (reference, pathOf) =>
        {
            if (!_isLoaded)
            {
                throw new InvalidOperationException("The catalog is not loaded.");
            }
            IDefinitionSet? set = _referredTo.GetValueOrDefault(reference.Kind);
            if (set is not null && set.TryGet(reference.Id, out IDefinition? definition))
            {
                reference.Resolve(definition);
                if (_isLoading)
                {
                    if (reference.HasCheck)
                    {
                        _toCheck.Add((reference, source, pathOf()));
                    }
                }
                else if (reference.FindFault() is { } fault)
                {
                    string where = pathOf();
                    DefinitionSource faulty = source.WriterOf(where) ?? source;
                    if (reported.Add((faulty, where, reference.Id)))
                    {
                        problems.Add(faulty.Entry.Problem(ContentErrors.Invalid, fault, where));
                    }
                }
                return;
            }
            if (set?.IsExplained(reference.Id) is true)
            {
                return;
            }
            string path = pathOf();
            DefinitionSource writer = source.WriterOf(path) ?? source;
            if (reported.Add((writer, path, reference.Id)))
            {
                problems.Add(writer.Entry.Problem(
                    ContentErrors.UnknownDefinition,
                    set is null ? $"No part of the game reads a {reference.Kind.Name}, so there is no '{reference.Id}'." : set.Deny(reference.Id),
                    path));
            }
        });
    }

    internal static ContentProblem MissingFile(string path) =>
        new() { Path = path, Code = ContentErrors.Missing, Message = "The file is missing." };

    internal static bool IsUnreadable(Exception error) =>
        error is IOException or UnauthorizedAccessException or DecoderFallbackException;

    internal static ContentProblem Unreadable(string path, Exception error) =>
        new() { Path = path, Code = ContentErrors.Unreadable, Message = error.Message };

    /// <summary>The entries of the files under a folder. While all content is read, a folder that several ask for is read once.</summary>
    internal IReadOnlyList<ContentEntry> ReadEntries(string folder, bool optional, List<ContentProblem> problems)
    {
        if (_readFolders is null || !_readFolders.TryGetValue(folder, out ReadFolder? read))
        {
            read = Read(folder);
            _readFolders?.Add(folder, read);
        }
        problems.AddRange(read.Problems);
        if (read.HasNoFile && !optional)
        {
            problems.Add(new ContentProblem
            {
                Path = folder,
                Code = ContentErrors.Missing,
                Message = "The folder has no definition file.",
            });
        }
        return read.Entries;
    }

    private ReadFolder Read(string folder)
    {
        List<ContentEntry> entries = [];
        List<ContentProblem> problems = [];
        string[] paths;
        try
        {
            paths = [.. _files.List(folder).Where(path => path.EndsWith(".json", StringComparison.OrdinalIgnoreCase))];
        }
        catch (Exception error) when (IsUnreadable(error))
        {
            return new(entries, [Unreadable(folder, error)], HasNoFile: false);
        }
        Array.Sort(paths, StringComparer.Ordinal);
        foreach (string path in paths)
        {
            try
            {
                if (ReadFile(path) is { } source)
                {
                    entries.AddRange(ContentReader.ReadEntries(source, problems));
                }
                else
                {
                    problems.Add(MissingFile(path));
                }
            }
            catch (ContentException error)
            {
                problems.Add(error.Problem);
            }
        }
        return new(entries, problems, paths.Length == 0);
    }

    private sealed record ReadFolder(IReadOnlyList<ContentEntry> Entries, IReadOnlyList<ContentProblem> Problems, bool HasNoFile);

    private bool CanRefer<T>() => Reader.References.KindsIn(typeof(T)).Count > 0;

    private void FindReferredTo()
    {
        _referredTo.Clear();
        foreach (Type kind in _entries.SelectMany(entry => Reader.References.KindsIn(entry.RecordType)).Distinct())
        {
            // Records may have a place for a kind that this game does not use. It is a problem only where something refers to it.
            if (FindSet(kind) is { } set)
            {
                _referredTo[kind] = set;
            }
        }
    }

    private IDefinitionSet SetOf(Type kind) =>
        FindSet(kind) ?? throw new InvalidOperationException($"A record refers to {kind.Name}, which is registered for no folder.");

    private IDefinitionSet? FindSet(Type kind)
    {
        // A game builds its own kinds upon general ones, and whoever knows only the general one finds those.
        IDefinitionSet[] sets = [.. _entries.OfType<IDefinitionSet>().Where(set => kind.IsAssignableFrom(set.Kind))];
        sets = Array.FindAll(sets, set => set.Kind == kind) is { Length: > 0 } exact ? exact : sets;
        return sets.Length <= 1
            ? sets.FirstOrDefault()
            : throw new InvalidOperationException($"A record refers to {kind.Name}, which is registered for {sets.Length} folders and not for one.");
    }

    // Null when there is no such file.
    private ContentFile? ReadFile(string path)
    {
        try
        {
            return _files.Exists(path) ? new ContentFile(path, _files.ReadText(path)) : null;
        }
        catch (Exception error) when (IsUnreadable(error))
        {
            throw new ContentException(Unreadable(path, error), error);
        }
    }

    private void Claim(string path)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        if (!_paths.Add(path))
        {
            throw new ArgumentException($"'{path}' is already registered.", nameof(path));
        }
        if (_paths.FirstOrDefault(known => path.StartsWith(known + "/", StringComparison.Ordinal) || known.StartsWith(path + "/", StringComparison.Ordinal)) is { } other)
        {
            throw new ArgumentException($"'{path}' and '{other}' are inside each other, so a file would be read twice.", nameof(path));
        }
    }

    private void CheckThatReaderIsOpen()
    {
        if (_reader is not null)
        {
            throw new InvalidOperationException("The reader is already in use. Add variants and converters before it.");
        }
    }

    private TEntry Add<TEntry>(TEntry entry)
        where TEntry : ICatalogEntry
    {
        if (_isLoaded)
        {
            throw new InvalidOperationException("The content is already loaded. Register everything before that.");
        }
        _entries.Add(entry);
        return entry;
    }
}
