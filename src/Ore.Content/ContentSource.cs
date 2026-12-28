// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.Content;

/// <summary>Where content comes from, as a save names it.</summary>
/// <param name="Name">The name of the mod, or null for the game itself.</param>
/// <param name="Version">Its version in any form, or null if none was given.</param>
public sealed record ContentSource(string? Name = null, string? Version = null);
