// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Navigation;
using Ore.Simulation;

namespace Ore.AI.Fleeing;

/// <summary>Finds where somebody can run from a danger.</summary>
public static class FleeSearch
{
    // In metres. Somebody who stands on the danger has no direction away from it, and two ends this near are equally far.
    private const float LeastApart = 1e-3f;

    /// <summary>
    /// Tries straight ways away from the danger and to both sides. Of those that are long enough and end at an acceptable
    /// place, the one that ends farthest from the danger wins. Ways that lead past the danger are tried only if it is near
    /// and no other way was found.
    /// </summary>
    /// <param name="moveAlong">How far they get on a straight way to a point, such as <see cref="WorldView.MoveAlong"/>.</param>
    /// <param name="place">Where they are.</param>
    /// <param name="facing">The way they look, for when they stand right on the danger.</param>
    /// <param name="danger">Where the danger is.</param>
    /// <param name="turnsRightFirst">
    /// Which of two ways that are equally good wins. Draw it, or a whole group runs to the same side.
    /// </param>
    /// <param name="settings">The distances.</param>
    /// <param name="isAcceptable">Whether somebody may run to a place, such as because no other enemy is near it.</param>
    /// <param name="goal">Where to run, or the present place.</param>
    public static FleeAnswer Find(
        Func<Vector3, NavigationPlace> moveAlong, NavigationPlace place, Vector3 facing, Vector3 danger, bool turnsRightFirst,
        FleeSettings settings, Func<NavigationPlace, bool>? isAcceptable, out NavigationPlace goal)
    {
        ArgumentNullException.ThrowIfNull(moveAlong);
        return Find(
            (moveAlong, isAcceptable),
            static (ways, target) => ways.moveAlong(target),
            place,
            facing,
            danger,
            turnsRightFirst,
            settings,
            isAcceptable is null ? null : static (ways, end) => ways.isAcceptable!(end),
            out goal);
    }

    /// <summary>As the other, with what the two functions read passed to them, so that they can be static and nobody allocates for a
    /// search, such as in a choice of a brain.</summary>
    /// <typeparam name="TState">What the functions read, such as the world and the one who runs.</typeparam>
    /// <param name="state">Passed to both functions.</param>
    /// <param name="moveAlong">How far they get on a straight way to a point.</param>
    /// <param name="place">Where they are.</param>
    /// <param name="facing">The way they look, for when they stand right on the danger.</param>
    /// <param name="danger">Where the danger is.</param>
    /// <param name="turnsRightFirst">Which of two ways that are equally good wins.</param>
    /// <param name="settings">The distances.</param>
    /// <param name="isAcceptable">Whether somebody may run to a place.</param>
    /// <param name="goal">Where to run, or the present place.</param>
    public static FleeAnswer Find<TState>(
        TState state, Func<TState, Vector3, NavigationPlace> moveAlong, NavigationPlace place, Vector3 facing, Vector3 danger,
        bool turnsRightFirst, FleeSettings settings, Func<TState, NavigationPlace, bool>? isAcceptable, out NavigationPlace goal)
    {
        ArgumentNullException.ThrowIfNull(moveAlong);
        ArgumentNullException.ThrowIfNull(settings);
        goal = place;
        Vector2 from = Flat(place.Position);
        Vector2 away = from - Flat(danger);
        float apart = away.Length();
        away = apart > LeastApart ? away / apart : Vector2.Normalize(-Flat(facing));
        if (!float.IsFinite(away.X))
        {
            away = Vector2.UnitX;
        }

        bool isNear = apart < settings.SafeDistance;
        int half = settings.Directions / 2;
        float farthest = apart;
        for (int step = 0; step <= half; step++)
        {
            // From here on the ways lead past the danger.
            if (step * 2 > half && (!isNear || goal != place))
            {
                break;
            }
            float angle = MathF.PI * step / half;
            int sides = step == 0 || step == half ? 1 : 2;
            for (int side = 0; side < sides; side++)
            {
                float turn = side == 0 == turnsRightFirst ? angle : -angle;
                Vector2 direction = Vector2.Transform(away, Matrix3x2.CreateRotation(turn));
                Vector3 target = place.Position + (new Vector3(direction.X, 0, direction.Y) * settings.Distance);
                NavigationPlace end = moveAlong(state, target);
                Vector2 reached = Flat(end.Position);
                float distance = Vector2.Distance(reached, Flat(danger));
                if (distance > farthest + LeastApart
                    && Vector2.Distance(from, reached) >= settings.LeastDistance
                    && isAcceptable?.Invoke(state, end) != false)
                {
                    goal = end;
                    farthest = distance;
                }
            }
        }
        return goal != place ? FleeAnswer.Run : isNear ? FleeAnswer.Cornered : FleeAnswer.Stay;
    }

    private static Vector2 Flat(Vector3 point) => new(point.X, point.Z);
}
