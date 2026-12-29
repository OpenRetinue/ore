// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Diagnostics.CodeAnalysis;

namespace Ore.Content.Catalogs;

/// <summary>Names of which every one is taken as written, for <c>ContentCatalog.AddFreeNames</c>.</summary>
internal sealed class FreeNames<T>(Func<DefinitionId, T> make) : ICatalogEntry, IDefinitionSet
    where T : class, IDefinition
{
    public string Name => typeof(T).Name;

    public Type RecordType => typeof(T);

    public Type Kind => typeof(T);

    public string Folder => "";

    public bool TryGet(DefinitionId id, [NotNullWhen(true)] out IDefinition? definition)
    {
        definition = make(id);
        return true;
    }

    public bool IsExplained(DefinitionId id) => false;
}
