// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Navigation;
using Ore.Physics.Shapes;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Movement;

/// <summary>How bodies move, as <see cref="RuleSchemaBuilder.AddMovement"/> declared it. <see cref="Walk"/> is the rule that lets one
/// walk.</summary>
public sealed class BodyMovement
{
    private readonly NavigationAgentType[] _agentTypes;
    private readonly Func<WorldView, EntityId, NavigationAgentType?>? _agentTypeOf;
    private readonly Func<WorldView, EntityId, float>? _turnRateOf;
    private readonly Func<WorldView, EntityId, BodyBlocking>? _blockingOf;
    private readonly Func<WorldView, EntityId, uint>? _avoidanceLayersOf;
    private readonly Func<WorldView, EntityId, uint>? _avoidanceMaskOf;
    private readonly Func<WorldView, EntityId, float>? _weightOf;
    private readonly Func<WorldView, EntityId, int>? _pathPriorityOf;
    private readonly Func<WorldView, EntityId, int>? _precedenceOf;

    internal BodyMovement(
        ConditionKind moves,
        ClaimKind<BodyBlocking> blocking,
        ClaimKind<float> hovering,
        StateKind<WalkState> walk,
        ListKind<KeptPlace> corners,
        StateKind<GroundSeen> pathGround,
        StateKind<GroundSeen> groundChanges,
        TurnKind pathChecks,
        StateKind<long> waitsForPath,
        StateKind<SharedSearchSeen> sharedSearch,
        StateKind<LocalPathProgress> aroundMovable,
        FlagKind leadsOffDeck,
        StateKind<SteerState> steer,
        StateKind<FlingState> fling,
        StateKind<JumpState> jump,
        StateKind<AloftState> aloft,
        StateKind<NavigationPlace> carriedTo,
        StateKind<FaceState> face,
        MovementOptions options)
    {
        Moves = moves;
        Blocking = blocking;
        Hovering = hovering;
        Walk = walk;
        Corners = corners;
        PathGround = pathGround;
        GroundChanges = groundChanges;
        PathChecks = pathChecks;
        WaitsForPath = waitsForPath;
        SharedSearch = sharedSearch;
        AroundMovable = aroundMovable;
        LeadsOffDeck = leadsOffDeck;
        PathNodesPerStep = options.PathNodesPerStep;
        Redirect = new RedirectWalkOperation(walk, leadsOffDeck);
        Steer = steer;
        Fling = fling;
        Jump = jump;
        Aloft = aloft;
        CarriedTo = carriedTo;
        MoveLifted = new MoveLiftedOperation(carriedTo);
        Face = face;
        Speed = options.Speed ?? new MoveSpeedValue();
        Terrains = options.Terrains;
        Settings = options.Walks;
        MostMetersToFall = options.MostMetersToFall;
        CarriesJumpers = options.CarriesJumpers;
        _agentTypes = [.. options.AgentTypes];
        _agentTypeOf = options.AgentTypeOf;
        _turnRateOf = options.TurnRateOf;
        _blockingOf = options.BlockingOf;
        _avoidanceLayersOf = options.AvoidanceLayersOf;
        _avoidanceMaskOf = options.AvoidanceMaskOf;
        _weightOf = options.WeightOf;
        _pathPriorityOf = options.PathPriorityOf;
        _precedenceOf = options.PrecedenceOf;
    }

    /// <summary>The claim of whatever moves a body, of which there is one at a time. A walk has it with priority 0, and a
    /// <see cref="Movement.Fling"/> or <see cref="Movement.Jump"/> with 100 unless it says otherwise. A <see cref="Movement.Lift"/> has it with 110, and what throws or slams somebody from there with 120. A rule that moves a body with <see cref="PutBodies"/> claims
    /// it with a higher one, which ends the other.</summary>
    public ConditionKind Moves { get; }

    /// <summary>The claim that says how a body is in the way, which several rules can hold at once. It goes before
    /// <see cref="MovementOptions.BlockingOf"/>.</summary>
    public ClaimKind<BodyBlocking> Blocking { get; }

    /// <summary>The claim of whatever keeps a body above the ground, with the height in metres, see <see cref="Hover"/>.</summary>
    internal ClaimKind<float> Hovering { get; }

    /// <summary>How fast somebody moves on plain ground. Ask <see cref="WorldView.GetMoveSpeed"/> for the speed where they are.</summary>
    public Value<MoveSpeed> Speed { get; }

    /// <summary>Moves somebody whom a <see cref="Movement.Lift"/> holds in the air.</summary>
    public Operation<MoveLifted, MoveLifted> MoveLifted { get; }

    /// <inheritdoc cref="MovementOptions.Terrains"/>
    public Terrains? Terrains { get; }

    internal StateKind<WalkState> Walk { get; }

    internal RedirectWalkOperation Redirect { get; }

    /// <summary>The path of a walk, with its start first.</summary>
    internal ListKind<KeptPlace> Corners { get; }

    /// <summary>The ground that the path of a walk was last found or checked on.</summary>
    internal StateKind<GroundSeen> PathGround { get; }

