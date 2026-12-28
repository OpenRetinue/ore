// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Dialogue;

/// <summary>Has its owner talk to somebody. It is an order, so any other order ends it. Content calls it <c>dialogue:conversation</c>.</summary>
/// <remarks>
/// <para>It ends as <see cref="EndReason.Finished"/> only when the text is over. If it is broken off, the reason is another, and
/// <see cref="StartedRuleEnded"/> tells whoever attached it in any case.</para>
/// <para>Whoever takes part is in no other talk. The listener is held: what they did waits, and goes on afterwards.</para>
/// </remarks>
/// <param name="Listener">Whom to talk to.</param>
public sealed record Conversation(EntityId Listener) : RuleParameters
{
    /// <summary>Where the text begins, or null for what <see cref="ConversationOptions.FindNode"/> says.</summary>
    public string? Node { get; init; }

    /// <summary>How fast the owner walks up to the listener, in metres per second, or null to talk from where they are.</summary>
    public float? WalkSpeed { get; init; }
}
