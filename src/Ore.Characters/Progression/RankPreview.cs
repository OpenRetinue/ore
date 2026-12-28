// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Collections.Immutable;

namespace Ore.Characters.Progression;

/// <summary>What the text of a skill or an attribute shows.</summary>
/// <param name="Now">The rank that it has in play, with what is lent, or 0.</param>
/// <param name="Next">The rank that it would have in play with one more, or null when there is none.</param>
/// <param name="Problems">Everything that stands in the way of one more.</param>
public sealed record RankPreview(int Now, int? Next, ImmutableArray<RankProblem> Problems);
