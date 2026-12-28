// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Physics;
using Ore.Physics.Shapes;
using Ore.Simulation.Actors;
using Ore.Simulation.Movement;
using Ore.Simulation.State;
using Ore.Simulation.Volumes;

namespace Ore.Simulation.Rules;

/// <content>Closes the ground and sight where volumes and bodies say so. They are compared with what is closed, so that nobody has to tell of a change.
/// </content>
internal sealed partial class GroundRunner
{
    internal StepRules Blocks { get; } = new();
    internal StepRules Opens { get; } = new();
    internal StepRules SolidMoves { get; } = new();
    private readonly HashSet<ulong> _toOpen = [];
    private readonly ClosedWays _closed;
    private readonly Dictionary<EntityId, ClosedWay> _toClose = [];
    private readonly SolidPieces _solidPieces;
    private bool _toldOfSight;
    private bool _toldOfWalker;
    private bool _toldOfAway;

    public long SightChanges => _closed.SightChanges;

    [NoAllocation]
    public bool TryGetSightChange(long number, out BoundingBox where) => _closed.TryGetSightChange(number, out where);

    [NoAllocation]
    public void FindInTheWay(EntityId volume, Vector3 position, List<EntityId> found)
    {
        FindTouching(_runner.Volumes.VolumeOf(volume).Shape.BoxAround, position, found);
        int kept = 0;
        for (int index = 0; index < found.Count; index++)
        {
            if (_runner.ConditionOf(found[index]) != LifeCondition.Dead && AskWhetherInTheWay(found[index], isOnTheGround: true, ifItFails: true))
            {
                found[kept++] = found[index];
            }
        }
        found.RemoveRange(kept, found.Count - kept);
    }

    public void CompareBlocking()
    {
        _toClose.Clear();
        foreach ((EntityId volume, EntityId use) in Blocks.Uses)
        {
            if (_runner.IsAwake(use) && _runner.Store.TryGet(volume, _schema.Volume, out VolumeState state) && !_runner.Store.Has(volume, _schema.VolumeOff)
                && AskForBlocking(volume, use) is var blocking and not Blocking.None)
            {
                ClosedWay before = _toClose.GetValueOrDefault(volume);
                ClosedWay way = new(before.Blocking | blocking, state.Shape.BoxAround, _runner.Volumes.VolumeOf(volume).Position, state.Shape.Facing, IsBody: false);
                if (_runner.Platforms.TryGetPlatform(volume, out EntityId carrier))
                {
                    CloseDeck(volume, carrier, way);
                    way = way with { Blocking = way.Blocking & ~Blocking.Ground };
                }
                if (way.Blocking != Blocking.None)
                {
                    CheckGroundFor(volume, way.Blocking);
                    _toClose[volume] = way;
                }
            }
            else if (_runner.IsAwake(use) && StandsInTheWay(volume) && (AskForBlocking(volume, use) & (Blocking.Ground | Blocking.Sight)) is var closes and not Blocking.None)
            {
                if (_runner.Platforms.TryGetPlatform(volume, out EntityId platform))
                {
                    CloseDeck(volume, platform, WayAt(volume, closes, AskForSize(volume, use)));
                    continue;
                }
                CheckGroundFor(volume, closes);
                _toClose[volume] = _toClose.TryGetValue(volume, out ClosedWay other)
                    ? other with { Blocking = other.Blocking | closes }
                    : WayAt(volume, closes, AskForSize(volume, use));
            }
        }
        _toOpen.Clear();
        foreach ((EntityId owner, EntityId use) in Opens.Uses)
        {
            if (_runner.Exists(owner) && _runner.Exists(use) && AskForOpenGround(owner, use) is { } key)
            {
                _toOpen.Add(key);
                NoteOpened(key, owner);
            }
        }
        FindOnClosingGround();
        _closed.Open(_toOpen);
        _solidPieces.Begin();
        foreach ((EntityId owner, EntityId use) in SolidMoves.Uses)
        {
            MoveSolidGround(owner, use);
        }
        _solidPieces.TakeAwayTheRest();
        EntityId unprepared = _closed.Change(_toClose);
        _decks?.ChangeBoxes();
        SetDownOnOpenGround();
        if (unprepared != default)
        {
            _runner.Inform(unprepared, $"The ground is not prepared for the box at {_toClose[unprepared].Center}. So closing "
                + $"and opening it takes some milliseconds each time. See {nameof(Things.Levels)}.{nameof(Things.Levels.FindObstacles)}. This is told once.");
        }
    }

