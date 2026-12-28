// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Dialogue;
using Ore.Simulation.State;

namespace Ore.Presentation.Talking;

/// <summary>One answer of a page. A closed one is meant to be shown, and cannot be chosen.</summary>
/// <param name="Text">The text of the answer.</param>
/// <param name="IsOpen">Whether it can be chosen.</param>
/// <param name="WhyClosed">What the text of the talk gives as the reason, for a closed answer.</param>
public sealed record PresentedAnswer(string Text, bool IsOpen, string? WhyClosed)
{
    /// <summary>The parts of <see cref="Text"/> that the writer has marked.</summary>
    public IReadOnlyList<ScriptMark> Marks { get; init; } = [];
}

/// <summary>What a window shows of the talk of the player: a line, or a question with its answers.</summary>
/// <param name="Talk">The talk that the page is of.</param>
/// <param name="Pause">Which pause of the talk it is, as in <see cref="Ore.Dialogue.ConversationView"/>.</param>
/// <param name="Speaker">Who says it, or the default if the text names nobody or nobody is in that role.</param>
/// <param name="SpeakerRole">The name the text gives, such as one that no entity has, or null.</param>
/// <param name="Text">The line, or the question, which is empty if there is none.</param>
/// <param name="Answers">Empty for a line that only goes on.</param>
public sealed record PresentedPage(
    EntityId Talk, int Pause, EntityId Speaker, string? SpeakerRole, string Text, IReadOnlyList<PresentedAnswer> Answers)
{
    /// <summary>The name of the line, such as for a voice, or null for a question without a line.</summary>
    public string? Id { get; init; }

    /// <summary>What else the writer has noted at the line, such as for a portrait.</summary>
    public IReadOnlyList<string> Tags { get; init; } = [];

    /// <summary>The parts of <see cref="Text"/> that the writer has marked.</summary>
    public IReadOnlyList<ScriptMark> Marks { get; init; } = [];

    /// <summary>Changes for each line and each question of a talk, so a window knows to start its text anew.</summary>
    public (EntityId Talk, int Pause) Key => (Talk, Pause);
}
