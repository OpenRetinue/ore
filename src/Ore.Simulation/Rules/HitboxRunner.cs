// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Microsoft.Extensions.Logging;
using Ore.Physics;
using Ore.Simulation.Actors;
using Ore.Simulation.State;

namespace Ore.Simulation.Rules;

/// <summary>Finds the hitbox of the moment of those whose hitbox follows what they do.</summary>
internal sealed class HitboxRunner(RuleRunner runner, RuleSchema schema, ILogger logger)
{
    private sealed class Follower(IMovingHitbox hitbox, BoundingBox reach)
    {
        public IMovingHitbox Hitbox { get; } = hitbox;

        /// <summary>Around their place, whatever they do and however they face.</summary>
        public BoundingBox Reach { get; } = reach;

        public long Tick { get; set; } = -1;

        public Hitbox Now { get; set; }
    }

    private readonly RuleRunner _runner = runner;
    private readonly IMovingHitboxes? _moving = schema.MovingHitboxes;
    private readonly ILogger _logger = logger;
    private readonly Dictionary<EntityId, Follower> _followers = [];
    private bool _isAsking;

    /// <summary>Whether a step is under way. Only then is a box kept until its end. A look between two steps would otherwise change what the next landing finds, and a loaded world has had no such
    /// look.</summary>
    public bool IsInStep { get; set; }

    /// <summary>Takes up somebody who comes into the index with a hitbox that stands apart.</summary>
    public void Begin(EntityId who, in Hitbox own, float ball)
    {
        if (own.Size is null || _moving?.FindOf(_runner.View, who) is not { } hitbox)
        {
            return;
        }
        BoundingBox reach = own.GetBounds(Vector3.Zero, ball);
        hitbox.AddReach(ball, ref reach);
        _followers[who] = new Follower(hitbox, reach);
    }

    public void Forget(EntityId who) => _followers.Remove(who);

    /// <summary>What the boxes of somebody can touch around their place, whatever they do and however they face.</summary>
    /// <returns>Whether their hitbox follows what they do.</returns>
    [NoAllocation]
    public bool TryGetReach(EntityId who, out BoundingBox reach)
    {
        bool follows = _followers.TryGetValue(who, out Follower? follower);
        reach = follows ? follower!.Reach : default;
        return follows;
    }

    /// <summary>The hitbox of somebody now, at most worked out once in a step, and each time for a question that takes something as given.</summary>
    /// <param name="who">Whose.</param>
    /// <param name="own">The one that they were given.</param>
    [NoAllocation]
    public Hitbox Find(EntityId who, in Hitbox own)
    {
        if (_followers.Count == 0 || _isAsking || !_followers.TryGetValue(who, out Follower? follower))
        {
            return own;
        }
        bool isKept = IsInStep && !_runner.TakesAsGiven;
        if (isKept && follower.Tick == _runner.Tick)
        {
            return follower.Now;
        }
        Hitbox now = _runner.ConditionOf(who) == LifeCondition.Up && !_runner.Falls.TryGetRagdoll(who, out _)
            && Ask(who, follower.Hitbox) is { } box ? box : own;
        TellMissing(follower.Hitbox);
        if (isKept)
        {
            (follower.Now, follower.Tick) = (now, _runner.Tick);
        }
        return now;
    }

    [IgnoreAllocation]
    private Hitbox? Ask(EntityId who, IMovingHitbox hitbox)
    {
        bool before = _runner.ReadsWhatStillIs;
        try
        {
            (_isAsking, _runner.ReadsWhatStillIs) = (true, true);
            return hitbox.Find(_runner.View, who);
        }
        catch (Exception error)
        {
            _runner.Report("ore:hitbox", default, error);
            return null;
        }
        finally
        {
            (_isAsking, _runner.ReadsWhatStillIs) = (false, before);
        }
    }

    [IgnoreAllocation]
    private void TellMissing(IMovingHitbox hitbox)
    {
        while (hitbox.TryTakeMissing(out string? clip))
        {
            RuleLog.NoClip(_logger, hitbox.Name, clip);
        }
    }
}
