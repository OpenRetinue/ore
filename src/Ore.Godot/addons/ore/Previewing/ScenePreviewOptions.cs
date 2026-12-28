// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

#nullable enable

using System;
using Ore.Content;
using Ore.Presentation.Scenes;
using Ore.Presentation.Talking;
using Ore.Simulation;
using Ore.Simulation.Definitions;
using Ore.Simulation.State;

namespace Ore.Godot;

/// <summary>What a game gives to a <see cref="ScenePreview"/>.</summary>
/// <param name="host">Shows the world in which the scene is played.</param>
/// <param name="scenes">The scenes that the player sees.</param>
public sealed class ScenePreviewOptions(WorldHost host, ScenesView scenes)
{
    /// <summary>Shows the world in which the scene is played.</summary>
    public WorldHost Host { get; } = host;

    /// <summary>The scenes that the player sees.</summary>
    public ScenesView Scenes { get; } = scenes;

    /// <summary>Who sets the scene off, or the default for nobody.</summary>
    public EntityId Activator { get; init; }

    /// <summary>The talks of the player, which go on by themselves, or null.</summary>
    public ConversationPresenter? Talks { get; init; }

    /// <summary>Whether all is loaded and awake that the scene needs, as for <see cref="SceneFastForward"/>. Without it nothing is waited for.</summary>
    public Func<World, bool>? IsReady { get; init; }

    /// <summary>Does what the scene needs before it begins, such as who stands where and that the HUD is hidden.</summary>
    public Action<World, DefinitionId>? Prepare { get; init; }

    /// <summary>Begins the scene anew without a new load of the game: takes the files that differ, makes and shows a fresh world and calls <see cref="ScenePreview.Play"/>, all before it returns.
    /// False means that it cannot, and then the scene of the game is loaded again, as without this function.</summary>
    /// <remarks>An exception is a fault, and so is an error in the log if <see cref="ScenePreview.Play"/> was not called. If the fault comes before the fresh world is shown, the world before stays
    /// to be seen, and the function is asked again after the next change, with all files that differ by then.</remarks>
    public Func<ContentChanges, bool>? Restart { get; init; }

    /// <summary>Says what somebody with a role does, for the lines under a picture, or null for the words of ORE.</summary>
    public Func<World, EntityId, string?>? Describe { get; init; }

    /// <summary>The kinds of the game, by which the list names somebody who has no role and no name in the level. Without it they have none there.</summary>
    public EntityDefinitions? Entities { get; init; }

    /// <summary>The models of the bodies, whose clips say when a foot comes down. Without it the list has no steps.</summary>
    public BodyModels? Models { get; init; }
}
