// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Physics;
using Ore.Physics.Shapes;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Exploration;

/// <summary>Lets the world know who explores, as <see cref="ExplorationOptions.FindExplorers"/> says.</summary>
internal sealed record KeepExploring : RuleParameters;

[NoAllocation]
internal sealed class KeepExploringRule(ExploredRegions exploration) : Rule<KeepExploring>, IRunEachStep
{
    public const string Name = "exploration:world";

    private static readonly Explores Explores = new();

    private readonly ExploredRegions _exploration = exploration;

    public StepPhase Phase => StepPhase.Volumes;

    protected internal override Lifetime? GetLifetime(KeepExploring parameters) => Lifetime.UntilRemoved;

    public void Run(RuleContext rule)
    {
        WorldSquares squares = WorldSquares.Of(rule.World, _exploration);
        squares.Explorers.Clear();
        _exploration.Options.FindExplorers(rule.World, squares.Explorers);
        rule.World.FindRulesAttachedBy(rule.Id, squares.Uses);
        foreach (EntityId use in squares.Uses)
        {
            if (!squares.Explorers.Remove(rule.World.GetOwner(use)))
            {
                rule.End(use);
            }
        }
        foreach (EntityId who in squares.Explorers)
        {
            if (rule.World.Exists(who) && !rule.World.IsAway(who) && !rule.World.IsDead(who) && rule.World.TryGetPlace(who, out _))
            {
                rule.Attach(new Attach(who, Explores) { Lasts = Lasts.WithRule }, out _).MayBeRefused();
            }
        }
    }
}

/// <summary>Uncovers what its owner sees.</summary>
internal sealed record Explores : RuleParameters;

[NoAllocation]
internal sealed class ExploresRule(ExploredRegions exploration) : Rule<Explores, Look>, IRunEachStep
{
    public const string Name = "exploration:explorer";

    // Somebody on a lift sees more at the top, although they are in the same square.
    private const float MetersToLookAgain = 2;
    private const float MetersToAskForTheFloor = 0.25f;

    // A line of sight costs about as much as so many squares that need none.
    private const int SquaresPerCheck = 8;

    // So that a wall on the border of a square, whose face is there, shows the square.
    private const float BeforeTheSquare = 0.01f;
    private const float MetersToSlope = 3;

    private readonly ExploredRegions _exploration = exploration;

    // After all have moved, and after those have gone who no longer explore.
    public StepPhase Phase => StepPhase.Decisions;

    protected internal override Lifetime? GetLifetime(Explores parameters) => Lifetime.UntilRemoved;

    public void Run(RuleContext rule)
    {
        WorldSquares squares = WorldSquares.Of(rule.World, _exploration);
        Vector3 feet = rule.World.GetPlace(rule.Owner).Position;
        Look before = State(rule);
        Look look = NoteSight(rule.World, before, feet, squares.Since);
        if (IsOver(look))
        {
            look = FindNext(rule, look, feet);
        }
        if (!IsOver(look))
        {
            look = GoOn(rule, look, squares);
        }
        if (look != before)
        {
            SetState(rule, look);
        }
    }

    private bool IsOver(in Look look) => !look.HasBegun || look.Next >= _exploration.NearToFar.Length;

    // Such as a door that has opened beside them.
    private Look NoteSight(WorldView world, Look look, Vector3 feet, long since)
    {
        long now = world.SightChanges;
        if (!look.HasBegun || _exploration.Options.BlockedBy == SolidFor.None)
        {
            return look with { SightChanges = now };
        }
        // After a load it is not known what has changed before that.
        bool isAgain = look.IsAgain || look.StartedAt <= since;
        for (long number = look.SightChanges + 1; number <= now && !isAgain; number++)
        {
            isAgain = !world.TryGetSightChange(number, out BoundingBox where)
                || Vector2.Distance(new(feet.X, feet.Z), new(Math.Clamp(feet.X, where.Min.X, where.Max.X), Math.Clamp(feet.Z, where.Min.Z, where.Max.Z))) < _exploration.Options.NoneBeyondMeters;
        }
        return look with { IsAgain = isAgain, SightChanges = now };
    }

    private Look FindNext(RuleContext rule, Look look, Vector3 feet)
    {
        ExploredGround ground = _exploration.Ground;
        bool isNew = !look.HasBegun || look.IsAgain || Math.Abs(feet.Y - look.Y) >= MetersToLookAgain
            || ground.SquareOf(feet.X) != ground.SquareOf(look.X) || ground.SquareOf(feet.Z) != ground.SquareOf(look.Z);
        if (!isNew && Math.Abs(feet.Y - look.Y) < MetersToAskForTheFloor)
        {
            return look;
        }
        // In no piece, such as in the air, they look on as soon as they are in one.
        int layer = ground.FindLayerAt(feet);
        if (layer < 0 || (!isNew && layer == look.Layer))
        {
            return look;
        }
        rule.World.TryGetBody(rule.Owner, out CylinderShape body);
        return new(
            HasBegun: true, IsAgain: false, rule.World.Tick, Next: 0, layer, feet.X, feet.Y, feet.Z, WorldView.ShareOfEyes * body.Height,
            FindSlope(rule, feet, Vector3.UnitX), FindSlope(rule, feet, Vector3.UnitZ), look.SightChanges);
    }

