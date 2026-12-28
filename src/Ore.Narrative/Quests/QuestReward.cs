// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.Narrative.Quests;

/// <summary>What an outcome of a quest gives. A game has its own kinds, and names them to its <see cref="Content.ContentReader"/> as the
/// variants of this one.</summary>
public abstract record QuestReward;
