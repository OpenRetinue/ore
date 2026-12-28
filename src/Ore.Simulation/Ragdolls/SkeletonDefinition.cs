// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Collections.Immutable;
using Ore.Content;
using Ore.Physics.Ragdolls;

namespace Ore.Simulation.Ragdolls;

/// <summary>The bones of a kind of body that falls when it dies, in metres and radians. A tool of the host makes it from a model.</summary>
public sealed record SkeletonDefinition : IDefinition
{
    /// <inheritdoc/>
    public required DefinitionId Id { get; init; }

    /// <summary>The mass of the whole body, which the bones split by <see cref="SkeletonBone.MassShare"/>.</summary>
    public required float MassKilograms { get; init; }

    /// <summary>The bones, each after the one that it hangs from. The first is the root.</summary>
    public required IReadOnlyList<SkeletonBone> Bones { get; init; }

    internal static IEnumerable<DefinitionFault> FindFaults(SkeletonDefinition skeleton)
    {
        Dictionary<string, int> before = new(StringComparer.Ordinal);
        bool isNamed = true;
        for (int index = 0; index < skeleton.Bones.Count; index++)
        {
            SkeletonBone bone = skeleton.Bones[index];
            if (!before.TryAdd(bone.Name, index))
            {
                isNamed = false;
                yield return new($"$.bones[{index}].name", $"Another bone is called '{bone.Name}'.");
            }
            else if (bone.Parent is { } parent && !before.ContainsKey(parent))
            {
                isNamed = false;
                yield return new($"$.bones[{index}].parent", $"No bone before it is called '{parent}'.");
            }
            else if ((bone.Parent is null) != (index == 0))
            {
                isNamed = false;
                yield return new($"$.bones[{index}].parent", "The first bone and no other hangs from nothing.");
            }
        }
        if (!isNamed)
        {
            yield break;
        }
        string? problem = null;
        try
        {
            _ = skeleton.ToRagdoll();
        }
        catch (ArgumentException error)
        {
            problem = error.Message;
        }
        if (problem is not null)
        {
            yield return new("$", problem);
        }
    }

    /// <summary>The skeleton for the physics, with parents by index.</summary>
    /// <exception cref="ArgumentException">It is not valid, as <see cref="FindFaults"/> says.</exception>
    internal RagdollSkeleton ToRagdoll()
    {
        Dictionary<string, int> indices = new(StringComparer.Ordinal);
        ImmutableArray<RagdollBone>.Builder bones = ImmutableArray.CreateBuilder<RagdollBone>(Bones.Count);
        foreach (SkeletonBone bone in Bones)
        {
            indices.TryAdd(bone.Name, bones.Count);
            bones.Add(new(
                bone.Parent is { } parent ? indices.GetValueOrDefault(parent, bones.Count) : -1,
                bone.RadiusMeters,
                bone.LengthMeters,
                bone.RestPosition,
                bone.RestOrientation,
                bone.MassShare,
                bone.SwingRadians,
                bone.TwistLeastRadians,
                bone.TwistMostRadians,
                bone.BendAxis,
                bone.BendLeastRadians,
                bone.BendMostRadians));
        }
        return new RagdollSkeleton(bones.MoveToImmutable(), MassKilograms);
    }
}
