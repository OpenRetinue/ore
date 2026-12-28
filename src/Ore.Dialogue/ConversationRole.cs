// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation;
using Ore.Simulation.State;

namespace Ore.Dialogue;

/// <summary>Somebody besides the speaker and the listener who takes part in talks, such as the member who is best at opening locks.</summary>
/// <param name="Name">The name of the role in texts and conditions.</param>
/// <param name="Find">Finds them from the speaker, the first, and the listener, the second. The default is nobody. It is asked once, when
/// the talk begins. Somebody who is down, dead or away then is not in the talk, which begins
/// all the same. A talk that needs them is refused in <see cref="ConversationOptions.Refuse"/>.</param>
public sealed record ConversationRole(string Name, Func<WorldView, EntityId, EntityId, EntityId> Find)
{
    /// <summary>Whether they are held like the listener, and do nothing else meanwhile.</summary>
    public bool IsHeld { get; init; }
}
