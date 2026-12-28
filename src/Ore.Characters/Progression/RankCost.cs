// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;

namespace Ore.Characters.Progression;

/// <summary>How many points of one kind a rank costs.</summary>
/// <param name="Points">Their kind.</param>
/// <param name="Amount">How many, or null if it cannot be told, such as when a formula gives no number. Such a rank cannot be bought.</param>
public readonly record struct RankCost(DefinitionId Points, int? Amount);
