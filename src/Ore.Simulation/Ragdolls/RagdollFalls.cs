// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Physics.Ragdolls;
using Ore.Simulation.Definitions;
using Ore.Simulation.Facts;
using Ore.Simulation.State;

namespace Ore.Simulation.Ragdolls;

/// <summary>What the worlds of a game need to let bodies fall: the states, and the skeletons of the kinds that fall.</summary>
internal sealed class RagdollFalls(StateKind<Falling> falling, StateKind<FallenPose> fallen, Func<EntityDefinitions?> entities, int mostFalling, Func<WorldView, EntityId, IClipLengths, ClipMoment?>? clipOf, FactNames names)
{
    private readonly Dictionary<SkeletonDefinition, RagdollSkeleton> _skeletons = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<SkeletonDefinition, PosedClips> _clips = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<RagdollSkeleton, Struggle> _struggles = new(ReferenceEqualityComparer.Instance);

    public StateKind<Falling> Falling { get; } = falling;

    public StateKind<FallenPose> Fallen { get; } = fallen;

    /// <summary>The most bodies that fall at once. The one nearest to its end is held where it is to make room for another.</summary>
    public int MostFalling { get; } = mostFalling;

    /// <summary>Which clip a body plays, as the game answers it.</summary>
    public Func<WorldView, EntityId, IClipLengths, ClipMoment?>? ClipOf { get; } = clipOf;

    /// <summary>What the strength of whoever struggles is read with.</summary>
    public FactNames Names { get; } = names;

    /// <summary>Whether a kind of the content has a skeleton, to fall with when it dies or to hang limp while it lives.</summary>
    public bool IsUsed { get; private set; }

    /// <summary>Makes the skeletons once the content is read, before any world uses them.</summary>
    public void Prepare(IEnumerable<SkeletonDefinition> skeletons, IEnumerable<ClipPoses> poses, IEnumerable<EntityDefinition> kinds)
    {
        IsUsed = kinds.Any(static kind => kind.Death?.Skeleton is not null);
        _skeletons.Clear();
        _clips.Clear();
        _struggles.Clear();
        foreach (SkeletonDefinition skeleton in skeletons)
        {
            try
            {
                RagdollSkeleton made = skeleton.ToRagdoll();
                _skeletons[skeleton] = made;
                _struggles[made] = new Struggle(made);
            }
            catch (ArgumentException)
            {
                // The check of the content has reported it.
            }
        }
        foreach (ClipPoses one in poses)
        {
            _clips[one.Skeleton.Definition] = new PosedClips(one, _skeletons[one.Skeleton.Definition]);
        }
    }

    /// <summary>The clips of a body, or null if it falls from the rest pose of its skeleton.</summary>
    public PosedClips? FindClips(DeathBody death) => _clips.GetValueOrDefault(death.Skeleton!.Definition);

    /// <summary>How a body with these bones fights what holds it.</summary>
    public Struggle FindStruggle(RagdollSkeleton skeleton) => _struggles[skeleton];

    /// <summary>How an entity falls when it dies, if as a ragdoll.</summary>
    public bool TryFind(WorldView world, EntityId entity, out DeathBody death, out RagdollSkeleton skeleton) =>
        TryFindSkeleton(world, entity, out death, out skeleton) && death.Kind == DeathBodyKind.Ragdoll;

    /// <summary>The bones of an entity, whatever becomes of it when it dies.</summary>
    public bool TryFindSkeleton(WorldView world, EntityId entity, out DeathBody death, out RagdollSkeleton skeleton)
    {
        if (entities() is { } definitions && definitions.TryGet(world, entity, out EntityDefinition? definition)
            && definition.Death is { Skeleton: { } reference } found
            && reference.TryGet(out SkeletonDefinition? bones) && _skeletons.TryGetValue(bones, out RagdollSkeleton? made))
        {
            (death, skeleton) = (found, made);
            return true;
        }
        (death, skeleton) = (null!, null!);
        return false;
    }
}
