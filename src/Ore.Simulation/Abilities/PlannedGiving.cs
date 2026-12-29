// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content.Formulas;
using Ore.Simulation.Actors;
using Ore.Simulation.Combat;
using Ore.Simulation.Facts;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Abilities;

/// <summary>What an effect gives, at once or over time, or does as harm over time.</summary>
/// <param name="abilities">The abilities.</param>
/// <param name="ability">The one that it belongs to.</param>
/// <param name="content">What content says of it, which gives or harms.</param>
/// <param name="index">The place of the effect among those of its list, by which a shot keeps its numbers.</param>
/// <param name="effect">The effect, which knows who has to be there.</param>
internal sealed class PlannedGiving(Abilities abilities, AbilityDefinition ability, AbilityEffect content, int index, PlannedEffect effect)
{
    private const double LeastMissing = 1e-6;

    private const string GiftStack = "given ";

    // The shortest time in steps, so that a beat is never shorter than a step.
    private const float ShortestTicks = 2;

    // Seconds have single precision, so a time of three steps can be a little less.
    private const double AllButRounding = 1 + 5e-7;

    private readonly Abilities _abilities = abilities;
    private readonly AbilityDefinition _ability = ability;
    private readonly AbilityEffect _content = content;
    private readonly int _index = index;
    private readonly PlannedEffect _effect = effect;
    private (Amount What, Formula By)[]? _gives;

    /// <summary>Whether a shot keeps its numbers, since they read the user and nothing of the hit.</summary>
    public bool KeepsNumbers { get; } = KeepsNumbersOf(abilities, content);

    /// <summary>Its formulas, by their names in content.</summary>
    public IEnumerable<(string Name, Formula? Formula)> Numbers => NumbersOf(_content);

    private (Amount What, Formula By)[] Gives => _gives ??= [.. _content.Gives?.Select(one => (_abilities.Amounts[one.Key], one.Value)) ?? []];

    public string? FindFault() =>
        _content.Gives is { } gives
            ? gives.Keys.FirstOrDefault(name => !_abilities.Amounts.ContainsKey(name)) is { } amount ? $"The game has no amount '{amount}' for abilities."
                : gives.Count == 0 ? "It gives nothing."
                : _content.To is null ? $"'gives' needs 'to', which is '{AbilityPlan.User}' or '{AbilityPlan.Target}'." : null
            : _content.To is null || _content.Over is null ? $"'harms' needs 'over', and 'to', which is '{AbilityPlan.User}' or '{AbilityPlan.Target}'." : null;

    /// <summary>What is wrong with the time that an effect takes, also of one that gives nothing and so has none.</summary>
    public static string? FindFaultOfTime(Abilities abilities, AbilityEffect effect)
    {
        if (effect.Over is { } seconds && ((effect.Gives is null && effect.Harms is null) || (seconds.IsConstant && !PlannedEffect.IsTime(seconds.Evaluate(null)))))
        {
            return "'over' is above 0 seconds, and goes with 'gives' and 'harms'.";
        }
        if ((effect.Every is not null || effect.BeatsAtStart) && effect.Over is null)
        {
            return "'every' and 'beatsAtStart' go with 'over'.";
        }
        if (effect.Every is { } every && !PlannedEffect.IsTime(every))
        {
            return "'every' is above 0 seconds.";
        }
        if (effect is { Every: { } beat, Over: { IsConstant: true } over } && beat > over.Evaluate(null))
        {
            return "'every' is longer than 'over', so no beat has room in that time.";
        }
        if (effect.Again is { } again && (effect.Over is null || (effect.Harms is null ? again is not (SecondDose.Adds or SecondDose.Extends or SecondDose.Joins) : again is SecondDose.Extends or SecondDose.Joins)))
        {
            return "'again' is 'adds', 'extends' or 'joins', or with 'harms' anything but 'extends' and 'joins', and goes with 'over'.";
        }
        if (effect.Over is not null && !abilities.CanGiveOverTime())
        {
            return $"'over' needs {nameof(CombatRules.AddLifeEffects)}, which the game has not called.";
        }
        return null;
    }

    private static IEnumerable<(string Name, Formula? Formula)> NumbersOf(AbilityEffect content) => content.Harms is { } wound
        ? [("amount", wound.Amount), ("over", content.Over)]
        : content.Gives!.Select(static one => (one.Key, (Formula?)one.Value)).Append(("over", content.Over));

    private static bool KeepsNumbersOf(Abilities abilities, AbilityEffect content)
    {
        HashSet<string> roles = [.. NumbersOf(content).Select(static number => number.Formula).OfType<Formula>().SelectMany(abilities.RolesIn)];
        return !roles.Contains(AbilityPlan.Target) && !roles.Contains(AbilityPlan.Point) && !roles.Contains(AnsweredHarm.RoleName)
            && (roles.Contains(AbilityPlan.User) || roles.Contains(AbilityPlan.Maker));
    }

