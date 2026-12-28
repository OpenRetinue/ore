// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.State;

namespace Ore.Dialogue;

/// <summary>What an interface shows of a talk.</summary>
/// <param name="Talk">The use of the <see cref="Conversation"/>.</param>
/// <param name="Pause">Which pause it is, for <see cref="GoOn"/>.</param>
/// <param name="Waits">What the talk waits for.</param>
/// <param name="Settings">How it behaves.</param>
/// <param name="Roles">Who takes part, by role.</param>
public sealed record ConversationView(
    EntityId Talk, int Pause, ScriptPause Waits, ConversationSettings Settings, IReadOnlyDictionary<string, EntityId> Roles)
{
    /// <summary>The request to go on after a line, for <see cref="Conversations.GoOn"/>.</summary>
    public GoOn GoOn() => new(Talk, Roles[ConversationOptions.Speaker], Pause);

    /// <summary>The request to choose an answer, for <see cref="Conversations.GoOn"/>.</summary>
    /// <param name="answer">Its number from 0.</param>
    public GoOn Answer(int answer) => GoOn() with { Answer = answer };

    /// <summary>Who says a line, if the text names a role, or the default.</summary>
    public EntityId GetSpeaker(ScriptLine line)
    {
        ArgumentNullException.ThrowIfNull(line);
        return line.Speaker is { } name ? Roles.GetValueOrDefault(name) : default;
    }
}
