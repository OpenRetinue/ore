// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Diagnostics.CodeAnalysis;
using System.Numerics;
using Ore.Content;
using Ore.Narrative.Scenes.Planning;
using Ore.Narrative.Scenes.Running;
using Ore.Simulation;
using Ore.Simulation.Commands;
using Ore.Simulation.Facts;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Narrative.Scenes;

/// <content>How a scene fades the picture and changes the light.</content>
public sealed partial class LevelScenes
{
    /// <summary>Finds a light of the content by its id, or null if there is none.</summary>
    public Lighting? FindLight(DefinitionId id) => _lights.TryGet(id, out Lighting? light) ? light : null;

    /// <summary>Whether a light of the content has fog.</summary>
    public bool HasFog => _lights.All.Any(static light => light.Fog is { Density: > 0 } or { End: not null });

    /// <summary>Whether a light of the content has fog of one of the two kinds.</summary>
    /// <param name="withEnds">Whether that between two ends is meant, or that with a density.</param>
    public bool HasFogOfKind(bool withEnds) => _lights.All.Any(light => light.Fog is { } fog && (withEnds ? fog.End : fog.Density) is not null);

    /// <summary>Finds the fades that somebody sees: the last is what counts now, and before it are those from which it still goes there.</summary>
    /// <param name="world">The world.</param>
    /// <param name="who">A member of a group, the group itself, or somebody without one.</param>
    /// <param name="found">Gets them in place of what it has, or none if no scene that has their camera has faded.</param>
    public void FindFades(WorldView world, EntityId who, List<SceneFade> found)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(found);
        found.Clear();
        using RentedList<ShownStep> changes = new();
        if (!TryFindSeen(world, who, SceneChannel.Fade, changes.List, out EntityId run, out ScenePlan? plan))
        {
            return;
        }
        foreach (ShownStep change in changes.List)
        {
            SceneChange fade = plan.Showing[change.Number].Step.Fade!;
            found.Add(new(run, PictureColor.TryRead(fade.To, out Vector3 color) ? color : null, fade, change.Since));
        }
    }

    /// <summary>Finds the changes of the light that somebody sees, as <see cref="FindFades"/>.</summary>
    /// <param name="world">The world.</param>
    /// <param name="who">A member of a group, the group itself, or somebody without one.</param>
    /// <param name="found">Gets them in place of what it has, or none if no scene that has their camera has changed the light.</param>
    public void FindLights(WorldView world, EntityId who, List<SceneLight> found)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(found);
        found.Clear();
        using RentedList<ShownStep> changes = new();
        if (!TryFindSeen(world, who, SceneChannel.Light, changes.List, out EntityId run, out ScenePlan? plan))
        {
            return;
        }
        FactScope scope = RentScopeOf(world, run, []);
        foreach (ShownStep change in changes.List)
        {
            SceneChange light = plan.Showing[change.Number].Step.Light!;
            Lighting? lighting = FindLight(light.To);
            found.Add(new(run, lighting, light, change.Since, plan.Scene.CameraReturns) { SunFrom = lighting?.Sun?.From is { } from ? WrittenPlace.FindDirection(from, scope) : null });
        }
        scope.Return();
    }

    internal Lighting? FindLight(string name) => DefinitionId.TryCreate(name, out DefinitionId id) ? FindLight(id) : null;

    // What the scene that has the camera of somebody shows them in one channel.
    private bool TryFindSeen(WorldView world, EntityId who, SceneChannel channel, List<ShownStep> found, out EntityId run, [NotNullWhen(true)] out ScenePlan? plan)
    {
        ReadOnlySpan<HeldClaim> claims = world.GetClaims(world.TryGetGroup(who, out EntityId group) ? group : who, Camera);
        run = claims.IsEmpty ? default : claims[0].Rule;
        plan = PlanOf(world, run);
        if (plan is null)
        {
            return false;
        }
        world.GetList(run, ShownSteps, found);
        for (int index = found.Count - 1; index >= 0; index--)
        {
            if (plan.Showing[found[index].Number].Channel != channel)
            {
                found.RemoveAt(index);
            }
        }
        return true;
    }
}
