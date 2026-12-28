// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

// This is an altered version of DtObstacleAvoidanceQuery of DotRecast (Recast and Detour), under the Zlib licence, whose
// text is in THIRD-PARTY-NOTICES.txt.
// Copyright (c) 2009-2010 Mikko Mononen memon@inside.org
// recast4j copyright (c) 2015-2019 Piotr Piastucki piotr@jtilia.org
// DotRecast Copyright (c) 2023-2024 Choi Ikpil ikpil@naver.com

using System.Numerics;
using System.Runtime.Intrinsics;

namespace Ore.Navigation.DotRecast;

/// <summary>
/// Finds the velocity that avoids others and edges best while it stays near the wanted one. It samples as the adaptive sampling of Detour's crowd does,
/// with the same result to the last bit, but looks at four others at once and passes over samples that cannot be the best.
/// </summary>
internal sealed class VelocitySampler
{
    public const int MostCircles = 16;
    public const int MostEdges = 16;

    // The weights are those of Detour's highest quality. It looks 2.5 s ahead, which makes a crowd at a door wait
    // longer.
    private const float WantedBias = 0.4f;
    private const float WantedWeight = 2;
    private const float CurrentWeight = 0.75f;
    private const float SideWeight = 0.75f;
    private const float ImpactWeight = 2.5f;
    private const float Horizon = 0.5f;
    private const float InverseHorizon = 1 / Horizon;
    private const int Directions = 7;
    private const int Rings = 2;
    private const int Depth = 3;
    private const int PatternSize = 1 + (Directions * Rings);

    // What nobody in the way costs.
    private const float LeastImpact = ImpactWeight * (1 / (0.1f + (Horizon * InverseHorizon)));

    private const int Lanes = 4;

    private static readonly float TurnCos = MathF.Cos(1f / Directions * MathF.PI * 2);
    private static readonly float TurnSin = MathF.Sin(1f / Directions * MathF.PI * 2);
    private static readonly float HalfTurnCos = MathF.Cos(1f / Directions * MathF.PI * 2 * 0.5f);
    private static readonly float HalfTurnSin = MathF.Sin(1f / Directions * MathF.PI * 2 * 0.5f);

    // Of each circle: its velocity, the way to it, the unit vectors to it and across, and how far outside of it the walker is.
    private readonly float[] _velocityX = new float[MostCircles];
    private readonly float[] _velocityZ = new float[MostCircles];
    private readonly float[] _toX = new float[MostCircles];
    private readonly float[] _toZ = new float[MostCircles];
    private readonly float[] _aheadX = new float[MostCircles];
    private readonly float[] _aheadZ = new float[MostCircles];
    private readonly float[] _acrossX = new float[MostCircles];
    private readonly float[] _acrossZ = new float[MostCircles];
    private readonly float[] _outside = new float[MostCircles];
    private readonly Vector2[] _pattern = new Vector2[PatternSize];
    private readonly Edge[] _edges = new Edge[MostEdges];
    private int _circles;
    private int _edgeCount;

    private readonly record struct Edge(Vector2 Way, Vector2 From, bool IsTouched);

    public Vector3 Sample(in AvoidanceAgent walker, ReadOnlySpan<AvoidanceAgent> others, ReadOnlySpan<GroundEdge> edges, float maxSpeed)
    {
        Vector2 velocity = Flat(walker.Velocity);
        Vector2 wanted = Flat(walker.WantedVelocity);
        SetCircles(walker, others[..Math.Min(others.Length, MostCircles)]);
        SetEdges(Flat(walker.Position), edges[..Math.Min(edges.Length, MostEdges)]);
        SetPattern(wanted);
        float inverseSpeed = maxSpeed > 0 ? 1 / maxSpeed : float.MaxValue;
        float mostSquared = (maxSpeed + 0.001f) * (maxSpeed + 0.001f);
        float reach = maxSpeed * (1 - WantedBias);
        Vector2 found = wanted * WantedBias;
        for (int round = 0; round < Depth; round++)
        {
            float least = float.MaxValue;
            Vector2 best = Vector2.Zero;
            foreach (Vector2 offset in _pattern)
            {
                Vector2 candidate = found + (offset * reach);
                if ((candidate.X * candidate.X) + (candidate.Y * candidate.Y) > mostSquared)
                {
                    continue;
                }
                float penalty = Weigh(candidate, velocity, wanted, inverseSpeed, least);
                if (penalty < least)
                {
                    (least, best) = (penalty, candidate);
                }
            }
            found = best;
            reach *= 0.5f;
        }
        return new(found.X, 0, found.Y);
    }

