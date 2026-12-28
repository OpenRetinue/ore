// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.


using System.Text.Json.Serialization.Metadata;

namespace Ore.Content.Reading;

/// <summary>A converter that reads a record as usual, or a value alone for one of its members.</summary>
internal interface IHasShortForm
{
    /// <summary>The members of the record, which JSON fills as those of any other.</summary>
    JsonTypeInfo Record { get; }
}
