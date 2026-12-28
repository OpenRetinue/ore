// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.


using System.Text.Json.Serialization;
using Ore.Content;
using Ore.Simulation.Things;
using Ore.Simulation.Volumes;

namespace Ore.Narrative.Triggers;

/// <summary>What a trigger waits for: one of these.</summary>
public sealed record TriggerCause
{
    /// <param name="inside">Holds while somebody is inside one of these volumes, which count as one place.</param>
    /// <param name="empty">Holds while nobody is inside any of these volumes.</param>
    /// <param name="entered">Happens each time that somebody enters this volume.</param>
    /// <param name="died">Happens when this one dies.</param>
    /// <param name="harmed">Happens when this one loses life by a blow or other harm, also when it dies of that.</param>
    /// <param name="struck">Happens when a blow hits this one, also if it takes no life.</param>
    /// <param name="signal">Happens when this thing gives a <see cref="Simulation.Triggers.Signal"/>, or the trigger with this id fires.</param>
    /// <param name="refused">Happens when somebody comes to use this thing and cannot, such as since it is locked.</param>
    /// <param name="spawned">Happens for each one that this spawner creates, who is the activator.</param>
    /// <param name="spawnedDied">Happens for each one that this spawner has created and that dies. Whoever killed it is the activator.</param>
    /// <param name="cleared">Happens when none of this spawner's own is left and it creates no more by itself.</param>
    /// <param name="talkEnded">Happens when a talk that this one began or listened to is over, also if it was broken off. The other of the two is the activator.</param>
    /// <param name="taken">Happens each time that somebody gets this item, or some of the pile, from the ground. Whoever took it is the activator.</param>
    /// <param name="who">For whom the volume is, of <see cref="TriggerOptions.Kinds"/>. All others count as if they were not there.</param>
    /// <param name="left">Happens each time that somebody leaves this volume for one of the <paramref name="reasons"/>.</param>
    /// <param name="foundInside">Happens for each one who is inside this volume already when the trigger begins or is turned on.</param>
    /// <param name="reasons">With <paramref name="left"/>, why they leave. Null for <see cref="LeftVolumeReason.Outside"/> alone.</param>
    /// <exception cref="ArgumentException">There is not one of them, or it names no volume.</exception>
    public TriggerCause(
        IReadOnlyList<DefinitionReference<PlacedThing>>? inside = null,
        IReadOnlyList<DefinitionReference<PlacedThing>>? empty = null,
        DefinitionReference<PlacedThing>? entered = null,
        DefinitionReference<PlacedThing>? died = null,
        DefinitionReference<PlacedThing>? harmed = null,
        DefinitionReference<PlacedThing>? struck = null,
        DefinitionId? signal = null,
        DefinitionReference<PlacedThing>? refused = null,
        DefinitionReference<PlacedThing>? spawned = null,
        DefinitionReference<PlacedThing>? spawnedDied = null,
        DefinitionReference<PlacedThing>? cleared = null,
        DefinitionReference<PlacedThing>? talkEnded = null,
        DefinitionReference<PlacedThing>? taken = null,
        string? who = null,
        DefinitionReference<PlacedThing>? left = null,
        DefinitionReference<PlacedThing>? foundInside = null,
        IReadOnlyList<LeftVolumeReason>? reasons = null)
    {
        (Inside, Empty, Entered, Died, Harmed, Struck, Signal, Refused, Spawned, SpawnedDied, Cleared, TalkEnded, Taken, Left, FoundInside) =
            (inside, empty, entered, died, harmed, struck, signal, refused, spawned, spawnedDied, cleared, talkEnded, taken, left, foundInside);
        if (new object?[] { inside, empty, entered, died, harmed, struck, signal, refused, spawned, spawnedDied, cleared, talkEnded, taken, left, foundInside }.Count(one => one is not null) != 1)
        {
            throw new ArgumentException("It needs one of 'inside', 'empty', 'entered', 'left', 'foundInside', 'died', 'harmed', 'struck', 'signal', 'refused', 'spawned', 'spawnedDied', 'cleared', 'talkEnded' and 'taken'.", nameof(inside));
        }
        DefinitionReference<PlacedThing>? crossed = entered ?? left ?? foundInside;
        if (who is not null && (inside ?? empty) is null && crossed is null)
        {
            throw new ArgumentException("Only 'inside', 'empty', 'entered', 'left' and 'foundInside' have a 'who'.", nameof(who));
        }
        if (reasons is not null && (left is null || reasons.Count == 0))
        {
            throw new ArgumentException("Only 'left' has 'reasons', and at least one.", nameof(reasons));
        }
        (Who, Reasons) = (who, reasons);
        Volumes = inside ?? empty ?? (crossed is null ? [] : [crossed]);
        if ((inside ?? empty) is { Count: 0 })
        {
            throw new ArgumentException("It names no volume.", nameof(inside));
        }
    }

