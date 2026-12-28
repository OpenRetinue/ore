// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.Narrative.Quests;

/// <summary>How far a task is. It only rises.</summary>
public enum QuestTaskState
{
    /// <summary>It is still to come, or its quest has ended before.</summary>
    Hidden,
    /// <summary>Its turn has come, and it is not done yet.</summary>
    Open,

    /// <summary>It was open when its quest ended, and is no longer needed. Nobody is told, since <see cref="QuestChanged"/> says it.</summary>
    Dropped,
    /// <summary>Its condition held, or it has counted far enough.</summary>
    Done,
}
