// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content.Catalogs;

namespace Ore.Content;

/// <summary>A record in a file of its own, registered in a <see cref="ContentCatalog"/>.</summary>
public sealed class ContentRecord<T> : ICatalogEntry
    where T : class
{
    private readonly ContentCatalog _catalog;
    private readonly bool _optional;
    private T? _value;
    private bool _loaded;
    private DefinitionSource? _source;

    internal ContentRecord(ContentCatalog catalog, string path, bool optional)
    {
        _catalog = catalog;
        _optional = optional;
        Path = path;
    }

    /// <summary>The path of its file, relative to the root of the content files.</summary>
    public string Path { get; }

    string ICatalogEntry.Name => Path;

    Type ICatalogEntry.RecordType => typeof(T);

    IEnumerable<(object Record, DefinitionSource Source)> ICatalogEntry.Kept => _value is null ? [] : [(_value, _source!)];

    void ICatalogEntry.ForgetSources() => _source = null;

    /// <summary>The record as last loaded.</summary>
    /// <exception cref="InvalidOperationException">It is not loaded, could not be read, or is optional and
    /// absent.</exception>
    public T Value => ValueOrDefault ?? throw new InvalidOperationException($"The optional record {Path} is absent.");

    /// <summary>The record as last loaded, or null when it is optional and absent.</summary>
    /// <exception cref="InvalidOperationException">It is not loaded or could not be read.</exception>
    public T? ValueOrDefault =>
        _loaded ? _value : throw new InvalidOperationException($"The record {Path} is not loaded.");

    internal bool IsLoaded => _loaded;

    void ICatalogEntry.Load(List<ContentProblem> problems)
    {
        _value = null;
        _loaded = false;
        try
        {
            (_value, _source) = _catalog.Read<T>(Path);
            _loaded = _value is not null || _optional;
            if (!_loaded)
            {
                problems.Add(ContentCatalog.MissingFile(Path));
            }
        }
        catch (ContentException error)
        {
            problems.Add(error.Problem);
        }
    }

    void ICatalogEntry.Resolve(List<ContentProblem> problems)
    {
        if (_value is not null)
        {
            _catalog.Resolve(_value, _source, [], problems);
        }
    }
}
