// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Navigation;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Abilities;

/// <summary>On an entity that is there for a step where somebody died, and is the means of the blows: what an ability of theirs does there.</summary>
/// <param name="Kept">The ability with its numbers at the death, as a shot keeps one.</param>
/// <param name="Killer">Who caused the death, or the default for nobody. They may be gone.</param>
/// <param name="Target">Whom it is done to, or the default for the place alone.</param>
/// <param name="Place">Where they died.</param>
/// <param name="Point">The middle of their body there.</param>
internal sealed record DeathEffect(AbilityShot Kept, EntityId Killer, EntityId Target, NavigationPlace Place, Vector3 Point) : RuleParameters, IContinuesUse
{
    Vector3? IContinuesUse.Origin => Point;
}

internal enum DeathEffectTimer
{
    Due,
}

internal sealed class DeathEffectRule(Abilities abilities) : Rule<DeathEffect>, IReactTo<Attached>, IReactToTimer<DeathEffectTimer>
{
    private readonly Abilities _abilities = abilities;

    // A step later, so that deaths that lead to each other never pile up in one.
    public void React(RuleContext rule, in Attached happened) => rule.StartTimer(DeathEffectTimer.Due, seconds: 0);

    public void ReactToTimer(RuleContext rule, DeathEffectTimer timer, int times)
    {
        WorldView world = rule.World;
        DeathEffect effect = Parameters(rule);
        AbilityShot kept = effect.Kept;
        AbilityDefinition ability = kept.Ability.Definition;
        bool hasTarget = effect.Target != default && world.TryGetPlace(effect.Target, out _);
        EntityId target = hasTarget ? effect.Target : default;
        EffectAim aim = EffectAim.Of(kept, target, hasTarget && world.TryGetAim(target, out TargetShape shape) ? shape.Middle : effect.Point) with
        {
            From = effect.Point,
            IsOfDeath = true,
            Aimed = hasTarget ? world.GetPlaceOnGround(target).Position : effect.Place.Position,
            Source = ability.Source == AbilitySource.Killer ? effect.Killer : null,
        };
        rule.Request(_abilities.TellDeathEffect, new DeathEffectBegins(
            rule.Owner, new AbilityUsed(kept.User, ability.Id, hasTarget ? new(target) : new(effect.Place), IsReaction: true, TurnsOff: false))).MayBeRefused();
        IReadOnlyList<PlannedEffect> effects = _abilities.PlanOf(ability).Do;
        for (int index = 0; index < effects.Count; index++)
        {
            effects[index].DoInTurn(rule, aim);
        }
        rule.Remove(rule.Owner);
    }
}

internal readonly record struct DeathEffectBegins(EntityId There, AbilityUsed Used);

// Told of what is there, since the user may be gone.
internal sealed class DeathEffectOperation : Operation<DeathEffectBegins, DeathEffectBegins>
{
    protected internal override void Describe(in DeathEffectBegins request, OperationScope scope)
    {
        scope.AddTarget(request.Used.Target.Who != default ? request.Used.Target.Who : request.There);
        scope.SetSource(request.Used.User);
    }

    protected internal override DeathEffectBegins Resolve(in DeathEffectBegins request, OperationRolls rolls) => request;

    protected internal override bool CanBeReplaced(in DeathEffectBegins outcome) => false;

    protected internal override void Apply(in DeathEffectBegins request, in DeathEffectBegins outcome, OperationChanges changes)
    {
    }

    protected internal override void Tell(in DeathEffectBegins request, in DeathEffectBegins outcome, OperationEvents events) => events.Tell(outcome.Used);
}
