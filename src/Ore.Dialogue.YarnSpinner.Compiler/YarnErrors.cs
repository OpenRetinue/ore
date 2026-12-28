// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;

namespace Ore.Dialogue.YarnSpinner.Compiler;

/// <summary>The codes of the problems found in talks, besides those of <see cref="ContentErrors"/>.</summary>
public static class YarnErrors
{
    /// <summary>Yarn Spinner does not understand it, or a type does not fit.</summary>
    public static readonly ContentErrorCode Syntax = new("YARN-SYNTAX");

    /// <summary>Something has no id, so a save could not find it again after a change of the text.</summary>
    public static readonly ContentErrorCode MissingId = new("YARN-MISSING-ID");

    /// <summary>The game has no such name, or it cannot be set.</summary>
    public static readonly ContentErrorCode Name = new("YARN-NAME");

    /// <summary>The game has no such command, or its arguments do not fit.</summary>
    public static readonly ContentErrorCode Command = new("YARN-COMMAND");

    /// <summary>The value of a header does not fit.</summary>
    public static readonly ContentErrorCode Header = new("YARN-HEADER");
}
