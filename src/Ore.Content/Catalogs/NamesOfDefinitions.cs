// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Diagnostics.CodeAnalysis;

namespace Ore.Content.Catalogs;

/// <summary>The names that definitions or a record have, for <c>ContentCatalog.AddNamesOf</c>.</summary>
internal sealed class NamesOfDefinitions<T>(
    string folder, Func<bool> hasAll, Func<IEnumerable<DefinitionId>> find, Func<DefinitionId, T> make, Func<DefinitionId, string> deny)
    : ICatalogEntry, IDefinitionSet
    where T : class, IDefinition
{
    // The first reference to one asks for them, on any thread.
    private Lazy<Dictionary<DefinitionId, T>> _names = Ask(find, make);

    public string Name => typeof(T).Name;

    public Type RecordType => typeof(T);

    public Type Kind => typeof(T);

    public string Folder => folder;

    public void Load(List<ContentProblem> problems) => _names = Ask(find, make);

    public string Deny(DefinitionId id) => deny(id);

    public bool TryGet(DefinitionId id, [NotNullWhen(true)] out IDefinition? definition)
    {
        bool found = _names.Value.TryGetValue(id, out T? name);
        definition = name;
        return found;
    }

    public bool IsExplained(DefinitionId id) => !hasAll();

    private static Lazy<Dictionary<DefinitionId, T>> Ask(Func<IEnumerable<DefinitionId>> find, Func<DefinitionId, T> make) =>
        new(() => find().Distinct().ToDictionary(static name => name, make));
}
