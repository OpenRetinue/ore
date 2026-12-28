// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Buffers.Binary;
using System.Numerics;
using Ore.Content;
using Ore.Physics.Ragdolls;

namespace Ore.Simulation.Ragdolls;

/// <summary>Where the clips of a body have the bones of its <see cref="SkeletonDefinition"/>, some times in each second, so that whoever dies falls on from what they
/// did. A tool of the host makes it from a model and its clips.</summary>
public sealed record ClipPoses : IDefinition, IClipLengths
{
    private const float TurnsToNumbers = short.MaxValue;
    private const float MetersToNumbers = 1000;
    private const int NumbersOfPlace = 3;
    private const int NumbersOfTurn = 4;

    /// <inheritdoc/>
    public required DefinitionId Id { get; init; }

    /// <summary>The bones that the poses are of, in their order.</summary>
    public required DefinitionReference<SkeletonDefinition> Skeleton { get; init; }

    /// <summary>How many poses there are for a second of a clip.</summary>
    public float PosesPerSecond { get; init; } = 30;

    /// <summary>The clip whose first pose somebody falls from who does nothing that has a clip here.</summary>
    public required string Stands { get; init; }

    /// <summary>The clip in whose last pose somebody lies who is down, or null to fall from <see cref="Stands"/> then too.</summary>
    public string? Lies { get; init; }

    /// <summary>The poses of each clip by its name, as <see cref="ToText"/> writes them. The last is that of its end.</summary>
    public required IReadOnlyDictionary<string, string> Clips { get; init; }

    internal static IEnumerable<DefinitionFault> FindFaults(ClipPoses poses, IEnumerable<ClipPoses> all)
    {
        if (poses.PosesPerSecond is not (>= 1 and <= 240))
        {
            yield return new("$.posesPerSecond", "A second has from 1 to 240 poses.");
        }
        if (all.Any(other => other != poses && other.Skeleton == poses.Skeleton && string.CompareOrdinal(other.Id.Value, poses.Id.Value) < 0))
        {
            yield return new("$.skeleton", $"Another definition has the poses of '{poses.Skeleton.Id}'.");
        }
        if (!poses.Clips.ContainsKey(poses.Stands))
        {
            yield return new("$.stands", $"No clip here is called '{poses.Stands}'.");
        }
        if (poses.Lies is { } lies && !poses.Clips.ContainsKey(lies))
        {
            yield return new("$.lies", $"No clip here is called '{lies}'.");
        }
        int bones = poses.Skeleton.Definition.Bones.Count;
        foreach ((string clip, string text) in poses.Clips)
        {
            if (FromText(text, bones) is null)
            {
                yield return new($"$.clips.{clip}", $"This is no text of poses with {bones} bones. Write the poses again when the skeleton changes.");
            }
        }
    }

    /// <inheritdoc/>
    public float? GetSeconds(string clip)
    {
        if (!Clips.TryGetValue(clip, out string? text))
        {
            return null;
        }
        int bytes = (text.Length / 4 * 3) - (text.EndsWith("==", StringComparison.Ordinal) ? 2 : text.EndsWith('=') ? 1 : 0);
        return ((bytes / (NumbersOf(Skeleton.Definition.Bones.Count) * sizeof(short))) - 1) / PosesPerSecond;
    }

    /// <summary>Writes the poses of a clip as text: for each pose the place of the first bone in millimetres and the turn of each bone, as numbers of 16 bits in base 64.</summary>
    /// <param name="poses">One after the other, each with all bones. The first bone is in the frame of the body, and of each other only the turn from its parent counts.</param>
    /// <param name="bones">How many bones a pose has.</param>
    /// <exception cref="ArgumentException">The poses are not whole.</exception>
    public static string ToText(ReadOnlySpan<BonePose> poses, int bones)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(bones);
        if (poses.Length % bones != 0)
        {
            throw new ArgumentException($"{poses.Length} turns are no whole poses of {bones} bones.", nameof(poses));
        }
        int numbers = NumbersOf(bones);
        byte[] bytes = new byte[poses.Length / bones * numbers * sizeof(short)];
        int at = 0;
        for (int index = 0; index < poses.Length; index++)
        {
            (Vector3 place, Quaternion turn) = poses[index];
            if (index % bones == 0)
            {
                Write(place.X * MetersToNumbers);
                Write(place.Y * MetersToNumbers);
                Write(place.Z * MetersToNumbers);
            }
            Write(turn.X * TurnsToNumbers);
            Write(turn.Y * TurnsToNumbers);
            Write(turn.Z * TurnsToNumbers);
            Write(turn.W * TurnsToNumbers);
        }
        return Convert.ToBase64String(bytes);

        void Write(float number)
        {
            BinaryPrimitives.WriteInt16LittleEndian(bytes.AsSpan(at), (short)Math.Clamp(MathF.Round(number), short.MinValue, short.MaxValue));
            at += sizeof(short);
        }
    }

    /// <summary>Reads the poses of a clip from their text.</summary>
    /// <param name="text">What <see cref="ToText"/> wrote.</param>
    /// <param name="bones">How many bones a pose has.</param>
    /// <returns>The poses one after the other, or null if the text is no whole poses of so many bones.</returns>
    public static BonePose[]? FromText(string text, int bones)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(bones);
        byte[] bytes = new byte[text.Length];
        int size = NumbersOf(bones) * sizeof(short);
        if (!Convert.TryFromBase64String(text, bytes, out int count) || count == 0 || count % size != 0)
        {
            return null;
        }
        BonePose[] poses = new BonePose[count / size * bones];
        int at = 0;
        for (int index = 0; index < poses.Length; index++)
        {
            Vector3 place = index % bones == 0 ? new Vector3(Read(), Read(), Read()) / MetersToNumbers : default;
            Quaternion turn = new(Read(), Read(), Read(), Read());
            if (turn.LengthSquared() < TurnsToNumbers)
            {
                return null;
            }
            poses[index] = new(place, Quaternion.Normalize(turn));
        }
        return poses;

        float Read()
        {
            short number = BinaryPrimitives.ReadInt16LittleEndian(bytes.AsSpan(at));
            at += sizeof(short);
            return number;
        }
    }

    private static int NumbersOf(int bones) => NumbersOfPlace + (bones * NumbersOfTurn);
}