    private void SetCircles(in AvoidanceAgent walker, ReadOnlySpan<AvoidanceAgent> others)
    {
        _circles = others.Length;
        for (int i = 0; i < others.Length; i++)
        {
            ref readonly AvoidanceAgent other = ref others[i];
            Vector3 to = other.Position - walker.Position;
            Vector3 ahead = to * (1 / MathF.Sqrt((to.X * to.X) + (to.Y * to.Y) + (to.Z * to.Z)));
            Vector2 change = Flat(other.WantedVelocity) - Flat(walker.WantedVelocity);
            float turn = (ahead.X * change.Y) - (ahead.Z * change.X);
            float reach = walker.Radius + other.Radius;
            (_velocityX[i], _velocityZ[i]) = (other.Velocity.X, other.Velocity.Z);
            (_toX[i], _toZ[i]) = (to.X, to.Z);
            (_aheadX[i], _aheadZ[i]) = (ahead.X, ahead.Z);
            (_acrossX[i], _acrossZ[i]) = -turn < 0.01f ? (-ahead.Z, ahead.X) : (ahead.Z, -ahead.X);
            _outside[i] = (to.X * to.X) + (to.Z * to.Z) - (reach * reach);
        }
    }

    private void SetEdges(Vector2 position, ReadOnlySpan<GroundEdge> edges)
    {
        _edgeCount = edges.Length;
        for (int i = 0; i < edges.Length; i++)
        {
            Vector2 start = Flat(edges[i].Start);
            Vector2 way = Flat(edges[i].End) - start;
            Vector2 from = position - start;
            float squared = (way.X * way.X) + (way.Y * way.Y);
            float share = (way.X * from.X) + (way.Y * from.Y);
            share = Math.Clamp(squared > 0 ? share / squared : share, 0, 1);
            float x = start.X + (share * way.X) - position.X;
            float z = start.Y + (share * way.Y) - position.Y;
            _edges[i] = new(way, from, (x * x) + (z * z) < 0.01f * 0.01f);
        }
    }

    // The middle, and rings of directions that begin with the wanted one, in the order that decides between samples that cost the same.
    private void SetPattern(Vector2 wanted)
    {
        float length = MathF.Sqrt((wanted.X * wanted.X) + (wanted.Y * wanted.Y));
        Vector2 ahead = length == 0 ? wanted : wanted * (1 / length);
        Vector2 between = new((ahead.X * HalfTurnCos) - (ahead.Y * HalfTurnSin), (ahead.X * HalfTurnSin) + (ahead.Y * HalfTurnCos));
        int count = 0;
        _pattern[count++] = Vector2.Zero;
        for (int ring = 0; ring < Rings; ring++)
        {
            Vector2 left = (ring % 2 == 0 ? ahead : between) * ((float)(Rings - ring) / Rings);
            Vector2 right = left;
            _pattern[count++] = left;
            for (int i = 1; i < Directions - 1; i += 2)
            {
                left = new((left.X * TurnCos) + (left.Y * TurnSin), (-left.X * TurnSin) + (left.Y * TurnCos));
                right = new((right.X * TurnCos) - (right.Y * TurnSin), (right.X * TurnSin) + (right.Y * TurnCos));
                _pattern[count++] = left;
                _pattern[count++] = right;
            }
        }
    }