    /// <summary>The numbers that it has now.</summary>
    public KeptGift Keep(FactScope scope)
    {
        Dictionary<string, float> by = _content.Harms is { } wound
            ? new(StringComparer.Ordinal) { [KeptGift.Harm] = wound.Amount.Evaluate(scope) }
            : _content.Gives!.ToDictionary(static one => one.Key, one => one.Value.Evaluate(scope), StringComparer.Ordinal);
        return new(by, _content.Over?.Evaluate(scope) ?? 0);
    }

    /// <summary>Does it now, or begins with what comes over time.</summary>
    public void Begin(RuleContext rule, in EffectAim aim, FactScope scope, FactScope read)
    {
        if (_content.Harms is { } wound)
        {
            Wound(rule, wound, aim, scope, read);
        }
        else
        {
            Give(rule, _content.Gives!, aim, scope, read);
        }
    }

    private void Wound(RuleContext rule, AbilityWound wound, in EffectAim aim, FactScope scope, FactScope read)
    {
        KeptGift? kept = aim.Shot?.Gifts?[_index];
        if (!scope.Has(_content.To!) || (kept is null && !_effect.HasRoles(read)))
        {
            return;
        }
        float amount = (kept?.By[KeptGift.Harm] ?? wound.Amount.Evaluate(read)) * aim.Share;
        if (!(amount > 0))
        {
            return;
        }
        float seconds = kept?.Over ?? _content.Over!.Evaluate(read);
        if (!PlannedEffect.IsTime(seconds))
        {
            rule.ReportError($"'{_content.Over}' of '{_ability.Id}' is {seconds} seconds, so it does no harm.");
            return;
        }
        aim.Item?.UseAll();
        EntityId source = aim.MadeBy ?? aim.Source ?? (scope.Has(AbilityPlan.User) ? aim.User : default);
        rule.Attach(new Attach(scope[_content.To!], DoseOf(rule.World, wound, amount, MathF.Max(seconds, ShortestTicks / rule.World.TicksPerSecond))) { Source = source, Ability = _ability.Id }, out _)
            .MayBeRefused();
    }

    private void Give(RuleContext rule, IReadOnlyDictionary<string, Formula> gives, in EffectAim aim, FactScope scope, FactScope read)
    {
        KeptGift? kept = aim.Shot?.Gifts?[_index];
        if (!scope.Has(_content.To!) || (kept is null && !_effect.HasRoles(read)))
        {
            return;
        }
        EntityId to = scope[_content.To!];
        EntityId source = aim.MadeBy ?? (scope.Has(AbilityPlan.User) ? aim.User : default);
        foreach ((string name, Formula by) in gives)
        {
            float given = kept?.By.GetValueOrDefault(name) ?? by.Evaluate(read);
            if (_content.Over is { } over)
            {
                aim.Item?.Await();
                // What came before it in the list has arrived by then, and is no longer missing.
                rule.Request(_abilities.NoteAmount, new AmountNoted(to, _abilities.Amounts[name]))
                    .Then((Effect: this, aim.Item, Source: source, Given: (double)given, Seconds: kept?.Over ?? over.Evaluate(read)), static (rule, noted, gift) =>
                        gift.Effect.GiveOverTime(rule, noted.Who, noted.Amount, gift.Given, gift.Seconds, gift.Source, gift.Item))
                    .IfRefused(aim.Item, static (_, _, item) => item?.Hear(0, 0));
            }
            else if (_abilities.Amounts[name] is Life life)
            {
                Request<HealOutcome> heal = rule.Request(life.Heal, new Heal(to, Math.Max(0, given)) { Source = source, Ability = _ability.Id }).MayBeRefused();
                if (aim.Item is { } used)
                {
                    used.Await();
                    heal.Then(used, static (_, outcome, used) => used.Hear(outcome.LifeGained, outcome.Amount))
                        .IfRefused(used, static (_, _, used) => used.Hear(0, 0));
                }
            }
            else
            {
                Amount amount = _abilities.Amounts[name];
                if (aim.Item is { } used)
                {
                    used.Await();
                    rule.Request(_abilities.NoteAmount, new AmountNoted(to, amount))
                        .Then(used, static (rule, noted, used) => used.Before = rule.World.Get(noted.Who, noted.Amount)).MayBeRefused();
                    rule.ChangeAmount(new(to, amount, given) { Source = source })
                        .Then((Item: used, Who: to, Amount: amount), static (rule, change, to) => to.Item.Hear(rule.World.Get(to.Who, to.Amount) - to.Item.Before, change))
                        .IfRefused(used, static (_, _, used) => used.Hear(0, 0));
                }
                else
                {
                    rule.ChangeAmount(new(to, amount, given) { Source = source }).MayBeRefused();
                }
            }
        }
    }

