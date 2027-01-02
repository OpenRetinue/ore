// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Narrative.Scenes.Running;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Narrative.Scenes;

/// <summary>A scene is over, and all that it does afterwards is done. The world is told.</summary>
/// <param name="World">The entity of the world.</param>
/// <param name="Scene">The scene.</param>
/// <param name="How">How it ended.</param>
/// <param name="Activator">Who set it off, or the default for nobody.</param>
/// <param name="Why">Why it was broken off, or null.</param>
public readonly record struct SceneEnded(EntityId World, DefinitionId Scene, SceneEnd How, EntityId Activator, Refusal? Why);

/// <summary>Asks for a scene to be skipped. It is refused if that scene is not on, or cannot be skipped.</summary>
/// <param name="World">The entity of the world.</param>
/// <param name="Scene">The scene.</param>
/// <param name="By">Who asks, so that rules of the game can refuse it.</param>
public readonly record struct SkipScene(EntityId World, DefinitionId Scene, EntityId By = default);

/// <summary>A scene is broken off. The world is told.</summary>
/// <param name="World">The entity of the world.</param>
/// <param name="Scene">The scene.</param>
/// <param name="Activator">Whose play ends, or the default for all plays of the scene.</param>
public readonly record struct StopScene(EntityId World, DefinitionId Scene, EntityId Activator = default);

/// <summary>A step gives the camera back to the player before the scene ends. The world is told.</summary>
/// <param name="World">The entity of the world.</param>
/// <param name="Scene">The scene.</param>
/// <param name="Whose">The group, or somebody without one, whose camera it was.</param>
/// <param name="Flight">How the view goes back, or null for a cut.</param>
public readonly record struct CameraReturned(EntityId World, DefinitionId Scene, EntityId Whose, SceneFlight? Flight);

/// <summary>The steps of a scene are over.</summary>
internal readonly record struct StepsEnded(EntityId World, EntityId Scene, Refusal? Why);

/// <summary>Somebody can take part no longer.</summary>
internal readonly record struct PersonLost(EntityId World, EntityId Run, EntityId Who, string? Role);

/// <summary>Puts a scene aside until its people are back.</summary>
/// <param name="World">The world.</param>
/// <param name="Scene">The rule that plays it.</param>
/// <param name="Place">Where it goes on.</param>
internal readonly record struct SceneWaits(EntityId World, EntityId Scene, ScenePlace Place);

/// <summary>A step that takes no time is done, with all that follows from it.</summary>
internal readonly record struct StepDone(EntityId World, EntityId Line, int Index);

/// <summary>A line of steps is over.</summary>
internal readonly record struct LineEnded(EntityId World, EntityId Parent, bool IsDone);

/// <summary>A step attaches a rule for as long as the scene lasts.</summary>
internal readonly record struct StepAttaches(EntityId World, EntityId Run, int Number);

/// <summary>The steps of a "repeat" begin a round, by the number of that step.</summary>
internal readonly record struct RoundBegins(EntityId World, EntityId Run, int Number);

/// <summary>Several set out together, in the step of a line with this index.</summary>
internal readonly record struct CompanySetsOut(EntityId World, EntityId Run, string Line, int Index);

/// <summary>A step has failed that may fail again in the next round.</summary>
/// <param name="World">The entity of the world.</param>
/// <param name="Run">The scene at work.</param>
/// <param name="Place">The place of the step.</param>
/// <param name="Why">Why, or null for a fault.</param>
/// <param name="Fault">What was thrown, or null.</param>
internal readonly record struct FailedInRound(EntityId World, EntityId Run, string Place, Refusal? Why, string? Fault);

/// <summary>A step gives the camera back, with this flight or a cut.</summary>
internal readonly record struct StepReturnsCamera(EntityId World, EntityId Run, SceneFlight? Flight);

/// <summary>A step says that a moment is there.</summary>
internal readonly record struct MomentSaid(EntityId World, EntityId Run, int Number);

/// <summary>The moment is there that this line waits for.</summary>
internal readonly record struct MomentCame(EntityId World, EntityId Line, int Number);

/// <summary>A step lets somebody go, by the number of their role.</summary>
internal readonly record struct RoleReleased(EntityId World, EntityId Run, int Role);

/// <summary>A step wants to hold somebody, by the number of their role.</summary>
internal readonly record struct RoleWanted(EntityId World, EntityId Run, EntityId Line, int Index, int Role);

/// <summary>Whether that line has whom its step wants to hold.</summary>
internal readonly record struct RoleAnswered(EntityId World, EntityId Line, int Index, Refusal? Why);

/// <summary>A signal came that this line may wait for.</summary>
internal readonly record struct SignalCame(EntityId World, EntityId Line);

/// <summary>One thing that a scene does afterwards has its turn, or somebody is put where their last movement in it leads.</summary>
internal readonly record struct DoAfterwards(EntityId World, EntityId Rule, int Index, bool IsMovement = false);

/// <summary>The actors of a scene are made, and all is there around them. Or they cannot be, for the reason that it gives.</summary>
internal readonly record struct StageReady(EntityId World, EntityId Play, Refusal? Why = null);

/// <summary>A scene wants to begin: whoever has no part leaves, and the actors come.</summary>
internal readonly record struct StageOpens(EntityId World, EntityId Stage);

/// <summary>That is done.</summary>
internal readonly record struct StageOpen(EntityId World, EntityId Play);

/// <summary>Whom a stage knows from now on.</summary>
internal readonly record struct SetStageEntries(EntityId Stage, StageEntry[] Entries);

/// <summary>A scene is over: its actors go, and everybody comes back.</summary>
internal readonly record struct StageCloses(EntityId World, EntityId Stage);

internal readonly record struct CountScene(EntityId World, DefinitionId Scene);
