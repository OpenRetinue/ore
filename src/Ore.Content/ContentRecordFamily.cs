// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content.Catalogs;

namespace Ore.Content;

/// <summary>Records of one kind, each in its own file and found by a name, such as one for each level.</summary>
public sealed class ContentRecordFamily<T> : ICatalogEntry
    where T : class
{
    private readonly ContentCatalog _catalog;
    private readonly Func<string, string> _pathOf;
    private readonly Func<IEnumerable<string>> _names;
    private readonly bool _optional;

    internal ContentRecordFamily(
        ContentCatalog catalog, Func<string, string> pathOf, Func<IEnumerable<string>> names, bool optional)
    {
        _catalog = catalog;
        _pathOf = pathOf;
        _names = names;
        _optional = optional;
    }

    string ICatalogEntry.Name => typeof(T).Name;

    Type ICatalogEntry.RecordType => typeof(T);

    /// <summary>Reads the record of <paramref name="name"/>. Its references get the definitions last loaded.</summary>
    /// <exception cref="ContentException">It is absent, cannot be read, or refers to a definition that does not
    /// exist.</exception>
    /// <exception cref="InvalidOperationException">It holds a reference and the catalog is not loaded.</exception>
    public T Read(string name) =>
        TryRead(name) ?? throw new ContentException(ContentCatalog.MissingFile(_pathOf(name)));

    /// <summary>Reads the record of <paramref name="name"/> like <see cref="Read(string)"/>, or returns null when its
    /// file is absent.</summary>
    /// <exception cref="ContentException">It cannot be read, or refers to a definition that does not exist.</exception>
    /// <exception cref="InvalidOperationException">It holds a reference and the catalog is not loaded.</exception>
    public T? TryRead(string name)
    {
        List<ContentProblem> problems = [];
        T? record = ReadFile(name, problems);
        return problems.Count == 0 ? record : throw new ContentException(problems[0]);
    }

    /// <summary>Reads the record of <paramref name="name"/> for a caller that goes on when something is wrong with it.
    /// Returns null when it is absent or cannot be read. A record that refers to a definition that does not exist is
    /// returned, and that reference has none.</summary>
    /// <param name="name">The name.</param>
    /// <param name="problems">Gets every problem. An absent file is one unless the family is optional.</param>
    /// <exception cref="InvalidOperationException">It holds a reference and the catalog is not loaded.</exception>
    public T? Read(string name, ICollection<ContentProblem> problems)
    {
        ArgumentNullException.ThrowIfNull(problems);
        try
        {
            T? record = ReadFile(name, problems);
            if (record is null && !_optional)
            {
                problems.Add(ContentCatalog.MissingFile(_pathOf(name)));
            }
            return record;
        }
        catch (ContentException error)
        {
            problems.Add(error.Problem);
            return null;
        }
    }

    void ICatalogEntry.Check(List<ContentProblem> problems)
    {
        string[] names;
        try
        {
            names = [.. _names().Distinct(StringComparer.Ordinal)];
        }
        catch (Exception error) when (ContentCatalog.IsUnreadable(error))
        {
            problems.Add(ContentCatalog.Unreadable($"names of {typeof(T).Name}", error));
            return;
        }
        foreach (string name in names)
        {
            Read(name, problems);
        }
    }

    private T? ReadFile(string name, ICollection<ContentProblem> problems)
    {
        (T? record, DefinitionSource? source) = _catalog.Read<T>(_pathOf(name));
        if (record is not null)
        {
            _catalog.Resolve(record, source, [], problems);
        }
        return record;
    }
}
