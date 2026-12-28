// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Content;
using Ore.Simulation.Regions;
using Ore.Simulation.Setup;

namespace Ore.Presentation.Maps;

/// <summary>A picture of some ground made beforehand, which a map lays over what it draws by itself.</summary>
/// <param name="Id">Its id.</param>
/// <param name="Pieces">The pieces of ground that it shows. It is seen with their floors, as far as those are explored.</param>
/// <param name="Image">The path of the image, as the host loads it.</param>
/// <param name="At">The place of its middle, in the world frame. The height does not count.</param>
/// <param name="Width">How much ground it shows from left to right, in metres.</param>
/// <param name="Height">How much ground it shows from top to bottom, in metres.</param>
/// <param name="Facing">The direction of the world that is up in the image, as in <see cref="MapProjection"/>. Half a turn, which it is without it, has -Z up.</param>
/// <param name="Order">One with a higher order lies over one with a lower.</param>
public sealed record MapPicture(
    DefinitionId Id, IReadOnlyList<DefinitionReference<Piece>> Pieces, string Image, Vector3 At, float Width, float Height, float Facing = MathF.PI, int Order = 0) : IDefinition;

/// <summary>The setup call for the pictures of a map.</summary>
public static class MapPictureRules
{
    /// <summary>Adds the pictures that lie in a folder, which may be missing.</summary>
    /// <exception cref="ArgumentException">They are added already.</exception>
    public static DefinitionCatalog<MapPicture> AddMapPictures(this GameSetup setup, string folder = "maps")
    {
        ArgumentNullException.ThrowIfNull(setup);
        return setup.Content.AddDefinitions<MapPicture>(folder, optional: true, check: FindFaults);

        static IEnumerable<DefinitionFault> FindFaults(MapPicture picture)
        {
            if (picture.Pieces.Count == 0)
            {
                yield return new("$.pieces", "A picture needs a piece whose ground it shows.");
            }
            if (string.IsNullOrWhiteSpace(picture.Image))
            {
                yield return new("$.image", "A picture needs the path of its image.");
            }
            if (!(picture.Width > 0))
            {
                yield return new("$.width", "It needs to be above 0.");
            }
            if (!(picture.Height > 0))
            {
                yield return new("$.height", "It needs to be above 0.");
            }
        }
    }
}