    // On a hill a level line would soon run into the ground. Where it rises on one side only, such as before a wall or at a ledge, it counts as level.
    private static float FindSlope(RuleContext rule, Vector3 feet, Vector3 along)
    {
        bool isAhead = TryFindSlope(rule, feet, along, out float ahead);
        bool isBehind = TryFindSlope(rule, feet, -along, out float behind);
        behind = -behind;
        return !isAhead || !isBehind ? isAhead ? ahead : isBehind ? behind : 0
            : ahead * behind <= 0 ? 0
            : Math.Abs(ahead) < Math.Abs(behind) ? ahead : behind;
    }

    private static bool TryFindSlope(RuleContext rule, Vector3 feet, Vector3 along, out float slope)
    {
        Vector3 way = rule.World.MoveAlong(rule.Owner, feet + (along * MetersToSlope)).Position - feet;
        float ahead = Vector3.Dot(way, along);
        slope = way.Y / ahead;
        // Less of it is a wall or a ledge.
        return ahead >= MetersToSlope * 0.75f;
    }

    private Look GoOn(RuleContext rule, Look look, WorldSquares squares)
    {
        ExplorationOptions options = _exploration.Options;
        ExploredGround ground = _exploration.Ground;
        Vector3 eyes = new(look.X, look.Y + look.EyesAbove, look.Z);
        (int x, int z) = (ground.SquareOf(look.X), ground.SquareOf(look.Z));
        int left = Math.Max(1, options.ChecksPerStep / Math.Max(1, _exploration.CountExplorers(rule))) * SquaresPerCheck;
        int next = look.Next;
        for (; next < _exploration.NearToFar.Length && left > 0; next++, left--)
        {
            (int X, int Z) square = (x + _exploration.NearToFar[next].X, z + _exploration.NearToFar[next].Z);
            Vector3 way = new(ground.MiddleOf(square.X) - eyes.X, 0, ground.MiddleOf(square.Z) - eyes.Z);
            int level = _exploration.LevelAt(next == 0 ? 0 : way.Length());
            int layer = level == 0 ? -1 : ground.FindLayerSeen(square.X, square.Z, look.Y, look.Layer);
            if (layer < 0 || squares.GetLevel(layer, square.X, square.Z) >= level)
            {
                continue;
            }
            way.Y = (way.X * look.SlopeX) + (way.Z * look.SlopeZ);
            if (options.BlockedBy != SolidFor.None)
            {
                left -= SquaresPerCheck - 1;
                if (!IsClearUpTo(rule.World, eyes, way, options))
                {
                    continue;
                }
            }
            Note(squares, layer, square, level);
        }
        foreach ((int layer, ExploredBlock block, SquareArea area) in squares.Found)
        {
            rule.Request(_exploration.Explore, new Explore(rule.World.Entity, layer, block, area)).MayBeRefused();
        }
        squares.Found.Clear();
        return look with { Next = next };
    }

    // To where the line comes into the square, so that a wall in it is seen, and what is behind a wall is not.
    private static bool IsClearUpTo(WorldView world, Vector3 eyes, Vector3 way, ExplorationOptions options)
    {
        float half = options.SquareMeters / 2;
        float into = Math.Max(Math.Abs(way.X) > half ? 1 - (half / Math.Abs(way.X)) : 0, Math.Abs(way.Z) > half ? 1 - (half / Math.Abs(way.Z)) : 0);
        into -= BeforeTheSquare / Math.Max(half, way.Length());
        return into <= 0 || world.IsClear(eyes, eyes + (way * into), options.BlockedBy);
    }

    private void Note(WorldSquares squares, int layer, (int X, int Z) square, int level)
    {
        (int x, int z) = (square.X >> 3, square.Z >> 3);
        int index = 0;
        while (index < squares.Found.Count && (squares.Found[index].Layer != layer || squares.Found[index].Block.X != x || squares.Found[index].Block.Z != z))
        {
            index++;
        }
        if (index == squares.Found.Count)
        {
            ExploredLayer of = _exploration.Ground.Layers[layer];
            squares.Found.Add((layer, new ExploredBlock(of.Region, of.Floor, x, z), SquareArea.None));
        }
        (_, ExploredBlock block, SquareArea area) = squares.Found[index];
        squares.Found[index] = (layer, block.Raise(square.X & 7, square.Z & 7, level), area.With(square.X, square.Z));
    }
}
