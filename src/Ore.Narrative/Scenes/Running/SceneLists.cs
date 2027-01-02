// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation;
using Ore.Simulation.State;

namespace Ore.Narrative.Scenes.Running;

/// <summary>What a world keeps for the lists that the rules of scenes look at.</summary>
internal sealed class SceneLists
{
    public static SceneLists Of(WorldView world) => world.PerWorld<SceneLists>();

    public List<EntityId> Parts { get; } = [];

    public List<EntityId> Group { get; } = [];

    public List<EntityId> Lines { get; } = [];

    public List<EntityId> Attached { get; } = [];

    public List<EntityId> Found { get; } = [];

    public List<EntityId> OnStage { get; } = [];

    public List<StageEntry> Stage { get; } = [];

    public List<ShownStep> Shown { get; } = [];

    public List<SceneGift> Gifts { get; } = [];

    public List<SceneCount> Counts { get; } = [];

    public List<SceneMember> Cast { get; } = [];

    public (string, EntityId)[] Roles { get; set; } = [];
}
