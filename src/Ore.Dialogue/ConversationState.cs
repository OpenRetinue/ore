// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text.Json.Serialization;
using Ore.Navigation;
using Ore.Simulation.State;

namespace Ore.Dialogue;

internal enum ConversationStep
{
    Walks,
    Waits,
    Gathers,
    Turns,
    Talks,
}

internal enum PauseKind
{
    Line,
    Choice,
    Command,
}

/// <param name="Step">What the talk does.</param>
/// <param name="Approach">The walk to the listener.</param>
/// <param name="NeedsSight">Whether that goes on until nothing solid is between them, and not only until the distance is right.</param>
/// <param name="Missing">How many still have to join.</param>
/// <param name="Cast">The <see cref="TakesPart"/> with the roles.</param>
/// <param name="SpeakerTurns">What turns the speaker, until they face the listener.</param>
/// <param name="ListenerTurns">The same for the listener.</param>
/// <param name="Start">The node where it began, whose settings hold for the whole talk.</param>
/// <param name="Node">See <see cref="ScriptPlace"/>.</param>
/// <param name="Log">See <see cref="ScriptPlace"/>, with a line break after each entry.</param>
/// <param name="Pause">Counts the pauses.</param>
/// <param name="Kind">What it waits for.</param>
/// <param name="Command">The rule that a command has started, which the talk waits for.</param>
/// <param name="GathersParty">Whether the party comes along.</param>
/// <param name="Middle">Where the speaker was to stand when the party was sent, or null if nobody was.</param>
/// <param name="Held">The <see cref="TakesPart"/> of the listener while the speaker waits for the party.</param>
internal readonly record struct ConversationState(
    ConversationStep Step,
    WeakId Approach,
    bool NeedsSight,
    int Missing,
    WeakId Cast,
    WeakId? SpeakerTurns,
    WeakId? ListenerTurns,
    string Start,
    string Node,
    string Log,
    int Pause,
    PauseKind Kind,
    WeakId? Command,
    bool GathersParty = false,
    NavigationPlace? Middle = null,
    WeakId? Held = null)
{
    [JsonIgnore]
    public ScriptPlace Place => new(Node, Log.Length == 0 ? [] : Log[..^1].Split('\n'));

    public ConversationState At(ScriptPlace place) => this with { Node = place.Node, Log = string.Concat(place.Log.Select(Entry)) };

    private static string Entry(string entry) => entry.Contains('\n', StringComparison.Ordinal)
        ? throw new InvalidOperationException("An entry in the log of a script has a line break.")
        : entry + "\n";
}

internal readonly record struct ScriptCount(string Name, float Count);

[JsonSerializable(typeof(ConversationState))]
[JsonSerializable(typeof(ScriptCount))]
internal sealed partial class ConversationForms : JsonSerializerContext;