    // In the world the ground would be built again in each step of a ride.
    private void CloseDeck(EntityId owner, EntityId platform, in ClosedWay way)
    {
        if ((way.Blocking & Blocking.Ground) != Blocking.None)
        {
            _decks?.NoteBox(owner, platform, new(way.Center, way.Box.Size, way.Facing));
        }
    }

    private void SetOwnGround(EntityId owner, bool closed)
    {
        _closed.SetOwnGround(owner, closed);
        _decks?.SetOwnGround(owner, closed);
    }

    private void CheckGroundFor(EntityId owner, Blocking blocking)
    {
        if ((blocking & (Blocking.Sight | Blocking.Shots)) != Blocking.None && Ground is not null and not SolidObstacles && !_toldOfSight)
        {
            _toldOfSight = true;
            _runner.ReportError(owner, $"It closes sight or stops shots, for which the world needs {nameof(SolidObstacles)} as its ground.");
        }
    }

    /// <summary>Opens the ground of something that died or is removed, and sight past a body, before anything is laid down or made there in the same step.</summary>
    public void OpenAt(EntityId owner)
    {
        for (int index = Blocks.FindFirst(owner); index < Blocks.Uses.Count && Blocks.Uses[index].Owner == owner; index++)
        {
            // Such as a tree that lies in the way once it is dead.
            AttachedRule attached = _runner.Store.Get(Blocks.Uses[index].Use, _schema.Rule);
            if (_runner.Exists(owner) && (attached.Declaration.GetStaysAwakeWhile(attached.Parameters) & SleepReasons.OwnerDead) != SleepReasons.None)
            {
                return;
            }
        }
        _closed.Open(owner);
        _decks?.Open(owner);
    }

    // Not while it walks, or the ground would be built again in each step. What cannot be in the way of others closes nothing either, and sight goes with the ground.
    private bool StandsInTheWay(EntityId body)
    {
        if (!_runner.Store.Has(body, _schema.Body) || !_runner.Store.Has(body, _schema.Place)
            || !AskWhetherInTheWay(body, isOnTheGround: false, ifItFails: false) || _runner.TryFindFlight(body, out _))
        {
            return false;
        }
        if (FindWalk(body, except: default) == default)
        {
            return true;
        }
        if (!_toldOfWalker)
        {
            _toldOfWalker = true;
            _runner.ReportError(body, "It has a rule that closes the way where it stands, and it walks. The way is open meanwhile. This is told once.");
        }
        return false;
    }

    private bool AskWhetherInTheWay(EntityId body, bool isOnTheGround, bool ifItFails)
    {
        try
        {
            return (isOnTheGround ? BlockingOnTheGround(body) : BlockingOf(body)) != BodyBlocking.NotInTheWay;
        }
        catch (Exception error) when (!_runner.ThrowsOnError)
        {
            _runner.ReportError(body, error.Message);
            return ifItFails;
        }
    }

    private ClosedWay WayAt(EntityId body, Blocking closes, Vector3? size)
    {
        CylinderShape shape = _runner.Store.Get(body, _schema.Body);
        Vector3 box = size ?? new Vector3(2 * shape.Radius, shape.Height, 2 * shape.Radius);
        float facing = _runner.Store.Get(body, _schema.Facing);
        return new(
            closes,
            new BoxShape(box, Quaternion.CreateFromAxisAngle(Vector3.UnitY, facing)),
            _runner.Store.Get(body, _schema.Place).Position + new Vector3(0, box.Y / 2, 0),
            facing,
            IsBody: true);
    }

