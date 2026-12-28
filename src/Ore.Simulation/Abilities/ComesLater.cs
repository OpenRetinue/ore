// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Navigation;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Abilities;

/// <summary>On an entity that is there from the effect of an ability until what it leaves has come and is gone again, for <see cref="AbilityLeaves.After"/>.</summary>
/// <param name="Left">What it leaves.</param>
/// <param name="User">Whose it is, who may be gone later.</param>
/// <param name="After">Seconds until it comes.</param>
/// <param name="Seconds">How long it then stays, or null.</param>
/// <param name="Place">Where the target or the point was at the effect, or the place that <see cref="AbilityLeaves.Placement"/> found.</param>
/// <param name="Facing">Where the user looked then.</param>
internal sealed record ComesLater(LeftBehind Left, EntityId User, float After, float? Seconds, NavigationPlace Place, float Facing) : RuleParameters;

internal enum ComesLaterTimer
{
    Comes,
}

internal sealed class ComesLaterRule(Abilities abilities)
    : Rule<ComesLater, LeftBehindState>, IReactTo<Attached>, IReactTo<StartedRuleEnded>, IReactTo<Ended>, IReactToTimer<ComesLaterTimer>
{
    private readonly Abilities _abilities = abilities;

    protected internal override bool EndsWhenItThrows => true;

    protected internal override Lifetime? GetLifetime(ComesLater parameters) => Lifetime.UntilRemoved;

    public void React(RuleContext rule, in Attached happened) => rule.StartTimer(ComesLaterTimer.Comes, Parameters(rule).After);

    public void ReactToTimer(RuleContext rule, ComesLaterTimer timer, int times)
    {
        ComesLater later = Parameters(rule);
        WorldView world = rule.World;
        string? holder = later.Left.Ability.Definition.Leaves! is { Attach: null, CarriedBy: var carrier } ? carrier : later.Left.Ability.Definition.Leaves!.To;
        EntityId needed = holder == AbilityPlan.Target ? later.Left.Target.Who : holder == AbilityPlan.User ? later.User : default;
        if (needed != default && !world.Exists(needed))
        {
            rule.End();
            return;
        }
        EntityId target = later.Left.Target.Who;
        bool isPlaced = later.Left.Ability.Definition.Leaves!.Placement is not null;
        NavigationPlace at = !isPlaced && target != default && world.Exists(target) && !world.IsAway(target) && LeftBehindRule.GroundOf(world, later.Left.Target) is { } place ? place : later.Place;
        LeftBehindRule.Arrive(rule, _abilities, later.Left, later.User, later.Seconds, (at, later.Facing), static (_, _, _) => false, static (rule, state) => SetState(rule, state));
    }

    public void React(RuleContext rule, in StartedRuleEnded happened)
    {
        if (new WeakId(happened.Rule) == State(rule).Rule)
        {
            SetState(rule, default);
            rule.End();
        }
    }

    public void React(RuleContext rule, in Ended happened)
    {
        if (rule.World.TryResolve(State(rule).Thing, out EntityId thing))
        {
            if (Parameters(rule).Left.Ability.Definition.Leaves!.Attach is null)
            {
                rule.Remove(thing);
            }
            else
            {
                rule.End(thing);
            }
        }
        OwnEntity.EndWith(rule, happened);
    }
}
