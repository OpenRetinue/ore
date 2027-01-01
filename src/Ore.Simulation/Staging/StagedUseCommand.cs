// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Globalization;
using System.Numerics;
using Ore.Content;
using Ore.Physics;
using Ore.Simulation.Abilities;
using Ore.Simulation.Combat;
using Ore.Simulation.Commands;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Staging;

/// <summary>The command <c>use</c> with an <c>outcome</c>.</summary>
internal sealed class StagedUseCommand(Abilities.Abilities abilities)
{
    private const string Outcome = "outcome";
    private const string Harm = "harm";
    private const string By = "by";
    private const string At = "at";
    private const string As = "as";
    private const string To = "to";
    private const string BackSeconds = "backSeconds";

    private readonly Abilities.Abilities _abilities = abilities;

    public void AddTo(GameCommands commands) => commands.AddOverload(
        "use",
        [CommandParameter.OneOf<StagedOutcome>(Outcome), CommandParameter.Formula(Harm, least: 0).AsOptional(), CommandParameter.Number(By, least: 0).AsOptional(),
            CommandParameter.PlaceOnBody(At).AsOptional(), CommandParameter.Prop(As).AsOptional(), CommandParameter.Somebody(To).AsOptional(), CommandParameter.Number(BackSeconds, least: 0).AsOptional()],
        Start,
        limit: 30,
        FindFault,
        static read => ((AbilityDefinition)read["ability"]).WindUp is { } windUp && Abilities.Abilities.TryGetConstant(windUp, out float seconds) ? seconds : 0,
        call =>
        {
            float windUp = _abilities.GetTimes(call.World, call["who"], AbilityOf(call), call["target"]).WindUp;
            return windUp + (FindFlight(call.World, call["who"], AbilityOf(call), call["target"], windUp) ?? 0);
        },
        isForScenes: true);

    private string? FindFault(IReadOnlyDictionary<string, object> read)
    {
        AbilityDefinition ability = (AbilityDefinition)read["ability"];
        StagedOutcome outcome = (StagedOutcome)read[Outcome];
        return _abilities.PlanOf(ability) is { HasStrike: false, Shown: null } ? $"'{ability.Id}' strikes nobody and shoots nothing, so it has no '{Outcome}'."
            : outcome is not (StagedOutcome.Hit or StagedOutcome.Returned) && read.ContainsKey(Harm) ? $"Only the '{Outcome}' 'hit' or 'returned' has '{Harm}'."
            : outcome is not (StagedOutcome.Missed or StagedOutcome.Returned) && read.ContainsKey(By) ? $"Only the '{Outcome}' 'missed' or 'returned' has '{By}'."
            : outcome != StagedOutcome.Returned && (read.ContainsKey(To) || read.ContainsKey(BackSeconds)) ? $"Only the '{Outcome}' 'returned' has '{To}' and '{BackSeconds}'."
            : outcome is StagedOutcome.Stays or StagedOutcome.Returned && _abilities.PlanOf(ability).Shown is null ? $"'{ability.Id}' shoots nothing that stays or comes back."
            : outcome == StagedOutcome.Stays != read.ContainsKey(As) ? $"The '{Outcome}' 'stays' needs the prop that stays there as '{As}', and no other has it."
            : outcome != StagedOutcome.Stays && read.ContainsKey(At) ? $"Only the '{Outcome}' 'stays' has '{At}'."
            : null;
    }

