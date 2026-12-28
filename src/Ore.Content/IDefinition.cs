// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.Content;

/// <summary>An immutable record that describes a kind of thing and is found by its id.</summary>
public interface IDefinition
{
    /// <summary>The id that the definition is found by, unique among the definitions of its kind.</summary>
    DefinitionId Id { get; }
}
