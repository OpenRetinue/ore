// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using System.Text.Json.Serialization;
using Ore.Content;
using Ore.Simulation.Commands;
using Ore.Simulation.Definitions;

namespace Ore.Narrative.Scenes;

/// <summary>Something that people of a level act out: who takes part, what they do one after the other or together, and what is true
/// afterwards in any case.</summary>
public sealed record SceneDefinition : IDefinition
{
    /// <summary>The name that triggers, commands and <c>has_played</c> call the scene by.</summary>
    public required DefinitionId Id { get; init; }

    /// <summary>From where its places are counted, so that it can be played elsewhere, see <see cref="PlayScene.Origin"/>. Without it, it is played only where it was written.</summary>
    public PlaceOrigin? Origin { get; init; }

    /// <summary>Who takes part: things of a level, or roles that the game fills, such as <c>activator</c>.</summary>
    public IReadOnlyDictionary<string, SceneRole> Roles { get; init; } = new Dictionary<string, SceneRole>();

    /// <summary>A role whose group is held as a whole, so that nobody gives it orders meanwhile, until the end or a <see cref="SceneStep.Release"/> of this role.</summary>
    public string? TakesControl { get; init; }

    /// <summary>A role whose group sees what <see cref="SceneStep.Look"/>, <see cref="SceneStep.Fade"/> and <see cref="SceneStep.Light"/> say.</summary>
    public string? TakesCamera { get; init; }

    /// <summary>How the view goes back to the player at the end, if no step has <see cref="SceneStep.CameraReturns"/>. Without it, that is a cut.</summary>
    public SceneFlight? CameraReturns { get; init; }

    /// <summary>In whose favour somebody is decided whom two scenes want. At the same priority it is the one that has them.</summary>
    public int Priority { get; init; }

    /// <summary>For how many seconds it tries again if somebody is not free. Without it, it is refused.</summary>
    public float? Waits { get; init; }

    /// <summary>How often it can happen, or null for no limit.</summary>
    public int? Times { get; init; }

    /// <summary>Whether it can be on once for each activator, and not once in all. All plays without an activator count as those of one.</summary>
    public bool PerActivator { get; init; }

    /// <summary>Who is away while the scene is on, or null for nobody.</summary>
    public EmptyStage? EmptyStage { get; init; }

    /// <summary>Whether it can be skipped. Without this it can while it has control, and with an <see cref="EmptyStage"/>.</summary>
    public bool? Skippable { get; init; }

    /// <summary>Whether it has happened if it was broken off.</summary>
    public bool CountsIfBrokenOff { get; init; } = true;

    /// <summary>What becomes of it after the load of a save at a waypoint in which it was on.</summary>
    public SceneAfterLoad AfterLoad { get; init; }

    /// <summary>What becomes of it when somebody it needs goes away, such as with their region, and is neither dead nor gone for good.</summary>
    public SceneWhileAway WhileAway { get; init; }

    /// <summary>What happens, one after the other. It is not empty.</summary>
    public required IReadOnlyList<SceneStep> Steps { get; init; }

    /// <summary>What is done once at every end, when everybody is free again.</summary>
    public IReadOnlyList<SceneAfterwards> Afterwards { get; init; } = [];
}

/// <summary>Somebody in a scene.</summary>
public sealed record SceneRole
{
    /// <summary>Whether the scene does without them. Their steps are passed over then.</summary>
    public bool Optional { get; init; }

    /// <summary>Whether they do only what the scene says. Only then do they have to be free of another scene and of the game's <see cref="SceneOptions.Refuse"/>.</summary>
    public bool Held { get; init; } = true;

    /// <summary>What the scene makes for this role, and removes at its end, or null for somebody who is there without it. The role is the name of the actor in the world.</summary>
    public DefinitionReference<EntityDefinition>? What
    {
        get => _actor?.What;
        init => _actor = value is null ? _actor : (_actor ?? new()) with { What = value };
    }