    /// <summary>The volumes of which one holds somebody inside, counted as one place. Null for a cause of another kind.</summary>
    [JsonConverter(typeof(OneOrMoreJsonConverter<DefinitionReference<PlacedThing>>))]
    public IReadOnlyList<DefinitionReference<PlacedThing>>? Inside { get; }

    /// <summary>The volumes in none of which anybody is. Null for a cause of another kind.</summary>
    [JsonConverter(typeof(OneOrMoreJsonConverter<DefinitionReference<PlacedThing>>))]
    public IReadOnlyList<DefinitionReference<PlacedThing>>? Empty { get; }

    /// <summary>The volume that somebody enters. Null for a cause of another kind.</summary>
    public DefinitionReference<PlacedThing>? Entered { get; }

    /// <summary>The volume that somebody leaves. Null for a cause of another kind.</summary>
    public DefinitionReference<PlacedThing>? Left { get; }

    /// <summary>The volume in which somebody is already when the trigger begins or is turned on. Null for a cause of another kind.</summary>
    public DefinitionReference<PlacedThing>? FoundInside { get; }

    /// <summary>The thing whose death it is. Null for a cause of another kind.</summary>
    public DefinitionReference<PlacedThing>? Died { get; }

    /// <summary>The thing that loses life. Null for a cause of another kind.</summary>
    public DefinitionReference<PlacedThing>? Harmed { get; }

    /// <summary>The thing that a blow hits. Null for a cause of another kind.</summary>
    public DefinitionReference<PlacedThing>? Struck { get; }

    /// <summary>The thing whose signal, or the trigger whose firing, it is. Null for a cause of another kind.</summary>
    public DefinitionId? Signal { get; }

    /// <summary>The thing that refuses to be used, such as one that is locked. Null for a cause of another kind.</summary>
    public DefinitionReference<PlacedThing>? Refused { get; }

    /// <summary>The spawner whose creations it is. Null for a cause of another kind.</summary>
    public DefinitionReference<PlacedThing>? Spawned { get; }

    /// <summary>The spawner of whose creations each death counts. Null for a cause of another kind.</summary>
    public DefinitionReference<PlacedThing>? SpawnedDied { get; }

    /// <summary>The spawner that makes no more and of which nobody is left. Null for a cause of another kind.</summary>
    public DefinitionReference<PlacedThing>? Cleared { get; }

    /// <summary>The one whose talk ends, whether they began it or listened. Null for a cause of another kind.</summary>
    public DefinitionReference<PlacedThing>? TalkEnded { get; }

    /// <summary>The item that somebody takes from the ground. Null for a cause of another kind.</summary>
    public DefinitionReference<PlacedThing>? Taken { get; }

    /// <summary>For whom a volume is, a kind that <see cref="TriggerOptions.Kinds"/> names. Only the causes about a volume have it, and null counts everybody.</summary>
    public string? Who { get; }

    /// <summary>Why somebody leaves, for <see cref="Left"/>. Null for <see cref="LeftVolumeReason.Outside"/> alone.</summary>
    [JsonConverter(typeof(OneOrMoreJsonConverter<LeftVolumeReason>))]
    public IReadOnlyList<LeftVolumeReason>? Reasons { get; }

    internal IReadOnlyList<DefinitionReference<PlacedThing>> Volumes { get; }

    /// <summary>What it names: things, or a trigger as the signal.</summary>
    internal IEnumerable<DefinitionId> Things =>
        ((DefinitionReference<PlacedThing>?[])[.. Volumes, Died, Harmed, Struck, Refused, Spawned, SpawnedDied, Cleared, TalkEnded, Taken]).OfType<DefinitionReference<PlacedThing>>().Select(static thing => thing.Id)
            .Concat(Signal is { } signal ? [signal] : Array.Empty<DefinitionId>());

    /// <summary>What it waits for, so that a save shows whether that has changed.</summary>
    internal string Text => (Inside is not null ? "inside " : Empty is not null ? "empty " : Entered is not null ? "entered " : Left is not null ? "left " : FoundInside is not null ? "foundInside " : Died is not null ? "died "
            : Harmed is not null ? "harmed " : Struck is not null ? "struck " : Refused is not null ? "refused " : Spawned is not null ? "spawned " : SpawnedDied is not null ? "spawnedDied " : Cleared is not null ? "cleared " : TalkEnded is not null ? "talkEnded " : Taken is not null ? "taken " : "signal ")
        + string.Join(',', Things.Select(static thing => thing.Value))
        + (Who is null ? "" : $" for {Who}")
        + (Reasons is null ? "" : $" by {string.Join(',', Reasons)}");
}
