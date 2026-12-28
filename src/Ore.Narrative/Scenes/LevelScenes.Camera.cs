// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Content;
using Ore.Narrative.Scenes.Planning;
using Ore.Narrative.Scenes.Running;
using Ore.Simulation;
using Ore.Simulation.Commands;
using Ore.Simulation.Facts;
using Ore.Simulation.Orders;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Narrative.Scenes;

/// <content>Where a scene has somebody look.</content>
public sealed partial class LevelScenes
{
    /// <summary>Gives where a scene has somebody look, and returns false if none does, or if that is not there.</summary>
    /// <param name="world">The world.</param>
    /// <param name="who">A member of a group, the group itself, or somebody without one.</param>
    /// <param name="camera">Where to look.</param>
    public bool TryGetCamera(WorldView world, EntityId who, out SceneCamera camera)
    {
        using RentedList<SceneCamera> found = new();
        FindCameras(world, who, found.List);
        camera = found.List.Count > 0 ? found.List[^1] : default;
        return found.List.Count > 0 && !camera.View.At.IsNowhere;
    }

    /// <summary>Finds where a scene has somebody look: the last is what counts now, and before it are those from which it still flies. One of which what it looks
    /// at is gone is among them.</summary>
    /// <param name="world">The world.</param>
    /// <param name="who">A member of a group, the group itself, or somebody without one.</param>
    /// <param name="found">Gets them in place of what it has, or none if no scene has somebody look.</param>
    public void FindCameras(WorldView world, EntityId who, List<SceneCamera> found)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(found);
        found.Clear();
        using RentedList<ShownStep> looks = new();
        if (!TryFindSeen(world, who, SceneChannel.Camera, looks.List, out EntityId run, out ScenePlan? plan))
        {
            return;
        }
        foreach (ShownStep look in looks.List)
        {
            PlannedStep planned = plan.Showing[look.Number];
            FactScope scope = RentScopeOf(world, run, planned.NamesInView);
            CameraView[] through = planned.ViewsOnTheWay.Count > 0 ? FindPassed(scope, planned) : [];
            found.Add(new SceneCamera(run, FindView(scope, planned.View!, look), look.Since, planned.Step.SecondsUntilNext, planned.Step.Flight, through, plan.Scene.CameraReturns)
            {
                Step = look.Number,
                Start = planned.ViewAtStart is { } start ? FindView(scope, start) : null,
            });
            scope.Return();
        }
    }

    /// <summary>Finds what a step shows as it begins, with null for a place that is found at each look, or is gone.</summary>
    internal ShownStep FindShown(WorldView world, EntityId run, PlannedStep step)
    {
        string? kept = world.TryGetState(run, out RunState state) ? state.Places : null;
        FactScope scope = RentScopeOf(world, run, step.NamesInView);
        ShownStep shown = new(step.Number, world.Tick, Find(step.View?.At, PlannedView.Look), Find(step.View?.From, PlannedView.Origin), world.Tick);
        scope.Return();
        return shown;

        Vector3? Find(WrittenPlace? place, string argument) => place?.IsFoundOnce == true ? FindPoint(scope, place, step.KeptAs(argument), kept) : null;
    }

    /// <summary>Finds where the first of several goes who set out together, or null if that is gone or its moment has not come.</summary>
    internal Vector3? FindGoal(WorldView world, EntityId run, PlannedCompany company, IReadOnlyList<EntityId> all, string? kept)
    {
        FactScope scope = RentScopeOf(world, run, [.. company.Goal.Names.Distinct()]);
        Vector3? goal = FindPoint(scope, company.Goal, company.KeptGoal, kept) ?? (company.Goal.Form == PlaceForms.Name ? PlacesTogether.FindEnd(world, all, company.Goal.FindFirst(scope) ?? default) : null);
        scope.Return();
        return goal;
    }

    private static Vector3? FindPoint(FactScope scope, WrittenPlace place, int? number, string? kept) =>
        number is { } one ? KeptPoints.TryGet(kept, one, out Vector3 point) ? point : null : place.Find(scope)?.Point;

    /// <summary>Where somebody or something of a scene is, or null if they are not there.</summary>
    internal Vector3? FindPosition(WorldView world, EntityId run, string name) =>
        world.TryGetPosition(FindInScene(world, run, name), out Vector3 position) ? position : null;

    private static CameraView[] FindPassed(FactScope scope, PlannedStep planned) => [.. planned.ViewsOnTheWay.Select(view => FindView(scope, view))];

    private static CameraView FindView(FactScope scope, PlannedView view, in ShownStep look = default) =>
        new(FindPlace(scope, view.At, look.At), FindPlace(scope, view.From, look.From), view.FieldOfView, view.Roll)
        {
            ShareOfTime = view.ShareOfTime,
            Focus = view.Focus is { } focus ? new(FindPlace(scope, view.FocusOn, null), focus.Meters, focus.Blur) : null,
        };

    // One that is found once was found as its step began. Without those from whom, the height is not known.
    private static CameraPlace FindPlace(FactScope scope, WrittenPlace? place, Vector3? foundOnce) =>
        place?.IsFoundOnce == true ? place.FindFirst(scope) is { } from ? new(default, foundOnce) { HeightOf = from } : default
            : place?.Find(scope) is { } found ? new(found.First.Of, found.Point ?? found.First.Point) { Bone = found.First.Bone, Offset = place.Offset, Second = found.Second, Share = found.Share }
            : default;
}
