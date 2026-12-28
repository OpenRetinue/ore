// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.Narrative.Quests;

/// <summary>How far a quest is. It only rises.</summary>
public enum QuestState
{
    /// <summary>The quest has not begun, and its <c>StartsWhen</c> is still asked.</summary>
    Unknown,
    /// <summary>The quest has begun and has not reached an outcome.</summary>
    Active,

    /// <summary>It has reached one of its outcomes, which can be one that fails.</summary>
    Ended,
}
