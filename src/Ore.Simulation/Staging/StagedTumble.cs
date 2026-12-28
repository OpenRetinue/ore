// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.
using System.Numerics;
using Ore.Physics.Tumbling;
using Ore.Simulation.Definitions;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Staging;

/// <summary>A prop that falls as a body or lies. The box goes on from this alone, also after a load.</summary>
/// <param name="Motion">Of the middle of its box.</param>
/// <param name="Seen">Where the origin of its model was and is.</param>
/// <param name="Height">From how high it fell.</param>
/// <param name="Rest">Where its box was when it last moved by more than a tremble.</param>
/// <param name="RestTurn">How it was turned then.</param>
/// <param name="RestSince">The tick of that.</param>
/// <param name="ToldAt">The tick of the last strike that was told.</param>
/// <param name="Lies">Whether it has come to rest.</param>
internal readonly record struct StagedTumble(
    TumbleMotion Motion, PropTumble Seen, float Height, Vector3 Rest, Quaternion RestTurn, long RestSince, long ToldAt = long.MinValue / 2, bool Lies = false);

/// <summary>Lets props with <see cref="EntityDefinition.Falls"/> fall as bodies.</summary>
internal sealed class StagedTumbles(StagedProps props, TellOperation<PropBounced> bounced, TellOperation<PropSettled> settled)
{
    // In seconds, metres and metres per second.
    private const float LongestFall = 8;
    private const float Deepest = 100;
    private const float RestSeconds = 0.25f;
    private const float Tremble = 0.005f;
    private const float LeastSpeedToTell = 1;
    private const float SecondsBetweenTold = 0.1f;

    // Each takes about 0.05 ms of a step at 30 steps per second.
    private const int MostFalling = 16;

    private readonly StagedProps _props = props;
    private readonly TellOperation<PropBounced> _bounced = bounced;
    private readonly TellOperation<PropSettled> _settled = settled;

    public bool TryBegin(WorldView world, StagedProp prop, Vector3 at, Quaternion turn, Vector3 velocity, out StagedTumble tumble)
    {
        tumble = default;
        if (_props.FindWhat(world, prop.Prop, alsoInHand: true)?.Falls is not { } falls || CountFalling(world) >= MostFalling)
        {
            return false;
        }
        (TumblingBox box, Vector3 center) = MakeBox(world, prop.Prop, falls);
        TumbleMotion motion = new(at + Vector3.Transform(center, turn), turn, velocity, FindAxis(falls.Size, turn) * prop.TurnRate);
        TumbleMotion tried = motion;
        tumble = new(motion, new(at, turn, at, turn), at.Y, motion.Position, turn, world.Tick);
        return box.Size is { X: > 0, Y: > 0, Z: > 0 } && world.Tumble(box, ref tried, out _);
    }

    /// <summary>Moves it by one step. False if it has fallen out of the world, or what it stands for is gone.</summary>
    public bool TryFallOn(RuleContext rule, EntityId prop, in StagedPropState state, out StagedTumble tumble)
    {
        WorldView world = rule.World;
        tumble = state.Tumble!.Value;
        if (_props.FindWhat(world, prop, alsoInHand: true) is not { Falls: { } falls } what)
        {
            return false;
        }
        (TumblingBox box, Vector3 center) = MakeBox(world, prop, falls);
        TumbleMotion motion = tumble.Motion;
        if (!world.Tumble(box, ref motion, out TumbleStrike strike) || motion.Position.Y < tumble.Height - Deepest)
        {
            return false;
        }
        if (strike.Speed >= LeastSpeedToTell && rule.Tick - tumble.ToldAt >= SecondsBetweenTold * world.TicksPerSecond)
        {
            rule.Request(_bounced, new PropBounced(prop, what.Id, strike.Point, strike.Normal, strike.Speed));
            tumble = tumble with { ToldAt = rule.Tick };
        }
        Vector3 origin = motion.Position - Vector3.Transform(center, motion.Orientation);
        tumble = tumble with { Motion = motion, Seen = new(tumble.Seen.Position, tumble.Seen.Orientation, origin, motion.Orientation) };
        float turned = 2 * MathF.Sqrt(MathF.Max(0, 1 - MathF.Pow(Quaternion.Dot(motion.Orientation, tumble.RestTurn), 2)));
        if (Vector3.Distance(motion.Position, tumble.Rest) + (turned * box.Size.Length() / 2) > Tremble)
        {
            tumble = tumble with { Rest = motion.Position, RestTurn = motion.Orientation, RestSince = rule.Tick };
        }
        if (rule.Tick - tumble.RestSince >= RestSeconds * world.TicksPerSecond || rule.Tick - state.Since >= LongestFall * world.TicksPerSecond)
        {
            tumble = tumble with { Lies = true, Seen = new(origin, motion.Orientation, origin, motion.Orientation) };
            rule.Request(_settled, new PropSettled(prop, motion.Position));
        }
        return true;
    }

    private static (TumblingBox Box, Vector3 Center) MakeBox(WorldView world, EntityId prop, EntityFall falls)
    {
        float scale = StagedProps.GetScale(world, prop);
        return (new(falls.Size * scale, falls.Elasticity, falls.Friction), falls.Center * scale);
    }

    // The level axis across its longest side, so that the end of that goes down.
    private static Vector3 FindAxis(Vector3 size, Quaternion turn)
    {
        Vector3 along = Vector3.Transform(size.X > size.Y && size.X > size.Z ? Vector3.UnitX : size.Y > size.Z ? Vector3.UnitY : Vector3.UnitZ, turn);
        Vector3 axis = Vector3.Cross(Vector3.UnitY, along);
        return axis.LengthSquared() > 1e-4f ? Vector3.Normalize(axis) : Vector3.Transform(Vector3.UnitX, turn);
    }

    private static int CountFalling(WorldView world)
    {
        using RentedList<EntityId> rules = new();
        world.FindRules(world.Entity, rules.List);
        int count = 0;
        foreach (EntityId rule in rules.List)
        {
            count += world.GetParameters(rule) is StagedProp && world.TryGetState(rule, out StagedPropState state) && state.Tumble is { Lies: false } ? 1 : 0;
        }
        return count;
    }
}
