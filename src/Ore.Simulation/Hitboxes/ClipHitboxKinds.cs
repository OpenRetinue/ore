// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Diagnostics.CodeAnalysis;
using Ore.Physics;
using Ore.Simulation.Definitions;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Hitboxes;

/// <summary>What the worlds of a game need for hitboxes that follow the clips: whoever knows which clip is played, and the boxes of the kinds.</summary>
internal sealed class ClipHitboxKinds(Func<WorldView, EntityId, IClipLengths, ClipMoment?> clipOf, Func<EntityDefinitions?> entities) : IMovingHitboxes
{
    private readonly Func<WorldView, EntityId, IClipLengths, ClipMoment?> _clipOf = clipOf;
    private readonly Dictionary<ClipHitboxes, ListedClips> _clips = new(ReferenceEqualityComparer.Instance);

    /// <summary>Takes the boxes once the content is read, before any world uses them.</summary>
    public void Prepare(IEnumerable<ClipHitboxes> all)
    {
        _clips.Clear();
        foreach (ClipHitboxes one in all)
        {
            _clips[one] = new ListedClips(one);
        }
    }

    public IMovingHitbox? FindOf(WorldView world, EntityId who) =>
        entities()?.TryGet(world, who, out EntityDefinition? kind) == true && kind!.ClipHitboxes is { } given && _clips.TryGetValue(given.What.Definition, out ListedClips? clips)
            ? new Scaled(this, clips, given.Scale)
            : null;

    private sealed class Scaled(ClipHitboxKinds kinds, ListedClips clips, float scale) : IMovingHitbox
    {
        public string Name => clips.Hitboxes.Id.Value;

        public void AddReach(float ball, ref BoundingBox reach) => clips.AddReach(scale, ball, ref reach);

        public Hitbox? Find(WorldView world, EntityId who) =>
            kinds._clipOf(world, who, clips) is { } moment && clips.TryFindBox(moment, scale, out Hitbox box) ? box : null;

        public bool TryTakeMissing([NotNullWhen(true)] out string? clip) => clips.TryTakeUntold(out clip);
    }
}
