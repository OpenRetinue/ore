// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;

namespace Ore.Simulation.Setup;

/// <summary>A difference between the sources of a save and those of the game that runs, from <see cref="SaveHead.Compare"/>.</summary>
/// <param name="Change">What is different.</param>
/// <param name="Saved">The source as the save has it, or null if it is new.</param>
/// <param name="Now">The source as the game has it, or null if it is missing.</param>
public sealed record SourceDifference(SourceChange Change, ContentSource? Saved, ContentSource? Now);
