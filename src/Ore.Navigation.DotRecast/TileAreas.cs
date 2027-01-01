// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.Navigation.DotRecast;

/// <summary>
/// The different grounds of a tile. The area of a polygon is a number from 1 that names one of them, since Recast joins no ground of two numbers and compares only their
/// low 16 bits at the border of a tile.
/// </summary>
/// <param name="kinds">For each the place of its kind in <see cref="TileBuilder.Kinds"/>.</param>
/// <param name="ends">For each where its marks end in the list of all.</param>
/// <param name="marks">What lies on them, the marks of one after those of the other: <see cref="ClosedByBox"/>, <see cref="BoxOf"/>, <see cref="FloorOf"/>, <see cref="NearOf"/> and <see cref="OtherGround"/>, in ascending order.</param>
internal sealed class TileAreas(int[] kinds, int[] ends, int[] marks)
{
    public const int Most = ushort.MaxValue;

    /// <summary>A box for which the ground was not prepared.</summary>
    public const int ClosedByBox = 0;

    /// <summary>Ground that is there without the floor of <see cref="FloorOf"/> on it, such as a landing below the rim of a deck.</summary>
    public const int OtherGround = int.MaxValue;

    private const int FirstNear = 1 << 30;

    /// <summary>For a tile that is not placed.</summary>
    public static readonly TileAreas None = new([], [], []);

    private readonly int[] _kinds = kinds;
    private readonly int[] _ends = ends;
    private readonly int[] _marks = marks;

    public int Count => _kinds.Length;

    /// <summary>The mark of ground that a prepared obstacle closes, by its place in <see cref="TileBuilder.PreparedIn"/>.</summary>
    public static int BoxOf(int place) => (2 * place) + 1;

    /// <summary>The mark of ground that is that of a floor which takes turns.</summary>
    public static int FloorOf(int place) => (2 * place) + 2;

    /// <summary>The mark of ground a little beside that of <see cref="BoxOf"/>, which a stop keeps open for one that takes turns with it, and never closes.</summary>
    public static int NearOf(int place) => FirstNear + place;

    /// <summary>The place of the obstacle of a mark other than <see cref="ClosedByBox"/> and <see cref="OtherGround"/>.</summary>
    public static int PlaceOf(int mark) => mark >= FirstNear ? mark - FirstNear : (mark - 1) / 2;

    public static bool IsFloor(int mark) => mark is > 0 and < FirstNear && mark % 2 == 0;

    public static bool IsNear(int mark) => mark is >= FirstNear and < OtherGround;

    public int KindOf(int area) => _kinds[area - 1];

    public ReadOnlySpan<int> MarksOf(int area) => _marks.AsSpan((area == 1 ? 0 : _ends[area - 2])..(_ends[area - 1]));

    public void Save(BinaryWriter writer)
    {
        writer.WriteArray(_kinds);
        writer.WriteArray(_ends);
        writer.WriteArray(_marks);
    }

    /// <exception cref="InvalidDataException">The lists do not fit together, or name what is not there.</exception>
    public static TileAreas Load(BinaryReader reader, int kinds, int prepared)
    {
        TileAreas read = new(reader.ReadArray<int>(), reader.ReadArray<int>(), reader.ReadArray<int>());
        int before = 0;
        bool isWhole = read._ends.Length == read.Count && (read.Count == 0 ? 0 : read._ends[^1]) == read._marks.Length;
        for (int index = 0; isWhole && index < read.Count; index++)
        {
            isWhole = read._ends[index] >= before && read._kinds[index] >= 0 && read._kinds[index] < kinds;
            before = read._ends[index];
        }
        return isWhole && Array.TrueForAll(read._marks, mark => mark == OtherGround || (mark >= 0 && mark <= 2 * prepared) || (IsNear(mark) && PlaceOf(mark) < prepared)) ? read
            : throw new InvalidDataException("The navigation mesh is damaged: a tile has ground that does not exist.");
    }
}
