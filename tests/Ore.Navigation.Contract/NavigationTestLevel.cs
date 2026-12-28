// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;

namespace Ore.Navigation.Contract;

/// <summary>
/// A small level: two rooms with a narrow door between them, a ramp to a bridge whose underside can be walked, a
/// pedestal, a lawn on a layer of its own, and an island.
/// </summary>
public sealed class NavigationTestLevel
{
    public const uint Floor = 1;
    public const uint Lawn = 2;
    public const ulong Door = 7;
    public const float BridgeHeight = 3;

    private readonly List<Vector3> _vertices = [];
    private readonly List<int> _triangles = [];
    private readonly List<uint> _triangleLayers = [];

    public NavigationTestLevel()
    {
        AddGround(0, 0, 30, 30, Floor);
        AddGround(30, 20, 36, 26, Lawn);
        AddGround(40, 0, 46, 6, Floor);
        AddBox(new(0, 0, 14.8f), new(14.4f, 3, 15.2f));
        AddBox(new(15.6f, 0, 14.8f), new(30, 3, 15.2f));
        AddBox(new(23.7f, 0, 23.7f), new(24.3f, 1.5f, 24.3f));

        const float Top = BridgeHeight;
        AddQuad(new(6, Top, 6), new(6, Top, 8), new(20, Top, 8), new(20, Top, 6), Floor);
        AddQuad(new(20, Top, 6), new(20, Top, 8), new(28, 0, 8), new(28, 0, 6), Floor);
    }

    public IReadOnlyList<Vector3> Vertices => _vertices;

    /// <summary>Three indices for each triangle, counter-clockwise when seen from above.</summary>
    public IReadOnlyList<int> Triangles => _triangles;

    /// <summary>The layers of each triangle. One without any is in the way and cannot be walked.</summary>
    public IReadOnlyList<uint> TriangleLayers => _triangleLayers;

    public IReadOnlyDictionary<ulong, NavigationObstacle> PreparedObstacles { get; } =
        new Dictionary<ulong, NavigationObstacle> { [Door] = new(new(15, 1, 15), new(1.2f, 2, 0.4f), 0) };

    private void AddGround(float minX, float minZ, float maxX, float maxZ, uint layers) =>
        AddQuad(new(minX, 0, minZ), new(minX, 0, maxZ), new(maxX, 0, maxZ), new(maxX, 0, minZ), layers);

    private void AddBox(Vector3 min, Vector3 max)
    {
        AddQuad(new(min.X, max.Y, min.Z), new(min.X, max.Y, max.Z), max, new(max.X, max.Y, min.Z), 0);
        AddQuad(min, new(min.X, max.Y, min.Z), new(max.X, max.Y, min.Z), new(max.X, min.Y, min.Z), 0);
        AddQuad(new(max.X, min.Y, max.Z), max, new(min.X, max.Y, max.Z), new(min.X, min.Y, max.Z), 0);
        AddQuad(new(min.X, min.Y, max.Z), new(min.X, max.Y, max.Z), new(min.X, max.Y, min.Z), min, 0);
        AddQuad(new(max.X, min.Y, min.Z), new(max.X, max.Y, min.Z), max, new(max.X, min.Y, max.Z), 0);
    }

    private void AddQuad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, uint layers)
    {
        int first = _vertices.Count;
        _vertices.AddRange([a, b, c, d]);
        _triangles.AddRange([first, first + 1, first + 2, first, first + 2, first + 3]);
        _triangleLayers.AddRange([layers, layers]);
    }
}