    private void Start(RuleContext rule, CommandCall call, ICommandGiver giver)
    {
        WorldView world = rule.World;
        (EntityId user, EntityId target, AbilityDefinition ability) = (call["who"], call["target"], AbilityOf(call));
        StagedOutcome outcome = call.GetOneOf<StagedOutcome>(Outcome);
        WeaponSwing? swing = _abilities.DrawSwing(world, rule.Random, user, ability);
        AbilityTimes times = _abilities.GetTimes(world, user, ability, target, swing);
        float usual = swing is null ? times.WindUp : _abilities.GetTimes(world, user, ability, target).WindUp;
        float? flight = FindFlight(world, user, ability, target, usual);
        if ((flight is not null ? FindWall(world, user, ability, target) : outcome != StagedOutcome.Missed ? FindDistanceBeyond(world, user, ability, target) : null) is { } looksWrong)
        {
            giver.ReportOne(rule, looksWrong);
        }
        float? harm = call.FindNumber(Harm);
        StagedBlow blow = new(_abilities.ReferenceOf(ability), target, outcome)
        {
            PassesBy = outcome != StagedOutcome.Missed ? null : call.FindNumber(By) ?? StagedBlow.UsualBy,
            StopsBefore = outcome == StagedOutcome.Returned ? call.FindNumber(By) ?? 0 : 0,
            Harm = outcome == StagedOutcome.Hit ? harm : null,
        };
        (float windUp, float flies) = FitToEntry(world, call, usual, flight ?? 0) ?? (times.WindUp, flight ?? 0);
        StagedUse use = new(blow, windUp, times.Lasts, times.Recovery) { Swing = swing?.Id, Blows = [.. _abilities.WorkOutBlows(world, user, ability, swing).AsSpan()] };
        if (outcome == StagedOutcome.Stays)
        {
            use = use with { Flight = flies, Prop = call[As], At = call.Has(At) ? call.GetPlaceOnBody(At) : new() { First = new(target, null) } };
        }
        else if (flight is not null)
        {
            if (outcome == StagedOutcome.Returned)
            {
                EntityId to = call.Has(To) ? call[To] : user;
                float back = call.FindNumber(BackSeconds)
                    ?? Math.Max(0, AbilityReach.Between(world, target, new AbilityTarget(to)) ?? 0) / _abilities.PlanOf(ability).Shown!.What.Definition.Projectile!.Speed;
                use = use with { Back = new(blow.Ability, to, StagedOutcome.Hit) { Harm = harm }, BackSeconds = back };
            }
            // Bound to the scene alone: a shot that has left arrives also if whoever loosed it goes down.
            use = use with { Flight = flies, ShotBoundTo = giver.MakeLasting(rule, new Attach(world.Entity, use)).BoundTo };
        }
        giver.FollowRule(rule, new Attach(user, use));
    }

    // Such that it counts when it has to, or null if nothing says when or the time is too short, which the scene has told by then.
    private static (float WindUp, float Flight)? FitToEntry(WorldView world, CommandCall call, float windUp, float flight)
    {
        const int Spare = 1;
        if (call.SecondsToEffect is not (>= 0 and var there))
        {
            return null;
        }
        (long steps, long flies) = (ToSteps(world, there), ToSteps(world, flight));
        if (steps < ToSteps(world, windUp) + flies - Spare)
        {
            return null;
        }
        flies = Math.Min(flies, steps);
        return ((steps - flies) / (float)world.TicksPerSecond, flies / (float)world.TicksPerSecond);
    }

    private static long ToSteps(WorldView world, float seconds) => (long)Math.Round((double)seconds * world.TicksPerSecond);

    // The seconds that its shot flies, or null if it is no shot.
    private float? FindFlight(WorldView world, EntityId user, AbilityDefinition ability, EntityId target, float after)
    {
        if (_abilities.PlanOf(ability).Shown is not { } shooting)
        {
            return null;
        }
        AbilityTarget aim = new(target);
        return shooting.ForeseeFlight(world, Abilities.Abilities.AimAt(world, user, ability, aim, isReaction: false), after)
            ?? Math.Max(0, AbilityReach.Between(world, user, aim) ?? 0) / shooting.What.Definition.Projectile!.Speed;
    }

    // It flies through it.
    private Refusal? FindWall(WorldView world, EntityId user, AbilityDefinition ability, EntityId target)
    {
        Vector3 from = _abilities.PlanOf(ability).FromPlace is { } shooting && shooting.TryFindPlace(world, out Vector3 place, out _) ? place : StagedAim.FindMiddleOfUser(world, user);
        Vector3 to = Abilities.Abilities.AimAt(world, user, ability, new AbilityTarget(target), isReaction: false).Point;
        return world.IsClear(from, to, SolidFor.Shots) ? null : new($"something solid is between them, and the shot of '{ability.Id}' flies through it") { Kind = AbilityReasons.NoSight };
    }

    // It is shown all the same, and looks as if it struck the air.
    private Refusal? FindDistanceBeyond(WorldView world, EntityId user, AbilityDefinition ability, EntityId target)
    {
        AbilityTarget aim = new(target);
        if (_abilities.GetRange(world, user, ability) is not { } most || AbilityReach.Between(world, user, aim) is not { } meters)
        {
            return null;
        }
        float range = _abilities.FromBodyToBody(world, user, ability, aim, most);
        if (meters <= range + _abilities.GetSpareRange(world, user, ability, most))
        {
            return null;
        }
        return new(string.Create(CultureInfo.InvariantCulture, $"it is shown from {meters:0.##} m away, and '{ability.Id}' reaches {range:0.##} m")) { Kind = AbilityReasons.TooFar };
    }

    private static AbilityDefinition AbilityOf(CommandCall call) => call.GetDefinition<AbilityDefinition>("ability");
}