    /// <summary>Where the actor stands or the prop is at the beginning. It goes with <see cref="What"/>, and a prop can do without.</summary>
    public Vector3? At
    {
        get => _actor?.At;
        init => _actor = value is null ? _actor : (_actor ?? new()) with { At = value };
    }

    /// <summary>How the actor faces there, as a thing of a level does.</summary>
    public float Facing
    {
        get => _actor?.Facing ?? 0;
        init => _actor = value == 0 ? _actor : (_actor ?? new()) with { Facing = value };
    }

    /// <summary>For a prop, which has no body: on whom it is at the beginning, as a name, a bone, some metres from somebody or a place between two of them. It is there in place of <see cref="At"/>. A prop with
    /// neither is nowhere until a step brings it.</summary>
    [JsonConverter(typeof(NameOrPointJsonConverter))]
    public string? On
    {
        get => _actor?.On;
        init => _actor = value is null ? _actor : (_actor ?? new()) with { On = value };
    }

    /// <summary>For a prop in place of <see cref="What"/>: the slot of <see cref="Of"/> for whose item it stands. They keep the item, and are shown without it while the prop is away from them.</summary>
    public string? StandsFor
    {
        get => _actor?.StandsFor;
        init => _actor = value is null ? _actor : (_actor ?? new()) with { StandsFor = value };
    }

    /// <summary>The role of whoever wears what the prop stands for. It goes with <see cref="StandsFor"/>.</summary>
    public string? Of
    {
        get => _actor?.Of;
        init => _actor = value is null ? _actor : (_actor ?? new()) with { Of = value };
    }

    /// <summary>Whether the scene makes what has this role.</summary>
    internal bool IsMade => What is not null || StandsFor is not null;

    // Apart, since most roles have none of it.
    private sealed record Actor
    {
        public DefinitionReference<EntityDefinition>? What { get; init; }

        public Vector3? At { get; init; }

        public float Facing { get; init; }

        public string? On { get; init; }

        public string? StandsFor { get; init; }

        public string? Of { get; init; }
    }

    private readonly Actor? _actor;
}

/// <summary>That everybody whom no step of a scene names is away while it is on, and back afterwards as they were.</summary>
public sealed record EmptyStage
{
    /// <summary>The middle of the stage, or null for everywhere.</summary>
    public Vector3? At { get; init; }

    /// <summary>How far from there they are away, in metres. It goes with <see cref="At"/>.</summary>
    public float? Within { get; init; }

    /// <summary>Whether things are away too: items on the ground, volumes such as doors, and bodies that close the ground such as crates.</summary>
    public bool Things { get; init; }
}

/// <summary>Something that is done when a scene is over.</summary>
public sealed record SceneAfterwards : GameAction
{
    /// <summary>Only after these ends, or null for all.</summary>
    [JsonConverter(typeof(OneOrMoreJsonConverter<SceneEnd>))]
    public IReadOnlyList<SceneEnd>? After { get; init; }
}

/// <summary>What becomes of a scene after the load of a save at a waypoint in which it was on.</summary>
public enum SceneAfterLoad
{
    /// <summary>It goes on where it was.</summary>
    GoesOn,

    /// <summary>It begins from its first step.</summary>
    BeginsAgain,

    /// <summary>It is not on, has not happened, and does nothing afterwards.</summary>
    Ends,
}

/// <summary>What becomes of a scene when somebody it needs goes away.</summary>
public enum SceneWhileAway
{
    /// <summary>It is broken off.</summary>
    BreaksOff,

    /// <summary>It waits, and goes on where it was once all are back.</summary>
    Waits,
}

/// <summary>How a scene ended.</summary>
public enum SceneEnd
{
    /// <summary>Every step was done.</summary>
    Finished,
    /// <summary>The scene was skipped.</summary>
    Skipped,

    /// <summary>Somebody who is needed was lost, a step failed that has to succeed, or something stopped it.</summary>
    BrokenOff,
}
