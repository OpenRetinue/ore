// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;

namespace Ore.Presentation.Scenes;

/// <summary>What is sharp on the way from one focus to another, which can both move. The default is no focus: all is sharp.</summary>
/// <param name="Points">The points that it is on, each times its share.</param>
/// <param name="ShareOfPoints">The sum of these shares.</param>
/// <param name="Meters">The distances that are given as such, each times its share.</param>
/// <param name="Blur">How soft the rest is.</param>
internal readonly record struct LensFocus(Vector3 Points, float ShareOfPoints, float Meters, float Blur)
{
    private const float LeastMeters = 0.1f;

    private bool IsThere => ShareOfPoints > 0 || Meters > 0;

    public static LensFocus Of(in ShotPoint point) => point.Focus is not { } focus ? default : focus.On is { } on ? new(on, 1, 0, focus.Blur) : new(default, 0, focus.Meters, focus.Blur);

    public static LensFocus Lerp(in LensFocus one, in LensFocus two, float share) =>
        !one.IsThere ? two with { Blur = two.Blur * share }
        : !two.IsThere ? one with { Blur = one.Blur * (1 - share) }
        : new(Vector3.Lerp(one.Points, two.Points, share), float.Lerp(one.ShareOfPoints, two.ShareOfPoints, share), float.Lerp(one.Meters, two.Meters, share), float.Lerp(one.Blur, two.Blur, share));

    /// <summary>How far away it is from a camera along its line of sight, or null if everything is sharp.</summary>
    public float? DistanceFrom(Vector3 position, Quaternion orientation) => !(Blur > 0 && IsThere) ? null
        : MathF.Max(LeastMeters, Vector3.Dot(Points - (ShareOfPoints * position), Vector3.Transform(-Vector3.UnitZ, orientation)) + Meters);
}
