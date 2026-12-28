// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Navigation;

namespace Ore.Simulation.Movement;

/// <summary>
/// Walks along the corners of a path. Distances to corners and to the goal are horizontal, since the height comes from
/// the ground.
/// </summary>
public static class PathFollowing
{
    /// <summary>Finds where the walker is on its path. Call it once in each step, before the walker moves.</summary>
    /// <param name="navigator">Knows the ground.</param>
    /// <param name="agentType">The walker's kind, from <see cref="INavigator.AddAgentType"/>.</param>
    /// <param name="corners">The path, with its start first.</param>
    /// <param name="place">Where the walker is.</param>
    /// <param name="stepMeters">How far it walks in this step.</param>
    /// <param name="seconds">How long a step is.</param>
    /// <param name="settings">When it stops without having arrived.</param>
    /// <param name="progress">How far it has come, which is brought up to date.</param>
    public static WalkStatus Update(
        INavigator navigator,
        int agentType,
        ReadOnlySpan<NavigationPlace> corners,
        NavigationPlace place,
        float stepMeters,
        float seconds,
        WalkSettings settings,
        ref PathProgress progress)
    {
        ArgumentOutOfRangeException.ThrowIfZero(corners.Length, nameof(corners));
        ArgumentOutOfRangeException.ThrowIfLessThan(progress.NextCorner, 1, nameof(progress));
        Vector3 position = place.Position;
        while (progress.NextCorner < corners.Length - 1
            && IsDone(navigator, agentType, corners, progress.NextCorner, place, stepMeters))
        {
            // Leaving out a corner makes the rest shorter, which is not coming forward.
            float before = LengthLeft(corners, progress, position);
            progress = progress with { NextCorner = progress.NextCorner + 1 };
            float saved = before - LengthLeft(corners, progress, position);
            progress = progress with { LeastMetersLeft = progress.LeastMetersLeft - saved };
        }
        // A path may lead past its goal, on the other side of a wall, so the goal counts on the last way only.
        float toGoal = progress.NextCorner < corners.Length - 1
            ? float.PositiveInfinity
            : Flat(corners[^1].Position - position).Length();
        if (toGoal <= Math.Max(Reached, settings.ArrivalMeters))
        {
            progress = progress with { StayedSeconds = 0 };
            return WalkStatus.Arrived;
        }
        // Each new path has another length, so only the place makes sure that a walk ends.
        float stay = Math.Min(MostStay, 0.5f * stepMeters / seconds * settings.BlockedSeconds);
        progress = progress.StayedSeconds > 0 && Vector3.Distance(progress.StayedAt, position) <= stay
            ? progress with { StayedSeconds = progress.StayedSeconds + seconds }
            : progress with { StayedAt = position, StayedSeconds = seconds };
        if (progress.StayedSeconds >= settings.BlockedSeconds)
        {
            return toGoal <= settings.NearGoalMeters ? WalkStatus.StoppedNearGoal : WalkStatus.Stalled;
        }

        float left = LengthLeft(corners, progress, position);
        if (left < progress.LeastMetersLeft - settings.LeastProgressMeters)
        {
            progress = progress with { LeastMetersLeft = left, StalledSeconds = 0, HeldUpSeconds = 0 };
            return WalkStatus.Walking;
        }
        bool waited = !ForcesItsWay(progress, settings);
        bool isNearGoal = toGoal <= settings.NearGoalMeters;
        progress = progress with
        {
            StalledSeconds = progress.StalledSeconds + seconds,
            // Whoever is pushed away starts anew, or their walk would end on the way back. Whoever is jostled about does not.
            HeldUpSeconds = left > progress.LeastMetersLeft + settings.NearGoalMeters ? 0 : progress.HeldUpSeconds + seconds,
        };
        // Asking the navigator in each step would be too much for a crowd, so it is asked before each push.
        if (waited && ForcesItsWay(progress, settings)
            && !navigator.IsClear(agentType, [place, corners[Math.Min(progress.NextCorner, corners.Length - 1)]]))
        {
            return WalkStatus.OffPath;
        }
        bool hasStalled = progress.StalledSeconds >= settings.StallSeconds;
        if (isNearGoal && (hasStalled || progress.HeldUpSeconds >= settings.NearGoalSeconds))
        {
            return WalkStatus.StoppedNearGoal;
        }
        return hasStalled ? WalkStatus.Stalled : WalkStatus.Walking;
    }

    /// <summary>
    /// Gives the progress on a new path that replaces the one a walker is on, also if the goal has moved. The walker
    /// keeps for how long it has been stuck and how far it is from the best that it has reached, so a new path by
    /// itself is neither a step forward nor one back. The first 25 cm of a detour do not count as coming forward.
    /// </summary>
    /// <param name="progress">How far it has come on the old path.</param>
    /// <param name="oldCorners">The old path, or nothing if there was none.</param>
    /// <param name="newCorners">The new path, with its start first.</param>
    /// <param name="position">Where the walker is.</param>
    public static PathProgress ContinueOnNewPath(
        PathProgress progress,
        ReadOnlySpan<NavigationPlace> oldCorners,
        ReadOnlySpan<NavigationPlace> newCorners,
        Vector3 position)
    {
        ArgumentOutOfRangeException.ThrowIfZero(newCorners.Length, nameof(newCorners));
        if (oldCorners.IsEmpty)
        {
            return PathProgress.Start;
        }
        ArgumentOutOfRangeException.ThrowIfLessThan(progress.NextCorner, 1, nameof(progress));
        float oldLeft = LengthLeft(oldCorners, progress, position);
        float newLeft = LengthLeft(newCorners, PathProgress.Start, position);
        float goalMoved = Flat(newCorners[^1].Position - oldCorners[^1].Position).Length();
        float slidBack = Math.Clamp(newLeft - oldLeft - goalMoved, 0, MostSlidBack);
        return progress with
        {
            NextCorner = PathProgress.Start.NextCorner,
            LeastMetersLeft = newLeft - (oldLeft - progress.LeastMetersLeft) - slidBack,
        };
    }

