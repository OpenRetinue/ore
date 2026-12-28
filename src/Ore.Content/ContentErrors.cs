// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.Content;

/// <summary>The codes of the problems found while loading.</summary>
public static class ContentErrors
{
    /// <summary>The text is not JSON.</summary>
    public static readonly ContentErrorCode Syntax = new("CONTENT-SYNTAX");

    /// <summary>The JSON does not fit the record: an unknown, missing or repeated member, or a value of the wrong
    /// type.</summary>
    public static readonly ContentErrorCode Invalid = new("CONTENT-INVALID");

    /// <summary>A required file, or every file of a required folder, is absent.</summary>
    public static readonly ContentErrorCode Missing = new("CONTENT-MISSING");

    /// <summary>The file is there but cannot be read.</summary>
    public static readonly ContentErrorCode Unreadable = new("CONTENT-UNREADABLE");

    /// <summary>Two definitions of one kind have the same id, or the same former id.</summary>
    public static readonly ContentErrorCode Duplicate = new("CONTENT-DUPLICATE");

    /// <summary>A definition inherits from an id that no definition has.</summary>
    public static readonly ContentErrorCode UnknownParent = new("CONTENT-UNKNOWN-PARENT");

    /// <summary>A definition inherits from itself, through its parents.</summary>
    public static readonly ContentErrorCode Cycle = new("CONTENT-CYCLE");

    /// <summary>Two parents have different values for a member, and nothing says which of them counts.</summary>
    public static readonly ContentErrorCode Conflict = new("CONTENT-CONFLICT");

    /// <summary>A record refers to an id that no definition of the kind has.</summary>
    public static readonly ContentErrorCode UnknownDefinition = new("CONTENT-UNKNOWN-DEFINITION");
}
