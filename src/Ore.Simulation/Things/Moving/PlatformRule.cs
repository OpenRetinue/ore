// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Simulation.Rules;
using Ore.Simulation.State;
using Ore.Simulation.Volumes;

namespace Ore.Simulation.Things.Moving;

/// <summary>Begins the rides of a platform, and puts it where its mechanism says when it was made or comes back.</summary>
internal sealed class PlatformRule(Platforms platforms, Mechanisms mechanisms)
    : Rule<Platform>, IOpenGround, IMoveSolidGround, IReactTo<Attached>, IReactTo<Awoke>, IReactTo<MechanismMoved>, IReactTo<MechanismSent>
{
    private readonly Platforms _platforms = platforms;
    private readonly Mechanisms _mechanisms = mechanisms;

    protected internal override Lifetime? GetLifetime(Platform parameters) => Lifetime.UntilRemoved;

    // Whoever comes to the other stop is to find it there, also if it went on while nobody was near.
    protected internal override SleepReasons GetStaysAwakeWhile(Platform parameters) => SleepReasons.OwnerAway;

    protected internal override StackId? GetStack(Platform parameters) => new("things:platform");

    protected internal override StackAnswer Meet(PresentRule present, in ArrivingRule<Platform> arriving) =>
        StackAnswer.KeepPresent(Refusal.Mistake("it is a platform already"));

    protected internal override string? FindFault(Platform parameters)
    {
        IReadOnlyList<PlatformMove> moves = parameters.Moves ?? [];
        string? fault = parameters.Stops is null ? "it has no 'stops'" : PositionMove.FindFault(moves);
        bool isKnown = Enum.IsDefined(parameters.Easing);
        for (int index = 0; fault is null && index < moves.Count; index++)
        {
            isKnown &= Enum.IsDefined(moves[index].Easing);
        }
        return fault ?? (isKnown ? null : "there is no such 'easing'");
    }

    protected internal override Refusal? Check(Platform parameters, EntityId owner, WorldView world) =>
        _platforms.FindPlaced(world, owner) is not { } thing ? Refusal.Mistake("only a thing of a level is a platform")
            : parameters.Carries && !thing.IsVolume ? Refusal.Mistake("only a volume is a platform that carries somebody")
            : parameters.Carries && world.GetVolume(owner).IsOnGround ? Refusal.Mistake("a platform carries those who hover too, so its volume is not 'onGround'")
            : parameters.Carries && world.GetVolume(owner).IsByBody ? Refusal.Mistake("a platform carries those who stand on it, so its volume is not 'byBody'") : null;

    [NoAllocation]
    public ulong? GetOpenGround(RuleAnswer rule)
    {
        if (!Parameters(rule).Carries || !_mechanisms.TryGet(rule.World, rule.Owner, out MechanismStatus status)
            || rule.World.GetVolume(rule.Owner).Position != _platforms.GetPlace(rule.World, rule.Owner, Parameters(rule), status.To))
        {
            return null;
        }
        return Platforms.KeyOf(_platforms.FindThing(rule.World, rule.Owner)!.Id, status.To);
    }

    [NoAllocation]
    public SolidPiece? GetSolidGround(RuleAnswer rule) =>
        Parameters(rule).Carries ? _platforms.GetDeck(rule.World, rule.Owner)
            : _platforms.FindPlaced(rule.World, rule.Owner) is { } thing && _mechanisms.TryGet(rule.World, rule.Owner, out MechanismStatus status)
                ? Platforms.GetPieceWithoutDeck(thing, Parameters(rule), status) : null;

    public void React(RuleContext rule, in Attached happened) => PutWhereItIs(rule);

    public void React(RuleContext rule, in Awoke happened) => PutWhereItIs(rule);

    public void React(RuleContext rule, in MechanismMoved happened)
    {
        if (!happened.HasArrived)
        {
            PutWhereItIs(rule);
        }
    }

    // One that is away leaves without a word.
    public void React(RuleContext rule, in MechanismSent happened)
    {
        if (rule.World.IsAway(rule.Owner))
        {
            PutWhereItIs(rule);
        }
    }

    // A parameter object, one for each ride.
    [IgnoreAllocation]
    private static Ride RideBetween(Vector3 from, Vector3 to, Easing easing) => new(from, to, easing);

    private void PutWhereItIs(RuleContext rule)
    {
        if (!Parameters(rule).Carries || !_mechanisms.TryGet(rule.World, rule.Owner, out MechanismStatus status))
        {
            return;
        }
        Platform platform = Parameters(rule);
        Vector3 to = _platforms.GetPlace(rule.World, rule.Owner, platform, status.To);
        if (status.IsMoving)
        {
            Ride ride = RideBetween(_platforms.GetPlace(rule.World, rule.Owner, platform, status.From), to, platform.EasingOf(status.From, status.To));
            RideRule.Move(rule, ride, status.Fraction);
            rule.Attach(rule.Owner, ride, Lasts.WithRule);
        }
        else if (rule.World.GetVolume(rule.Owner).Position != to)
        {
            RideRule.Arrive(rule, to);
        }
    }
}
