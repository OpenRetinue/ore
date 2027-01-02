// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text.Json.Serialization;
using Ore.Content;
using Ore.Narrative.Scenes.Planning;
using Ore.Narrative.Scenes.Running;
using Ore.Simulation.Commands;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Narrative.Scenes;

/// <summary>Plays a scene. It belongs to the world. If somebody who is needed is not free, it waits or is refused, as the scene says.</summary>
/// <param name="Scene">The scene.</param>
public sealed record PlayScene(DefinitionId Scene) : RuleParameters
{
    /// <summary>Who sets it off, or the default for nobody.</summary>
    public EntityId Activator { get; init; }

    /// <summary>Where the <see cref="SceneDefinition.Origin"/> of the scene comes to lie, so that all its places are moved and turned with it, or null for where it was written.</summary>
    public PlaceOrigin? Origin { get; init; }

    /// <summary>Where it goes on after the load of a save at a waypoint, or null for its first step.</summary>
    [JsonInclude]
    internal ScenePlace? Place { get; init; }

    /// <summary>Whether it was on in a save at a waypoint, so that it is lost if it gives up.</summary>
    [JsonInclude]
    internal bool IsOfSave { get; init; }
}

internal readonly record struct PlayState
{
    /// <summary>The scene at work, or null while it waits for its people.</summary>
    public WeakId? Run { get; init; }

    public bool IsDone { get; init; }

    public bool IsSkipped { get; init; }

    /// <summary>Whether it ends since a <see cref="PlayAgain"/> waits in its place.</summary>
    public bool IsPutAside { get; init; }

    /// <summary>The <see cref="SceneStage"/>, or null for a scene without one.</summary>
    public WeakId? Stage { get; init; }

    /// <summary>Whether the stage is ready, so that the scene waits only for its people.</summary>
    public bool IsStageReady { get; init; }
}

/// <summary>Who has a role.</summary>
internal sealed record SceneMember(string Role, EntityId Who, bool IsHeld);

/// <summary>A scene at work, with everybody who takes part. It holds them, and all that the scene starts ends with it.</summary>
/// <param name="Scene">The scene.</param>
/// <param name="Activator">Who set it off.</param>
/// <param name="Cast">Who takes part.</param>
/// <param name="Camera">The group, or somebody without one, whose camera it has, or the default for none.</param>
/// <param name="Origin">As <see cref="ScenePlan.FindOrigin"/> gives it.</param>
internal sealed record RunScene(DefinitionId Scene, EntityId Activator, IReadOnlyList<SceneMember> Cast, EntityId Camera, PlaceOrigin? Origin) : RuleParameters
{
    /// <summary>As <see cref="PlayScene.Place"/>.</summary>
    public ScenePlace? From { get; init; }
}

internal readonly record struct RunState
{
    /// <summary>How often each signal came.</summary>
    public string? Signals { get; init; }

    /// <summary>The moments that are there, one bit for each.</summary>
    public UInt128 Moments { get; init; }

    /// <summary>The roles that the scene does not hold and does without for now, one bit for each: those let go, and those that a later step holds.</summary>
    public UInt128 Free { get; init; }

    /// <summary>What everybody under control was given, one bit for each step that attaches.</summary>
    public ulong Gifts { get; init; }

    /// <summary>Where people were at moments, see <see cref="KeptPoints"/>.</summary>
    public string? Places { get; init; }

    /// <summary>Whether a step has given the camera back.</summary>
    public bool IsCameraBack { get; init; }

    /// <summary>What has failed in steps that repeat, one line for each step and kind of failure, so that it is reported once.</summary>
    public string? Failures { get; init; }
}

/// <summary>Keeps somebody in a scene for as long as they can take part.</summary>
/// <param name="Run">The scene at work.</param>
/// <param name="Role">Their role, or null for somebody who is there since the scene takes control.</param>
internal sealed record InScene(EntityId Run, string? Role) : RuleParameters;

/// <summary>Goes through steps one after the other.</summary>
/// <param name="Run">The scene at work.</param>
/// <param name="Parent">Who waits for it: the scene or another line.</param>
/// <param name="Line">Its place in the content.</param>
/// <param name="Signals">How often each signal was used before it began.</param>
internal sealed record SceneLine(EntityId Run, EntityId Parent, string Line, string? Signals) : RuleParameters, IPartOfGiver
{
    /// <summary>Where it goes on after the load of a save at a waypoint, or null for its first step.</summary>
    public SavedLine? From { get; init; }

    EntityId IPartOfGiver.Giver => Run;
}

internal readonly record struct LineState
{
    public int Index { get; init; }

    /// <summary>The rule whose end it waits for.</summary>
    public WeakId? Order { get; init; }

    /// <summary>Whether it has ended that rule, as it took too long.</summary>
    public bool IsLate { get; init; }

    /// <summary>Whether it has ended that rule, as the moment for it came.</summary>
    public bool IsMet { get; init; }

    /// <summary>How many lines have not ended that it has started.</summary>
    public int Open { get; init; }

    /// <summary>Whether one of them is done.</summary>
    public bool HasFirst { get; init; }

    /// <summary>Whether the last step has failed.</summary>
    public bool HasFailed { get; init; }

    /// <summary>Whether the step is for somebody who takes no part, since they are or were away. Then nothing waits for what it starts, and a refusal is no failure.</summary>
    public bool IsForAbsent { get; init; }

    /// <summary>How many times the step has been tried again after a refusal.</summary>
    public int Retried { get; init; }

    public string? Signals { get; init; }

    /// <summary>How often each signal had come when the last round of a "repeat" ended, or null before that. The next round waits for new ones.</summary>
    public string? Heard { get; init; }

    /// <summary>The next that is due in a timeline.</summary>
    public int Next { get; init; }

    /// <summary>The tick in which the step began.</summary>
    public long Since { get; init; }
}

/// <summary>Does what a scene does afterwards, and ends.</summary>
internal sealed record EndScene(DefinitionId Scene, SceneEnd How, EntityId Activator, IReadOnlyList<SceneMember> Cast) : RuleParameters
{
    public string? Why { get; init; }

    /// <summary>The roles that the scene held when it was skipped, for its <see cref="ScenePlan.LastMovements"/>.</summary>
    public IReadOnlyList<string> Held { get; init; } = [];

    /// <summary>As <see cref="RunState.Places"/>.</summary>
    public string? Places { get; init; }

    /// <summary>As <see cref="RunScene.Origin"/>.</summary>
    public PlaceOrigin? Origin { get; init; }

    /// <summary>The stage that it closes once everybody is where their last movement leads, or null if that is closed already.</summary>
    public WeakId? Stage { get; init; }
}

internal readonly record struct SceneCount(string Scene, int Times);

[JsonSourceGenerationOptions(Converters = [typeof(Vector3JsonConverter)])]
[JsonSerializable(typeof(PlayState))]
[JsonSerializable(typeof(PlayAgainState))]
[JsonSerializable(typeof(StageState))]
[JsonSerializable(typeof(StageEntry))]
[JsonSerializable(typeof(ShownStep))]
[JsonSerializable(typeof(SceneGift))]
[JsonSerializable(typeof(RunState))]
[JsonSerializable(typeof(LineState))]
[JsonSerializable(typeof(SceneCount))]
[JsonSerializable(typeof(SavedScenes))]
internal sealed partial class SceneForms : JsonSerializerContext;
