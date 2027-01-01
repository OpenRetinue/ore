// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using Ore.Content;
using Ore.Simulation.Regions;
using Ore.Simulation.Rules;
using Ore.Simulation.State;
using Ore.Simulation.Things.Moving;
using Ore.Simulation.Things.Using;

namespace Ore.Simulation.Things;

/// <summary>The things of a game that go from one position to another. <see cref="MechanismRules.AddMechanisms"/> creates it.</summary>
public sealed class Mechanisms
{
    private readonly StateKind<MechanismState> _state;

    internal Mechanisms(StateKind<MechanismState> state)
    {
        _state = state;
        Move = new MoveMechanismOperation(this, state);
    }

    /// <summary>Sends a mechanism to a position.</summary>
    public Operation<MoveMechanism, MechanismSent> Move { get; }

    /// <summary>Where the <see cref="Mechanism"/> of a thing is now, if it has one.</summary>
    /// <exception cref="InvalidOperationException">The rule has asked to move it in this call.</exception>
    public bool TryGet(WorldView world, EntityId thing, out MechanismStatus status)
    {
        bool found = TryGet(world, thing, out Mechanism? mechanism, out MechanismState state);
        status = found ? GetStatus(world, mechanism!, state) : default;
        return found;
    }

    /// <summary>Whether a thing has a mechanism in one of some positions. On the way from one of them to another it stays in them.</summary>
    internal bool IsIn(WorldView world, EntityId thing, IReadOnlyList<string> positions) =>
        TryGet(world, thing, out MechanismStatus status) && positions.Contains(status.To) && (!status.IsMoving || positions.Contains(status.From));

    internal bool TryGet(WorldView world, EntityId thing, [NotNullWhen(true)] out Mechanism? mechanism, out MechanismState state)
    {
        ArgumentNullException.ThrowIfNull(world);
        mechanism = world.FindParameters<Mechanism>(thing);
        // Another mechanism that the thing had before may have had more positions.
        if (!world.TryGet(thing, _state, out state) || mechanism is null
            || Math.Max(Math.Max(state.From, state.To), state.Wanted) >= mechanism.Positions.Count)
        {
            int start = mechanism?.Start ?? 0;
            state = new(start, start, start, 0, IsOnTheWay: false);
        }
        return mechanism is not null;
    }

    /// <summary>A mechanism at rest where it is in the end, or null if that is where it starts. One at which somebody stays goes back once they are gone, as they are after a load.
    /// A platform that has not left yet for a place that it shares still has to, since another one may be there.</summary>
    /// <param name="world">The world.</param>
    /// <param name="thing">What has the mechanism.</param>
    /// <param name="state">Where it is now.</param>
    /// <param name="startsAgain">Whether it begins where it starts, whatever its state is.</param>
    internal MechanismState? FindLasting(WorldView world, EntityId thing, MechanismState state, bool startsAgain)
    {
        if (world.FindParameters<Mechanism>(thing) is not { } mechanism || Math.Max(state.To, state.Wanted) >= mechanism.Positions.Count)
        {
            return null;
        }
        int end = startsAgain || mechanism.ReturnsAfter is not null || world.FindParameters<Occupied>(thing) is not null ? mechanism.Start : state.Wanted;
        int at = end != state.To && Platforms?.FindSharing(world, thing, mechanism.Positions[end]).Count > 0 ? state.To : end;
        return at == mechanism.Start && end == at ? null : new(at, at, end, BeganAt: 0, IsOnTheWay: false);
    }

    /// <summary>Where a mechanism is made that is not in the world and is made when somebody comes near, or null if it is not made again.</summary>
    /// <param name="world">The world.</param>
    /// <param name="thing">The name of the thing.</param>
    /// <param name="mechanism">What its level gives it.</param>
    internal MechanismState? FindKept(WorldView world, DefinitionId thing, Mechanism mechanism)
    {
        if (!WorldRegions.TryFindKept(world, thing, out EntityRecord? kept))
        {
            return null;
        }
        MechanismState state = kept?.States.GetValueOrDefault(_state.Name) is { Value.ValueKind: JsonValueKind.Object } value ? value.Value.Deserialize(ThingForms.Default.MechanismState)
            : new(mechanism.Start, mechanism.Start, mechanism.Start, BeganAt: 0, IsOnTheWay: false);
        return Math.Max(state.To, state.Wanted) < mechanism.Positions.Count ? state : new(mechanism.Start, mechanism.Start, mechanism.Start, BeganAt: 0, IsOnTheWay: false);
    }

    /// <summary>What stands in the way of a platform. It is asked before the thing leaves.</summary>
    internal Platforms? Platforms { get; init; }

    /// <summary>Whether somebody stands where the thing would close the way or come to stand at a position, or another platform is there, so that it does not leave yet.</summary>
    internal bool HasToWait(WorldView world, EntityId thing, string from, string to) =>
        IsHeldOpen(world, thing, from, to) || IsGoalTaken(world, thing, to);

    /// <summary>Whether somebody or another platform is where a platform would come to stand at a position.</summary>
    internal bool IsGoalTaken(WorldView world, EntityId thing, string position) => Platforms?.IsGoalTaken(world, thing, position, this) == true;

    /// <summary>Whether somebody stands where the thing would close the way at a position, and it is open now. Whatever closes the ground itself, such as a crate, does not count.
    /// A body waits for nobody, since whoever is close beside it gets away.</summary>
    internal static bool IsHeldOpen(WorldView world, EntityId thing, string from, string to)
    {
        if (!world.IsVolume(thing) || !WouldClose(world, thing, from, to))
        {
            return false;
        }
        using RentedList<EntityId> found = new();
        world.FindInTheWay(thing, found.List);
        foreach (EntityId body in found.List)
        {
            if (!world.ClosesGround(body))
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>Whether the way is open at one position and closed at another.</summary>
    internal static bool WouldClose(WorldView world, EntityId thing, string from, string to)
    {
        using RentedList<EntityId> rules = new();
        world.FindRules(thing, rules.List);
        foreach (EntityId rule in rules.List)
        {
            if (world.GetParameters(rule) is Blocks { Ground: true, In: { } closed } && closed.Contains(to) && !closed.Contains(from))
            {
                return true;
            }
        }
        return false;
    }

    internal static MechanismStatus GetStatus(WorldView world, Mechanism mechanism, in MechanismState state)
    {
        (string from, string to) = (mechanism.Positions[state.From], mechanism.Positions[state.To]);
        bool hasMoved = state.From != state.To;
        long passed = world.Tick - state.BeganAt;
        // Rounded as the timer that tells of its arrival.
        double needed = Math.Max(1, Math.Round((double)mechanism.SecondsOf(from, to) * world.TicksPerSecond, MidpointRounding.AwayFromZero));
        return new(
            from,
            to,
            mechanism.Positions[state.Wanted],
            hasMoved ? (float)Math.Min(1, passed / needed) : 1,
            hasMoved ? passed / (float)world.TicksPerSecond : float.PositiveInfinity);
    }
}
