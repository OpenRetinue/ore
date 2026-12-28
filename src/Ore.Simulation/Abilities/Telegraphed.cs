// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Simulation.Actors;
using Ore.Simulation.Rules;
using Ore.Simulation.State;
using Ore.Simulation.Volumes;

namespace Ore.Simulation.Abilities;

/// <summary>On a sign that an <see cref="AbilityTelegraph"/> has created: what happens there as it ends.</summary>
/// <param name="Delayed">What the sign belongs to.</param>
/// <param name="Turn">Which time it is, from 1 on.</param>
/// <param name="Place">Where, on the ground.</param>
/// <param name="Seconds">How long it stands.</param>
/// <param name="LeavesAfter">After how many seconds its effects are done: with the end, or earlier for a shot from above, so that it lands then.</param>
internal sealed record Telegraphed(DelayedEffects Delayed, int Turn, Vector3 Place, float Seconds, float LeavesAfter) : RuleParameters, IContinuesUse
{
    AbilityShot IContinuesUse.Kept => Delayed.Kept;

    Vector3? IContinuesUse.Origin => Place;
}

/// <param name="EndsAt">The tick in which the sign ends.</param>
/// <param name="HasLeft">Whether its effects are done.</param>
internal readonly record struct TelegraphState(long EndsAt, bool HasLeft);

internal enum TelegraphTimer
{
    Leaves,
    Ends,
}

internal sealed class TelegraphedRule(Abilities abilities)
    : Rule<Telegraphed, TelegraphState>, IReactTo<Attached>, IReactTo<Ended>, IReactTo<EnteredVolume>, IReactToTimer<TelegraphTimer>, IReactToWatched<Died>, IReactToWatched<Left>, IReactToWatched<Removed>
{
    private readonly Abilities _abilities = abilities;

    protected internal override bool EndsWhenItThrows => true;

    public void React(RuleContext rule, in Ended happened) => OwnEntity.EndWith(rule, happened);

    public void React(RuleContext rule, in Attached happened)
    {
        Telegraphed sign = Parameters(rule);
        SetState(rule, new(rule.World.Tick + (long)MathF.Round(sign.Seconds * rule.World.TicksPerSecond), HasLeft: false));
        AbilityShot kept = sign.Delayed.Kept;
        rule.Request(_abilities.TellTelegraphed, new AbilityTelegraphed(kept.User, kept.MadeBy ?? kept.User, kept.Ability.Id, rule.Owner, sign.Place, sign.Seconds)).MayBeRefused();
        if (_abilities.WarnsAsTheyAppear)
        {
            TellThoseNear(rule, kept.MadeBy ?? kept.User);
        }
        if (sign.LeavesAfter == 0)
        {
            Leave(rule);
        }
        else if (sign.LeavesAfter < sign.Seconds)
        {
            rule.StartTimer(TelegraphTimer.Leaves, sign.LeavesAfter, countsWhileAsleep: true);
        }
        // As the rule that made it does, which never sleeps and takes it away in the end.
        rule.StartTimer(TelegraphTimer.Ends, sign.Seconds, countsWhileAsleep: true);
        if (DelayedRule.EffectOf(_abilities, sign.Delayed).NeedsShooter)
        {
            rule.Watch(kept.User);
        }
    }

    public void React(RuleContext rule, in EnteredVolume happened)
    {
        Telegraphed sign = Parameters(rule);
        // Whoever was there as it appeared comes into it within a step.
        if (_abilities.WarnsAsSomebodyEnters && State(rule).EndsAt - rule.World.Tick < (long)MathF.Round(sign.Seconds * rule.World.TicksPerSecond) - 1)
        {
            AbilityShot kept = sign.Delayed.Kept;
            rule.Request(_abilities.TellAppeared, new TelegraphAppeared(happened.Who, rule.Owner, kept.MadeBy ?? kept.User)).MayBeRefused();
        }
    }

    public void ReactToWatched(RuleContext rule, EntityId watched, in Died happened) => EndInVain(rule);

    public void ReactToWatched(RuleContext rule, EntityId watched, in Left happened) => EndInVain(rule);

    public void ReactToWatched(RuleContext rule, EntityId watched, in Removed happened) => EndInVain(rule);

    public void ReactToTimer(RuleContext rule, TelegraphTimer timer, int times)
    {
        // One that was away until after its end only goes.
        if (!State(rule).HasLeft && rule.World.Tick <= State(rule).EndsAt)
        {
            Leave(rule);
        }
        if (timer == TelegraphTimer.Ends)
        {
            rule.Remove(rule.Owner);
        }
    }

    // Without whoever would have shot nothing comes any more. A shot that has left comes down.
    private static void EndInVain(RuleContext rule)
    {
        if (!State(rule).HasLeft)
        {
            rule.Remove(rule.Owner);
        }
    }

    private void TellThoseNear(RuleContext rule, EntityId source)
    {
        Volume volume = rule.World.GetVolume(rule.Owner);
        using RentedList<EntityId> near = new();
        rule.World.FindTargets(volume.Position, volume.Shape.Size.Length() / 2, near.List);
        foreach (EntityId who in near.List)
        {
            rule.Request(_abilities.TellAppeared, new TelegraphAppeared(who, rule.Owner, source)).MayBeRefused();
        }
    }

    private void Leave(RuleContext rule)
    {
        SetState(rule, State(rule) with { HasLeft = true });
        Telegraphed sign = Parameters(rule);
        DelayedRule.EffectOf(_abilities, sign.Delayed).TakeDelayed(rule, sign.Delayed, new(sign.Turn, sign.Place, sign.Place, 0), default);
    }
}
