// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.State;

namespace Ore.Dialogue;

/// <summary>A talk has come to its next pause, which <see cref="Conversations.TryGetView"/> shows. That a talk is over is told like the end
/// of any rule, with <see cref="Simulation.Rules.Ended"/>.</summary>
/// <param name="Talk">The use of the <see cref="Conversation"/>.</param>
/// <param name="Speaker">Its owner.</param>
public readonly record struct PauseChanged(EntityId Talk, EntityId Speaker);