    /// <summary>Of the world, how often it has seen the ground change.</summary>
    internal StateKind<GroundSeen> GroundChanges { get; }

    /// <summary>The turns in which walks look at the whole of their path again after the ground has changed.</summary>
    internal TurnKind PathChecks { get; }

    /// <summary>Of a walk whose search did not fit into the step, the tick in which it first asked. It has it only while it waits.</summary>
    internal StateKind<long> WaitsForPath { get; }

    /// <summary>Of a walk that waits for a search that others share. It has it only while it waits.</summary>
    internal StateKind<SharedSearchSeen> SharedSearch { get; }

    /// <summary>What a walk remembers of ways around those who may be moved. It has it only once it has looked for one.</summary>
    internal StateKind<LocalPathProgress> AroundMovable { get; }

    /// <summary>Of a walk on a platform on the way, that no way on the deck leads to a goal. It has it only while it waits for the arrival.</summary>
    internal FlagKind LeadsOffDeck { get; }

    internal int? PathNodesPerStep { get; }

    internal StateKind<SteerState> Steer { get; }

    internal StateKind<FlingState> Fling { get; }

    internal StateKind<JumpState> Jump { get; }

    internal StateKind<AloftState> Aloft { get; }

    /// <summary>Of a body that is held in the air, where it is on its way to.</summary>
    internal StateKind<NavigationPlace> CarriedTo { get; }

    internal StateKind<FaceState> Face { get; }

    internal WalkSettings Settings { get; }

    internal float MostMetersToFall { get; }

    internal bool CarriesJumpers { get; }

    internal int[] AddTo(INavigator navigator) => [.. _agentTypes.Select(navigator.AddAgentType)];

    internal BodyBlocking GetBlocking(WorldView world, EntityId entity) => _blockingOf?.Invoke(world, entity) ?? BodyBlocking.KeepsPlace;

    internal uint GetAvoidanceLayers(WorldView world, EntityId entity) => _avoidanceLayersOf?.Invoke(world, entity) ?? 1;

    internal bool HasAvoidanceLayers => _avoidanceLayersOf is not null || _avoidanceMaskOf is not null;

    internal uint GetAvoidanceMask(WorldView world, EntityId entity) => _avoidanceMaskOf?.Invoke(world, entity) ?? uint.MaxValue;

    internal float GetWeight(WorldView world, EntityId entity, CylinderShape body)
    {
        float weight = _weightOf?.Invoke(world, entity) ?? (body.Radius * body.Radius);
        return weight > 0 && float.IsFinite(weight)
            ? weight
            : throw new InvalidOperationException($"{entity} cannot weigh {weight}.");
    }

    internal int GetPathPriority(WorldView world, EntityId entity) => _pathPriorityOf?.Invoke(world, entity) ?? 0;

    internal int GetPrecedence(WorldView world, EntityId entity, int own) => _precedenceOf is null ? own : Math.Max(own, _precedenceOf(world, entity));

    /// <summary>In radians per second.</summary>
    internal float GetTurnRate(WorldView world, EntityId entity)
    {
        float rate = _turnRateOf?.Invoke(world, entity) ?? float.PositiveInfinity;
        return rate >= 0 ? rate : throw new InvalidOperationException($"{entity} cannot turn {rate} radians per second.");
    }

    /// <summary>The index of the kind of walker that the game gives a body, or else of the smallest that it fits in, or -1.</summary>
    internal int FindAgentType(WorldView world, EntityId entity, CylinderShape body)
    {
        if (_agentTypeOf?.Invoke(world, entity) is { } given)
        {
            int index = Array.IndexOf(_agentTypes, given);
            return index >= 0 ? index : throw new InvalidOperationException($"The agent type of {entity} was not declared.");
        }
        return FindSmallestAgentType(body.Radius, body.Height);
    }

    /// <summary>The same for a body that is not there yet, about which the game cannot be asked. Where the game names the kinds and none is as large, it may give a smaller one, so the largest
    /// stands in.</summary>
    internal int FindAgentType(CylinderShape body)
    {
        int smallest = FindSmallestAgentType(body.Radius, body.Height);
        if (smallest >= 0 || _agentTypeOf is null)
        {
            return smallest;
        }
        int largest = 0;
        for (int index = 1; index < _agentTypes.Length; index++)
        {
            if ((_agentTypes[index].Radius, _agentTypes[index].Height).CompareTo((_agentTypes[largest].Radius, _agentTypes[largest].Height)) > 0)
            {
                largest = index;
            }
        }
        return largest;
    }

    /// <summary>The index of the smallest kind of walker that is at least so large, or -1.</summary>
    internal int FindSmallestAgentType(float radius, float height)
    {
        int best = -1;
        for (int index = 0; index < _agentTypes.Length; index++)
        {
            NavigationAgentType type = _agentTypes[index];
            if (type.Radius >= radius
                && type.Height >= height
                && (best < 0 || (type.Radius, type.Height).CompareTo((_agentTypes[best].Radius, _agentTypes[best].Height)) < 0))
            {
                best = index;
            }
        }
        return best;
    }
}