    /// <summary>Where the walker would go if nobody were in the way: straight to its next corner, and in this step no
    /// farther.</summary>
    /// <param name="corners">The path.</param>
    /// <param name="position">Where the walker is.</param>
    /// <param name="metersPerSecond">How fast it walks.</param>
    /// <param name="seconds">How long a step is.</param>
    /// <param name="progress">How far it has come.</param>
    public static Vector3 GetWantedVelocity(
        ReadOnlySpan<NavigationPlace> corners,
        Vector3 position,
        float metersPerSecond,
        float seconds,
        PathProgress progress)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(seconds);
        Vector3 toCorner = Flat(NextCorner(corners, progress) - position);
        float distance = toCorner.Length();
        return distance > 0 ? toCorner * Math.Min(metersPerSecond / distance, 1 / seconds) : Vector3.Zero;
    }

    /// <summary>Whether a walker that does not come forward pushes through now, as
    /// <see cref="IAvoidance.ProposeVelocity"/> asks. It waits and pushes by turns.</summary>
    public static bool ForcesItsWay(PathProgress progress, WalkSettings settings) =>
        progress.StalledSeconds % (settings.WaitSeconds + settings.ForceSeconds) >= settings.WaitSeconds;

    /// <summary>
    /// Moves a walker over the ground for one step. If avoidance would take it off the ground, it goes where it wants
    /// instead, because its path is known to be walkable.
    /// </summary>
    /// <param name="navigator">Knows the ground.</param>
    /// <param name="agentType">The walker's kind, from <see cref="INavigator.AddAgentType"/>.</param>
    /// <param name="place">Where it is.</param>
    /// <param name="velocity">What avoidance proposes.</param>
    /// <param name="wantedVelocity">
    /// What <see cref="GetWantedVelocity"/> gives, after <see cref="Avoidance.KeepOut"/> if somebody nearby keeps its
    /// place. Otherwise the walker goes through them where avoidance would take it off the ground.
    /// </param>
    /// <param name="seconds">How long a step is.</param>
    public static NavigationPlace Move(
        INavigator navigator,
        int agentType,
        NavigationPlace place,
        Vector3 velocity,
        Vector3 wantedVelocity,
        float seconds)
    {
        Vector3 target = place.Position + (velocity * seconds);
        NavigationPlace reached = navigator.MoveAlong(agentType, place, target);
        return Flat(target - reached.Position).Length() <= Tolerance
            ? reached
            : navigator.MoveAlong(agentType, place, place.Position + (wantedVelocity * seconds));
    }

    // In metres. A navigator may round the point that it reaches.
    private const float Tolerance = 1e-3f;

    // In metres. A walker that waits can slide back behind a corner. The old path then leads through the wall and is
    // too short, and making up for the difference is not coming forward. A path that is longer by more is a detour.
    private const float MostSlidBack = 0.25f;

    // In metres. A walker that goes no farther than this has stayed in its place. A slow one has to go half of what it
    // can walk in the time.
    private const float MostStay = 1;

    // In metres. Nearer than this, a walker is at a corner.
    private const float Reached = 1e-2f;

    // Corners lie at walls. A walker that is near one, or was pushed past it, goes on only if the way is clear from there.
    private static bool IsDone(
        INavigator navigator,
        int agentType,
        ReadOnlySpan<NavigationPlace> corners,
        int corner,
        NavigationPlace place,
        float stepMeters)
    {
        Vector3 toCorner = Flat(corners[corner].Position - place.Position);
        float distance = toCorner.Length();
        if (distance <= Reached)
        {
            return true;
        }
        Vector3 way = Flat(corners[corner].Position - corners[corner - 1].Position);
        NavigationPlace next = corners[corner + 1];
        if ((distance > stepMeters && Vector3.Dot(toCorner, way) > 0) || !navigator.IsClear(agentType, [place, next], out float cost))
        {
            return false;
        }
        // A corner can also lie at dear ground, through which the line would cut.
        return cost <= Vector3.Distance(place.Position, next.Position)
            || !navigator.IsClear(agentType, [place, corners[corner], next], out float overCorner)
            || cost <= overCorner;
    }

    private static float LengthLeft(
        ReadOnlySpan<NavigationPlace> corners, PathProgress progress, Vector3 position)
    {
        float length = Flat(NextCorner(corners, progress) - position).Length();
        for (int corner = progress.NextCorner + 1; corner < corners.Length; corner++)
        {
            length += Flat(corners[corner].Position - corners[corner - 1].Position).Length();
        }
        return length;
    }

    private static Vector3 NextCorner(ReadOnlySpan<NavigationPlace> corners, PathProgress progress) =>
        corners[Math.Min(progress.NextCorner, corners.Length - 1)].Position;

    private static Vector3 Flat(Vector3 value) => value with { Y = 0 };
}
