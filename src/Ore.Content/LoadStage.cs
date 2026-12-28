// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.Content;

/// <summary>What a game does while it loads, in this order.</summary>
public enum LoadStage
{
    /// <summary>The facts are loaded and the rules are built.</summary>
    Prepare,

    /// <summary>The files of each folder are read, and what inherits is put together.</summary>
    Read,

    /// <summary>What refers to a definition is given it.</summary>
    Resolve,

    /// <summary>What was read is checked beyond its form.</summary>
    Check,

    /// <summary>What needs all content is done, such as compiling talks.</summary>
    Finish,
}