    // What a velocity costs, or the least so far if it costs that or more.
    private float Weigh(Vector2 candidate, Vector2 velocity, Vector2 wanted, float inverseSpeed, float least)
    {
        float fromWanted = WantedWeight * (Distance(candidate, wanted) * inverseSpeed);
        float fromCurrent = CurrentWeight * (Distance(candidate, velocity) * inverseSpeed);
        if (fromWanted + fromCurrent + LeastImpact >= least)
        {
            return least;
        }
        float tooSoon = Math.Min(((ImpactWeight / (least - fromWanted - fromCurrent)) - 0.1f) * Horizon, Horizon);
        float impact = Horizon;
        for (int i = 0; i < _edgeCount; i++)
        {
            ref readonly Edge edge = ref _edges[i];
            float time = 0;
            if (edge.IsTouched ? (-edge.Way.Y * candidate.X) + (edge.Way.X * candidate.Y) < 0 : !Meets(candidate, edge, out time))
            {
                continue;
            }
            impact = Math.Min(impact, time * 2);
        }
        if (impact < tooSoon)
        {
            return least;
        }
        float side = 0;
        Vector128<float> soonest = Vector128.Create(impact);
        Vector128<float> x = Vector128.Create((candidate.X * 2) - velocity.X);
        Vector128<float> z = Vector128.Create((candidate.Y * 2) - velocity.Y);
        Vector128<float> half = Vector128.Create(0.5f);
        for (int i = 0; i < _circles; i += Lanes)
        {
            Vector128<float> relativeX = x - Vector128.Create(_velocityX.AsSpan(i));
            Vector128<float> relativeZ = z - Vector128.Create(_velocityZ.AsSpan(i));
            Vector128<float> toX = Vector128.Create(_toX.AsSpan(i));
            Vector128<float> toZ = Vector128.Create(_toZ.AsSpan(i));
            Vector128<float> a = (relativeX * relativeX) + (relativeZ * relativeZ);
            Vector128<float> b = (relativeX * toX) + (relativeZ * toZ);
            Vector128<float> d = (b * b) - (a * Vector128.Create(_outside.AsSpan(i)));
            Vector128<float> meets = Vector128.GreaterThanOrEqual(a, Vector128.Create(0.0001f)) & Vector128.GreaterThanOrEqual(d, Vector128<float>.Zero);
            if (i + Lanes > _circles)
            {
                // What lies behind the last circle is left over from an earlier use.
                meets &= Vector128.LessThan(Vector128.Create(0, 1, 2, 3), Vector128.Create(_circles - i)).AsSingle();
            }
            if (meets != Vector128<float>.Zero)
            {
                Vector128<float> inverse = Vector128<float>.One / a;
                Vector128<float> root = Vector128.Sqrt(d);
                Vector128<float> enter = (b - root) * inverse;
                Vector128<float> leave = (b + root) * inverse;
                Vector128<float> isInside = Vector128.LessThan(enter, Vector128<float>.Zero) & Vector128.GreaterThan(leave, Vector128<float>.Zero);
                enter = Vector128.ConditionalSelect(isInside, -enter * half, enter);
                meets &= Vector128.GreaterThanOrEqual(enter, Vector128<float>.Zero) & Vector128.LessThan(enter, soonest);
                soonest = Vector128.ConditionalSelect(meets, enter, soonest);
                if (Vector128.LessThanAny(soonest, Vector128.Create(tooSoon)))
                {
                    return least;
                }
            }
            Vector128<float> ahead = (((Vector128.Create(_aheadX.AsSpan(i)) * relativeX) + (Vector128.Create(_aheadZ.AsSpan(i)) * relativeZ)) * half) + half;
            Vector128<float> across = ((Vector128.Create(_acrossX.AsSpan(i)) * relativeX) + (Vector128.Create(_acrossZ.AsSpan(i)) * relativeZ)) * 2;
            Vector128<float> share = Vector128.Max(Vector128.Min(Vector128.Min(ahead, across), Vector128<float>.One), Vector128<float>.Zero);
            // One by one, since the order of a sum shows in its last bit.
            for (int lane = 0; lane < Math.Min(Lanes, _circles - i); lane++)
            {
                side += share[lane];
            }
        }
        for (int lane = 0; lane < Lanes; lane++)
        {
            impact = Math.Min(impact, soonest[lane]);
        }
        side = _circles > 0 ? side / _circles : side;
        return fromWanted + fromCurrent + (SideWeight * side) + (ImpactWeight * (1 / (0.1f + (impact * InverseHorizon))));
    }

    private static bool Meets(Vector2 way, in Edge edge, out float time)
    {
        time = 0;
        float d = Perpendicular(way, edge.Way);
        if (Math.Abs(d) < 1e-6f)
        {
            return false;
        }
        d = 1 / d;
        time = Perpendicular(edge.Way, edge.From) * d;
        return time is not (< 0 or > 1) && Perpendicular(way, edge.From) * d is not (< 0 or > 1);
    }

    private static float Perpendicular(Vector2 u, Vector2 v) => (u.Y * v.X) - (u.X * v.Y);

    private static float Distance(Vector2 one, Vector2 other)
    {
        Vector2 way = other - one;
        return MathF.Sqrt((way.X * way.X) + (way.Y * way.Y));
    }

    private static Vector2 Flat(Vector3 vector) => new(vector.X, vector.Z);
}
