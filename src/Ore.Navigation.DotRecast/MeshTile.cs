// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using DotRecast.Core.Numerics;
using DotRecast.Detour;
using DotRecast.Recast;

namespace Ore.Navigation.DotRecast;

/// <summary>The polygons of a tile, as Recast builds them and a file keeps them.</summary>
internal sealed record MeshTile
{
    public required int X { get; init; }

    public required int Z { get; init; }

    public required RcVec3f Min { get; init; }

    public required RcVec3f Max { get; init; }

    public required int PolygonCount { get; init; }

    public required int[] Vertices { get; init; }

    public required int[] Polygons { get; init; }

    /// <summary>For each polygon its number in <see cref="Grounds"/>.</summary>
    public required int[] Areas { get; init; }

    public required TileAreas Grounds { get; init; }

    public required int[] DetailMeshes { get; init; }

    public required float[] DetailVertices { get; init; }

    public required int[] DetailTriangles { get; init; }

    public static MeshTile? From(int x, int z, RcPolyMesh mesh, RcPolyMeshDetail detail, TileAreas grounds) =>
        mesh.npolys == 0 ? null : new()
        {
            X = x,
            Z = z,
            Min = mesh.bmin,
            Max = mesh.bmax,
            PolygonCount = mesh.npolys,
            Vertices = mesh.verts[..(mesh.nverts * 3)],
            Polygons = mesh.polys[..(mesh.npolys * mesh.nvp * 2)],
            Areas = mesh.areas[..mesh.npolys],
            Grounds = grounds,
            DetailMeshes = detail.meshes[..(detail.nmeshes * 4)],
            DetailVertices = detail.verts[..(detail.nverts * 3)],
            DetailTriangles = detail.tris[..(detail.ntris * 4)],
        };

    public DtMeshData ToMeshData(NavigationMeshSettings settings) =>
        DtNavMeshBuilder.CreateNavMeshData(new DtNavMeshCreateParams
        {
            verts = Vertices,
            vertCount = Vertices.Length / 3,
            polys = Polygons,
            polyFlags = Areas,
            polyAreas = new int[PolygonCount],
            polyCount = PolygonCount,
            nvp = DtDetour.DT_VERTS_PER_POLYGON,
            detailMeshes = DetailMeshes,
            detailVerts = DetailVertices,
            detailVertsCount = DetailVertices.Length / 3,
            detailTris = DetailTriangles,
            detailTriCount = DetailTriangles.Length / 4,
            walkableHeight = settings.AgentHeight,
            walkableRadius = settings.AgentRadius,
            walkableClimb = settings.MaxClimb,
            bmin = Min,
            bmax = Max,
            cs = settings.CellSize,
            ch = settings.CellHeight,
            tileX = X,
            tileZ = Z,
            buildBvTree = true,
        });

    /// <summary>Adds the ground of the tile to a surface.</summary>
    /// <param name="settings">Those of the mesh.</param>
    /// <param name="isWanted">Whether a kind of ground belongs to it.</param>
    /// <param name="vertices">Gets the corners.</param>
    /// <param name="triangles">Gets three indices for each triangle.</param>
    /// <param name="borders">Gets two indices for each line at which the ground ends. At the side of a tile it goes on in the next one, since it is built with a margin.</param>
    public void AddSurface(NavigationMeshSettings settings, Predicate<int> isWanted, List<Vector3> vertices, List<int> triangles, List<int> borders)
    {
        const int Corners = DtDetour.DT_VERTS_PER_POLYGON;
        int first = vertices.Count;
        for (int vertex = 0; vertex < Vertices.Length; vertex += 3)
        {
            vertices.Add(new(
                Min.X + (Vertices[vertex] * settings.CellSize), Min.Y + (Vertices[vertex + 1] * settings.CellHeight), Min.Z + (Vertices[vertex + 2] * settings.CellSize)));
        }
        for (int polygon = 0; polygon < PolygonCount; polygon++)
        {
            if (!isWanted(Grounds.KindOf(Areas[polygon])))
            {
                continue;
            }
            ReadOnlySpan<int> corners = Polygons.AsSpan(polygon * Corners * 2, Corners);
            ReadOnlySpan<int> neighbours = Polygons.AsSpan((polygon * Corners * 2) + Corners, Corners);
            int count = corners.IndexOf(RcRecast.RC_MESH_NULL_IDX) is >= 0 and int end ? end : Corners;
            for (int corner = 0; corner < count; corner++)
            {
                if (corner >= 2)
                {
                    triangles.AddRange([first + corners[0], first + corners[corner - 1], first + corners[corner]]);
                }
                if (neighbours[corner] == RcRecast.RC_MESH_NULL_IDX)
                {
                    borders.AddRange([first + corners[corner], first + corners[(corner + 1) % count]]);
                }
            }
        }
    }

    public void Save(BinaryWriter writer)
    {
        writer.Write(X);
        writer.Write(Z);
        Save(writer, Min);
        Save(writer, Max);
        writer.Write(PolygonCount);
        writer.WriteArray(Vertices);
        writer.WriteArray(Polygons);
        writer.WriteArray(Areas);
        writer.WriteArray(DetailMeshes);
        writer.WriteArray(DetailVertices);
        writer.WriteArray(DetailTriangles);
        Grounds.Save(writer);
    }

    /// <param name="reader">Where it is written.</param>
    /// <param name="kinds">How many kinds of ground its mesh has.</param>
    /// <param name="prepared">How many prepared obstacles lie on it.</param>
    /// <exception cref="InvalidDataException">A polygon has ground that does not exist.</exception>
    public static MeshTile Load(BinaryReader reader, int kinds, int prepared)
    {
        MeshTile tile = new()
        {
            X = reader.ReadInt32(),
            Z = reader.ReadInt32(),
            Min = LoadVector(reader),
            Max = LoadVector(reader),
            PolygonCount = reader.ReadInt32(),
            Vertices = reader.ReadArray<int>(),
            Polygons = reader.ReadArray<int>(),
            Areas = reader.ReadArray<int>(),
            DetailMeshes = reader.ReadArray<int>(),
            DetailVertices = reader.ReadArray<float>(),
            DetailTriangles = reader.ReadArray<int>(),
            Grounds = TileAreas.Load(reader, kinds, prepared),
        };
        return Array.TrueForAll(tile.Areas, area => area > 0 && area <= tile.Grounds.Count) ? tile
            : throw new InvalidDataException("The navigation mesh is damaged: a polygon has ground that does not exist.");
    }

    private static void Save(BinaryWriter writer, RcVec3f vector)
    {
        writer.Write(vector.X);
        writer.Write(vector.Y);
        writer.Write(vector.Z);
    }

    private static RcVec3f LoadVector(BinaryReader reader) =>
        new(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());
}