    // Of an item only the share is taken that is missing now, less what is still coming, so that a second potion gives no more than the rest.
    private void GiveOverTime(RuleContext rule, EntityId to, Amount amount, double given, float seconds, EntityId source, ItemInUse? item)
    {
        WorldView world = rule.World;
        double share = given > 0 ? 1 : 0;
        if (share > 0 && !PlannedEffect.IsTime(seconds))
        {
            rule.ReportError($"'{_content.Over}' of '{_ability.Id}' is {seconds} seconds, so it gives nothing.");
            share = 0;
        }
        if (item is { IsByAmount: true } && share > 0)
        {
            int beats = BeatsIn(world, seconds);
            double arriving = world.GetArriving(to, amount, given / beats, source) * beats;
            share = arriving > 0 ? Math.Clamp(FindMissing(world, to, amount) / arriving, 0, 1) : 0;
        }
        if (share <= 0)
        {
            item?.Hear(0, 0);
            return;
        }
        rule.Attach(new Attach(to, DoseOf(world, amount, given * share, MathF.Max(seconds * (float)share, ShortestTicks / world.TicksPerSecond))) { Source = source, Ability = _ability.Id }, out _)
            .Then((Item: item, Share: share), static (_, _, taken) => taken.Item?.Hear(taken.Share, 1))
            .IfRefused(item, static (_, _, item) => item?.Hear(0, 0));
    }

    /// <summary>Adds what it would give now, see <see cref="Abilities.FindGifts(WorldView, EntityId, EntityId, List{ItemGift}, EntityId?)"/>.</summary>
    public void FindGifts(FactScope scope, EntityId source, List<ItemGift> found)
    {
        if (_content.Gives is null || !_effect.HasRoles(scope) || !_effect.WhenHolds(scope))
        {
            return;
        }
        WorldView world = scope.World;
        EntityId to = scope[_content.To!];
        float seconds = _content.Over?.Evaluate(scope) ?? 0;
        if (_content.Over is not null && !PlannedEffect.IsTime(seconds))
        {
            return;
        }
        foreach ((Amount amount, Formula by) in Gives)
        {
            double given = by.Evaluate(scope);
            if (!world.Has(to, amount) || given == 0 || (given < 0 && (amount is Life || _content.Over is not null)))
            {
                continue;
            }
            int beats = _content.Over is null ? 1 : BeatsIn(world, seconds);
            found.Add(new(to, amount, world.GetArriving(to, amount, given / beats, source) * beats, FindMissing(world, to, amount), seconds));
        }
    }

    /// <summary>Whether it gives something that is missing, or may do so if there is no target yet.</summary>
    public bool FindsMissing(FactScope scope, bool hasTarget)
    {
        if (_content.Gives is null)
        {
            return false;
        }
        if (!_effect.HasRoles(scope))
        {
            return !hasTarget;
        }
        if (!_effect.WhenHolds(scope))
        {
            return false;
        }
        EntityId to = scope[_content.To!];
        foreach ((Amount amount, Formula by) in Gives)
        {
            if (scope.World.Has(to, amount) && by.Evaluate(scope) is var given
                && (given > 0 ? FindMissing(scope.World, to, amount) > 0 : given < 0 && _content.Over is null && scope.World.Get(to, amount) > 0))
            {
                return true;
            }
        }
        return false;
    }

    private double FindMissing(WorldView world, EntityId who, Amount amount)
    {
        double most = world.GetMaximum(who, amount);
        double missing = most - world.Get(who, amount) - (_content.Over is null ? 0 : world.GetComing(who, amount));
        // Numbers of formulas have single precision, so sums over time end a little beside the maximum.
        return missing > most * LeastMissing ? missing : 0;
    }

    // A parameter object, until rule parameters are structs.
    [IgnoreAllocation]
    private HarmOverTime DoseOf(WorldView world, AbilityWound wound, float sum, float seconds)
    {
        int beats = BeatsIn(world, seconds);
        return new HarmOverTime(Formula.FromNumber(sum / beats))
        {
            Kind = wound.Kind,
            Seconds = seconds,
            Every = TimeOfBeat(seconds, beats),
            BeatsAtStart = _content.BeatsAtStart,
            Again = _content.Again ?? SecondDose.Adds,
            Stack = wound.Stack,
        };
    }

    // A parameter object, until rule parameters are structs.
    [IgnoreAllocation]
    private HealOverTime DoseOf(WorldView world, Amount amount, double sum, float seconds)
    {
        int beats = BeatsIn(world, seconds);
        return new HealOverTime(Formula.FromNumber((float)(sum / beats)))
        {
            What = amount is Life ? null : amount.State.Name,
            Seconds = seconds,
            Every = TimeOfBeat(seconds, beats),
            BeatsAtStart = _content.BeatsAtStart,
            Again = _content.Again ?? SecondDose.Adds,
            // Apart from the rules of content, one of which would take its place.
            Stack = GiftStack + amount.State.Name,
        };
    }

    // At most one in each step.
    private int BeatsIn(WorldView world, float seconds) =>
        (int)Math.Clamp(Math.Min(MathF.Round(seconds / (_content.Every ?? 1)), Math.Floor((double)seconds * world.TicksPerSecond * AllButRounding)), 1, int.MaxValue);

    // Never later than the end, or the last beat would be lost. With the beats at the start never earlier, or there would be one more.
    private float TimeOfBeat(float seconds, int beats) => _content.BeatsAtStart ? MathF.BitIncrement(seconds / beats) : MathF.BitDecrement(seconds / beats);
}
