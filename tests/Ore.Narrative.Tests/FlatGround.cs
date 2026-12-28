// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Navigation;
using Ore.Navigation.DotRecast;

namespace Ore.Narrative.Tests;

internal static class FlatGround
{
    private static readonly NavigationMesh Mesh = NavigationMesh.Build(
        new NavigationGeometry
        {
            // The second piece is an island to which no way leads.
            Vertices =
            [
                new Vector3(-100, 0, -10), new Vector3(-100, 0, 10), new Vector3(100, 0, 10), new Vector3(100, 0, -10),
                new Vector3(-100, 0, 20), new Vector3(-100, 0, 30), new Vector3(100, 0, 30), new Vector3(100, 0, 20),
            ],
            Triangles = [0, 1, 2, 0, 2, 3, 4, 5, 6, 4, 6, 7],
            TriangleLayers = [1, 1, 1, 1],
        },
        new NavigationMeshSettings());

    public static NavigationAgentType Walker { get; } = new() { Radius = 0.4f, Height = 1.8f, StandingLayers = 1, PathLayers = 1 };

    public static INavigator CreateNavigator() => new DotRecastNavigator(Mesh);
}
