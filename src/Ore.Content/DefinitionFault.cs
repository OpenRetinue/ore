// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.


namespace Ore.Content;

/// <summary>Something wrong with a definition that only shows once all content is loaded, for
/// <see cref="ContentCatalog.AddDefinitions"/>.</summary>
/// <param name="JsonPath">The value at fault, from the definition on, such as <c>$.do[0].who</c>.</param>
/// <param name="Message">What is wrong, for a person to read.</param>
public sealed record DefinitionFault(string JsonPath, string Message);
