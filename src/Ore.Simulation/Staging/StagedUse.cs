// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Content;
using Ore.Navigation;
using Ore.Simulation.Abilities;
using Ore.Simulation.Commands;
using Ore.Simulation.Movement;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Staging;

/// <summary>An order to use an ability whose end is decided beforehand. It asks for nothing that a use in play needs, and makes no blow.</summary>
/// <param name="Blow">What it is and how it ends.</param>
/// <param name="WindUp">Seconds until the blow.</param>
/// <param name="Lasts">Seconds for which it goes on after that.</param>
/// <param name="Recovery">Seconds from there to the end.</param>
internal sealed record StagedUse(StagedBlow Blow, float WindUp, float Lasts, float Recovery) : AbilityInUse(Blow.Ability!, WindUp, Lasts, Recovery), IOnlyInPlay
{
    /// <summary>The seconds that its shot flies, or null for a blow by hand.</summary>
    public float? Flight { get; init; }

    /// <summary>The blow of its shot on the way back, or null if it does not come back.</summary>
    public StagedBlow? Back { get; init; }

    /// <summary>The seconds that its shot flies back.</summary>
    public float BackSeconds { get; init; }

    /// <summary>The prop that is shot, and stays where it arrives, or null.</summary>
    public EntityId? Prop { get; init; }

    /// <summary>Where the prop stays.</summary>
    public PlaceOnBody? At { get; init; }

    /// <summary>With what the shot ends, such as the run of a scene that is broken off.</summary>
    public IReadOnlyList<EntityId>? ShotBoundTo { get; init; }
}

/// <summary>Shows the use as <see cref="AbilityAction"/> would, with its stages and timers, and ends it as was decided.</summary>
internal sealed class StagedUseRule(Abilities.Abilities abilities, StagedBlows blows, StagedProps props, TellOperation<StagedShotLeft> shotLeft) : Rule<StagedUse, AbilityActionState>, IReactTo<Attached>, IReactTo<Ended>, IReactToTimer<AbilityActionTimer>
{
    public const string Name = "abilities:staged-use";

    private readonly Abilities.Abilities _abilities = abilities;
    private readonly StagedBlows _blows = blows;
    private readonly StagedProps _props = props;
    private readonly TellOperation<StagedShotLeft> _shotLeft = shotLeft;

    protected internal override bool EndsWhenItThrows => true;

    protected internal override Lifetime? GetLifetime(StagedUse parameters) => Lifetime.UntilDown;

    protected internal override StackId? GetStack(StagedUse parameters) => _abilities.Options.Orders.Line;

    protected internal override IEnumerable<ClaimKind> GetStoppedBy(StagedUse parameters) => _abilities.PlanOf(parameters.Ability.Definition).StoppedBy;

    public void React(RuleContext rule, in Attached happened)
    {
        StagedUse use = Parameters(rule);
        // Their orders have ended as this one took the place of them, but a blow that has begun would still land.
        using RentedList<EntityId> actions = new();
        rule.World.FindStack(rule.Owner, _abilities.Options.Actions, actions.List);
        foreach (EntityId action in actions.List)
        {
            rule.End(action);
        }
        Face(rule, use);
        AbilityDefinition ability = use.Ability.Definition;
        rule.Request(_abilities.TellStarted, new AbilityStarted(rule.Owner, ability.Id, new AbilityTarget(use.Blow.Target), use.WindUp, use.Lasts, use.Recovery)
        {
            IsStaged = true,
            Swing = use.Swing,
            AttachmentPoint = _abilities.FindAttachmentPoint(rule.World, rule.Owner, ability),
        });
        rule.StartTimer(AbilityActionTimer.Effect, use.WindUp);
    }

    public void ReactToTimer(RuleContext rule, AbilityActionTimer timer, int times)
    {
        StagedUse use = Parameters(rule);
        switch (timer)
        {
            case AbilityActionTimer.Effect:
                if (use.Flight is { } seconds)
                {
                    Loose(rule, use, seconds);
                }
                else
                {
                    Vector3 from = StagedAim.FindMiddleOfUser(rule.World, rule.Owner);
                    _blows.Land(rule, rule.Owner, use.Blow, StagedAim.TryFind(rule.World, use.Blow, from, 0, out Vector3 point) ? point : from, isShot: false);
                }
                SetState(rule, State(rule) with { Stage = AbilityStage.Lasts });
                if (use.Lasts > 0)
                {
                    rule.StartTimer(AbilityActionTimer.Over, use.Lasts);
                    return;
                }
                Recover(rule, use);
                return;
            case AbilityActionTimer.Over:
                Recover(rule, use);
                return;
            case AbilityActionTimer.Done:
                rule.End();
                return;
        }
    }

    public void React(RuleContext rule, in Ended happened) =>
        rule.Request(_abilities.TellEnded, new AbilityEnded(rule.Owner, Parameters(rule).Ability.Id, happened.Reason, State(rule).Stage != AbilityStage.WindUp)).MayBeRefused();

    // Once for each shot of a scene.
    [IgnoreAllocation]
    private void Loose(RuleContext rule, StagedUse use, float seconds)
    {
        WorldView world = rule.World;
        AbilityDefinition ability = use.Ability.Definition;
        PlannedShooting shooting = _abilities.PlanOf(ability).FromUser!;
        Vector3 aim = Abilities.Abilities.AimAt(world, rule.Owner, ability, new AbilityTarget(use.Blow.Target), isReaction: false).Point;
        Vector3 from = _abilities.FindShotStart(world, ability, shooting, rule.Owner, default, use.Blow.Target, aim);
        if (use.Prop is { } prop)
        {
            if (world.Exists(prop))
            {
                StagedProp way = new(prop) { From = new() { Point = from }, To = use.At, Turn = _props.FindTurn(world, prop), Seconds = seconds, Gravity = shooting.What.Definition.Projectile!.Gravity };
                PropCommands.Replace(rule, StagedProps.FindWayOf(world, prop), prop, way);
            }
        }
        else
        {
            StagedShot shot = new(rule.Owner, use.Blow, shooting.What, from, seconds)
            {
                Back = use.Back is { } back ? new(use.Blow.Target, back, shooting.What, default, use.BackSeconds) : null,
            };
            rule.Attach(new Attach(world.Entity, shot) { Lasts = Lasts.ByItself, BoundTo = use.ShotBoundTo }, out _);
        }
        rule.Request(_shotLeft, new StagedShotLeft(rule.Owner, use.Blow.Target, ability.Id, shooting.What.Id, from));
    }

    private static void Recover(RuleContext rule, StagedUse use)
    {
        SetState(rule, State(rule) with { Stage = AbilityStage.Recovery });
        rule.StartTimer(AbilityActionTimer.Done, use.Recovery);
    }

    // Whoever misses looks past the target from the start, wherever that goes.
    private static void Face(RuleContext rule, StagedUse use)
    {
        WorldView world = rule.World;
        Vector3 from = StagedAim.FindMiddleOfUser(world, rule.Owner);
        if (use.Blow.Target == rule.Owner || !StagedAim.TryFind(world, use.Blow, from, 0, out Vector3 point))
        {
            return;
        }
        bool follows = use.Blow.PassesBy is null && world.TryGetPlace(use.Blow.Target, out _);
        rule.Attach(rule.Owner, follows ? AbilityActionRule.FaceTo(rule, use.Blow.Target) : AbilityActionRule.FaceAt(rule, new NavigationPlace(point)), Lasts.WithRule);
    }
}