    /// <summary>Moves the solid ground of a volume along with it, before anything falls or flies.</summary>
    public void MoveSolidGroundOf(EntityId volume)
    {
        for (int index = SolidMoves.FindFirst(volume); index < SolidMoves.Uses.Count && SolidMoves.Uses[index].Owner == volume; index++)
        {
            MoveSolidGround(volume, SolidMoves.Uses[index].Use);
        }
    }

    /// <summary>Finds where the piece of the solid ground of an owner is, as its rules say.</summary>
    public bool TryGetSolidGround(EntityId owner, out SolidPiece piece)
    {
        for (int index = SolidMoves.FindFirst(owner); index < SolidMoves.Uses.Count && SolidMoves.Uses[index].Owner == owner; index++)
        {
            if (AskForSolidGround(owner, SolidMoves.Uses[index].Use) is { } found)
            {
                piece = found;
                return true;
            }
        }
        piece = default;
        return false;
    }

    private void MoveSolidGround(EntityId owner, EntityId use)
    {
        if (Ground is not null && _runner.Exists(owner) && _runner.Exists(use) && AskForSolidGround(owner, use) is { } piece
            && !_solidPieces.Set(piece) && !_toldOfAway)
        {
            _toldOfAway = true;
            _runner.Inform(owner, $"Its piece of the solid ground stays there, since {Ground.GetType().Name} takes none away. It needs {nameof(ISolidGround)}.{nameof(ISolidGround.SetAway)}, "
                + "also if it only wraps another ground. This is told once.");
        }
    }

    private SolidPiece? AskForSolidGround(EntityId owner, EntityId use)
    {
        if (TryAsk(owner, use, static (rule, answer) => ((IMoveSolidGround)rule).GetSolidGround(answer), out SolidPiece? piece))
        {
            return piece;
        }
        _solidPieces.KeepTheRest();
        return null;
    }

    /// <summary>Whether a volume with life catches the shots that come to it. An open door does not, though its box is still in the doorway.</summary>
    [NoAllocation]
    public bool StopsShots(EntityId volume)
    {
        if (_toClose.TryGetValue(volume, out ClosedWay way))
        {
            return (way.Blocking & Blocking.Shots) != 0;
        }
        int first = Blocks.FindFirst(volume);
        return first == Blocks.Uses.Count || Blocks.Uses[first].Owner != volume;
    }

    public bool IsSolidForShots(EntityId volume) => _toClose.TryGetValue(volume, out ClosedWay way) && (way.Blocking & Blocking.Shots) != 0;

    /// <summary>Whether nothing solid lies between two points, apart from what one volume or body closes.</summary>
    [NoAllocation]
    public bool IsClear(Vector3 start, Vector3 end, EntityId except, SolidFor what) =>
        Ground is SolidObstacles solid ? solid.IsClear(start, end, ClosedWays.KeyOf(except), what) : Ground?.IsClear(start, end, what) ?? true;

    private ulong? AskForOpenGround(EntityId owner, EntityId use) =>
        TryAsk(owner, use, static (rule, answer) => ((IOpenGround)rule).GetOpenGround(answer), out ulong? key) ? key : null;

    private Blocking AskForBlocking(EntityId volume, EntityId use) =>
        TryAsk(volume, use, static (rule, answer) => ((IBlock)rule).GetBlocking(answer), out Blocking blocking) ? blocking : Blocking.None;

    private Vector3? AskForSize(EntityId body, EntityId use) =>
        TryAsk(body, use, static (rule, answer) => ((IBlock)rule).GetSize(answer), out Vector3? size) ? size : null;

    // An answer that fails is reported, and the step goes on.
    private bool TryAsk<TAnswer>(EntityId owner, EntityId use, Func<Rule, RuleAnswer, TAnswer> ask, out TAnswer? answer)
    {
        AttachedRule attached = _runner.Store.Get(use, _schema.Rule);
        try
        {
            answer = ask(attached.Declaration.Rule, new RuleAnswer(_runner.Questions, _runner.View, use, owner, attached));
            return true;
        }
        catch (Exception error) when (!_runner.ThrowsOnError)
        {
            _runner.ReportError(use, error.Message);
            answer = default;
            return false;
        }
    }
}
