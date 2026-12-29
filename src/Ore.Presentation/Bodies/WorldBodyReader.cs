// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Presentation.Cues;
using Ore.Simulation;
using Ore.Simulation.Abilities;
using Ore.Simulation.Actors;
using Ore.Simulation.Definitions;
using Ore.Simulation.Orders;
using Ore.Simulation.Ragdolls;
using Ore.Simulation.Rules;
using Ore.Simulation.Staging;
using Ore.Simulation.State;

namespace Ore.Presentation.Bodies;

/// <summary>Reads what a body does from the world: whether it is up, down or dead, what it does with an ability and how far, and whether it is on a jump, thrown or held in the air.</summary>
/// <param name="life">The life of the game.</param>
/// <param name="entities">The entities of the game, for what a body holds, or null to tell nothing of it.</param>
/// <param name="kinds">The marks of abilities, for the kinds of an action, or null to tell only the id of the ability.</param>
/// <param name="abilities">The abilities of the game, for the turn of an action, or null to tell nothing of it.</param>
/// <param name="gazes">Who says what a body looks at. The first that has an answer counts. Without them nobody looks at anything.</param>
/// <param name="reaches">Who says to what a hand reaches, in the same way.</param>
public sealed class WorldBodyReader(Life life, EntityDefinitions? entities = null, ICueKinds? kinds = null, Abilities? abilities = null, IReadOnlyList<IGazeSource>? gazes = null, IReadOnlyList<IReachSource>? reaches = null) : IBodyReader
{
    private const int LeastToSweep = 64;

    private const float Halfway = 0.5f;

    private readonly List<EntityId> _items = [];
    private readonly List<EntityDefinition> _found = [];
    private readonly Dictionary<EntityId, HeldThing[]> _held = [];
    private readonly Dictionary<(DefinitionId Ability, DefinitionId? Swing), DefinitionId[]> _kinds = [];
    private int _sweepAt = LeastToSweep;

    /// <inheritdoc />
    public BodyReading Read(WorldView world, EntityId who)
    {
        ArgumentNullException.ThrowIfNull(world);
        Refusal? lives = life.CheckThatItLives(world, who);
        BodyCondition condition = lives is { IsMistake: true } ? BodyCondition.Up
            : lives is not null ? BodyCondition.Dead
            : life.GetCondition(world, who) == LifeCondition.Down ? BodyCondition.Down : BodyCondition.Up;
        bool isAloft = world.IsAloft(who);
        // Whoever is limp without bones lies as the throw ends until they are so no more.
        float? flight = isAloft ? Halfway : world.GetShareOfFlight(who) ?? (world.TryGetRagdoll(who, out CurrentRagdoll limp) && !limp.HasBones ? 1 : null);
        bool jumps = world.TryGetJumpProgress(who, out JumpProgress jump);
        return new BodyReading(condition, ReadAction(world, who), flight, ReadHeld(world, who))
        {
            IsJump = flight is not null && jumps && jump.Stage == JumpStage.InTheAir,
            JumpStand = jumps && jump.Stage != JumpStage.InTheAir ? jump : null,
            IsAloft = isAloft,
            IsRagdoll = world.IsRagdoll(who),
            Clip = world.TryGetClip(who, out CurrentClip clip) ? clip : null,
            Gaze = ReadGaze(world, who),
            WayAngle = world.TryGetWayAngle(who, out float angle) ? angle : null,
            LeftReach = ReadReach(world, who, BodySide.Left),
            RightReach = ReadReach(world, who, BodySide.Right),
        };
    }

    private GazeTarget? ReadGaze(WorldView world, EntityId who)
    {
        for (int index = 0; index < gazes?.Count; index++)
        {
            if (gazes[index].Find(world, who) is { } target)
            {
                return target;
            }
        }
        return null;
    }

    private ReachTarget? ReadReach(WorldView world, EntityId who, BodySide hand)
    {
        for (int index = 0; index < reaches?.Count; index++)
        {
            if (reaches[index].Find(world, who, hand) is { } target)
            {
                return target;
            }
        }
        return null;
    }

    private BodyAction? ReadAction(WorldView world, EntityId who)
    {
        if (!Abilities.TryGetProgress(world, who, out AbilityProgress progress))
        {
            return null;
        }
        float before = progress.Stage switch
        {
            AbilityStage.WindUp => 0,
            AbilityStage.Lasts => progress.WindUp,
            _ => progress.WindUp + progress.Lasts,
        };
        return new BodyAction(progress.Ability, progress.WindUp, progress.Lasts, progress.Recovery, before + progress.Seconds, FindKinds(progress.Ability, progress.Swing))
        {
            Swing = progress.Swing,
            HasLaterBlows = progress.Blows.Count > 1,
            Turn = abilities?.CountBegun(world, who) is { } begun ? Math.Max(begun - 1, 0) : null,
        };
    }

    private DefinitionId[] FindKinds(DefinitionId ability, DefinitionId? swing)
    {
        if (!_kinds.TryGetValue((ability, swing), out DefinitionId[]? found))
        {
            List<DefinitionId> chain = [];
            kinds?.AddChain(ability, chain);
            if (chain.Count == 0)
            {
                chain.Add(ability);
            }
            if (swing is { } id)
            {
                chain.Insert(0, id);
            }
            _kinds[(ability, swing)] = found = [.. chain];
        }
        return found;
    }

    // The items that act for the body, which are not those of a set of weapons that it did not choose. The same list is given until it changes.
    private HeldThing[]? ReadHeld(WorldView world, EntityId who)
    {
        if (entities is null)
        {
            return null;
        }
        _items.Clear();
        _found.Clear();
        world.FindWorn(who, _items);
        foreach (EntityId item in _items)
        {
            if (world.TryGetWearer(item, out EntityId wearer) && wearer == who && !StagedProps.IsShownApart(world, item) && entities.TryGet(world, item, out EntityDefinition? definition))
            {
                _found.Add(definition);
            }
        }
        if (_held.TryGetValue(who, out HeldThing[]? known) && IsSame(known))
        {
            return known;
        }
        if (_held.Count >= _sweepAt)
        {
            ForgetGone(world);
        }
        return _held[who] = [.. _found.Select(definition => new HeldThing(definition.Id, definition.Marks))];
    }

    // Nobody tells the reader who is gone. Each time the list has doubled is seldom enough.
    private void ForgetGone(WorldView world)
    {
        foreach (EntityId known in _held.Keys)
        {
            if (!world.Exists(known))
            {
                _held.Remove(known);
            }
        }
        _sweepAt = Math.Max(LeastToSweep, 2 * _held.Count);
    }

    private bool IsSame(HeldThing[] known)
    {
        if (known.Length != _found.Count)
        {
            return false;
        }
        for (int index = 0; index < known.Length; index++)
        {
            if (known[index].Item != _found[index].Id)
            {
                return false;
            }
        }
        return true;
    }
}
