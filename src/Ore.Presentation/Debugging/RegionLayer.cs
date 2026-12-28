// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Simulation;
using Ore.Simulation.Regions;

namespace Ore.Presentation.Debugging;

/// <summary>The pieces near by with their regions, the points where they meet, and why a region is kept or let go.</summary>
/// <param name="map">The pieces of the game.</param>
/// <param name="getRegions">The regions of the world that is shown, or null for none.</param>
public sealed class RegionLayer(RegionMap map, Func<WorldRegions?> getRegions) : DebugLayer("regions")
{
    private const float LinkMeters = 0.3f;

    private static readonly DebugColor Kept = new(0.5f, 0.6f, 1), Leaving = new(1, 0.7f, 0.3f), Link = new(1, 1, 1);

    /// <inheritdoc/>
    public override void Draw(WorldView world, in DebugFocus focus, DebugDrawing drawing)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(drawing);
        WorldRegions? regions = getRegions();
        for (int number = 0; number < map.Pieces.Count; number++)
        {
            Piece piece = map.GetPiece(number);
            if (Vector3.Distance(Vector3.Clamp(focus.Around, piece.Min, piece.Max), focus.Around) > focus.Radius)
            {
                continue;
            }
            string region = map.GetRegionName(map.RegionOf(number));
            RegionStatus? status = regions?.GetStatus(region);
            DebugColor color = status is null or { IsKept: true } ? Kept : status.Value.IsLoaded ? Leaving : DebugColor.Grey;
            Vector3 middle = (piece.Min + piece.Max) / 2;
            drawing.Box(middle, piece.Max - piece.Min, 0, color);
            drawing.Text(middle with { Y = piece.Max.Y }, $"{piece.Id} in {region}{Describe(status)}", color);
            for (int index = 0; index < map.Pieces.GetLinkCount(number); index++)
            {
                AreaLink link = map.Pieces.GetLink(number, index);
                // Each is in the list of both.
                if (link.Neighbour > number)
                {
                    drawing.Sphere(link.Point, LinkMeters, Link);
                }
            }
        }
    }

    private static string Describe(RegionStatus? status) => status switch
    {
        null => "",
        { IsLoaded: false, IsWanted: true } => ", on its way",
        { IsLoaded: false } => ", not loaded",
        { WaitsFor: { } other } => $", waits for {other} to go",
        { BeyondSeconds: { } seconds } => $", out of reach for {seconds:0.0} s",
        { IsKept: true } => ", kept",
        _ => ", loaded",
    };
}
