// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.Content.Catalogs;

/// <summary>Something a <see cref="ContentCatalog"/> loads.</summary>
internal interface ICatalogEntry
{
    /// <summary>What to call it for whoever is told how far a load is: its folder or file, or else its type.</summary>
    string Name { get; }

    /// <summary>The type of the records.</summary>
    Type RecordType { get; }

    /// <summary>The records that are kept, each with where it was written.</summary>
    IEnumerable<(object Record, DefinitionSource Source)> Kept => [];

    /// <summary>Lets go of the sources, and with them of the text of the files. <see cref="Kept"/> is not asked again before the next <see cref="Load"/>.</summary>
    void ForgetSources()
    {
    }

    /// <summary>How many definitions there are to read. Their text is then kept for <see cref="Load"/>.</summary>
    int Count() => 0;

    /// <summary>Reads what is kept afresh and adds everything wrong with it to <paramref name="problems"/>. Several entries are asked at once, each on a thread of its own.</summary>
    void Load(List<ContentProblem> problems)
    {
    }

    /// <summary>Gives what was read the definitions it refers to. Called once every entry is loaded.</summary>
    void Resolve(List<ContentProblem> problems)
    {
    }

    /// <summary>Adds what is wrong with what was read beyond its form to <paramref name="problems"/>. Called once every entry is loaded
    /// and nothing else is wrong.</summary>
    void CheckLoaded(List<ContentProblem> problems)
    {
    }

    /// <summary>Reads what is not kept, only to add everything wrong with it to <paramref name="problems"/>.</summary>
    void Check(List<ContentProblem> problems)
    {
    }
}
