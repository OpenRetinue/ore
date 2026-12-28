// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text.Json;

namespace Ore.Content.Inheritance;

/// <summary>Values from an entry of another folder, which are laid over a definition.</summary>
/// <param name="Entry">Where they are written.</param>
/// <param name="Id">The id of the definition that comes of it.</param>
/// <param name="Parents">The definitions below, or none for one that has only these values.</param>
/// <param name="Values">The values, with the id.</param>
internal sealed record DefinitionLayer(ContentEntry Entry, DefinitionId Id, IReadOnlyList<DefinitionId> Parents, JsonElement Values);
