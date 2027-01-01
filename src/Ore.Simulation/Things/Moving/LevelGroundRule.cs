// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.Rules;
using Ore.Simulation.State;
using Ore.Simulation.Volumes;

namespace Ore.Simulation.Things.Moving;

/// <summary>Says where the triangles and the floor of a <see cref="LevelGround"/> are.</summary>
internal sealed class LevelGroundRule(Platforms platforms, Mechanisms mechanisms) : Rule<LevelGround>, IOpenGround, IMoveSolidGround
{
    private readonly Platforms _platforms = platforms;
    private readonly Mechanisms _mechanisms = mechanisms;

    protected internal override Lifetime? GetLifetime(LevelGround parameters) => Lifetime.UntilRemoved;

    protected internal override StackId? GetStack(LevelGround parameters) => new("things:ground");

    protected internal override StackAnswer Meet(PresentRule present, in ArrivingRule<LevelGround> arriving) =>
        StackAnswer.KeepPresent(Refusal.Mistake("it is a piece of ground already"));

    protected internal override string? FindFault(LevelGround parameters) => parameters.In is [] ? "it is there in no position" : null;

    protected internal override Refusal? Check(LevelGround parameters, EntityId owner, WorldView world) =>
        _platforms.FindThing(world, owner) is null ? Refusal.Mistake("only a thing of a level that is a volume is a piece of its ground") : null;

    [NoAllocation]
    public ulong? GetOpenGround(RuleAnswer rule) =>
        Parameters(rule).Walked && IsThere(rule) && _platforms.FindThing(rule.World, rule.Owner) is { } thing ? Platforms.KeyOfFloor(thing.Id) : null;

    [NoAllocation]
    public SolidPiece? GetSolidGround(RuleAnswer rule) =>
        _platforms.GetDeck(rule.World, rule.Owner) is { } piece ? piece with { IsAway = !IsThere(rule) } : null;

    private bool IsThere(RuleAnswer rule) =>
        !rule.World.IsDead(rule.Owner) && (Parameters(rule).In is not { } positions || IsIn(rule.World, rule.Owner, positions));

    // A move that takes no time still arrives a step later. Of two floors that take turns, neither would be there in that step.
    private bool IsIn(WorldView world, EntityId thing, IReadOnlyList<string> positions) =>
        _mechanisms.TryGet(world, thing, out Mechanism? mechanism, out MechanismState state)
        && mechanism.SecondsOf(mechanism.Positions[state.From], mechanism.Positions[state.To]) == 0
            ? positions.Contains(mechanism.Positions[state.To])
            : _mechanisms.IsIn(world, thing, positions);
}
