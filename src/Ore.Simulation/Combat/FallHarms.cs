// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Content.Formulas;
using Ore.Simulation.Actors;
using Ore.Simulation.Facts;
using Ore.Simulation.Movement;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Combat;

/// <summary>Harms those who land from a fall, and whoever is thrown at somebody with whom they strike, as the content says.</summary>
internal sealed class FallHarms(FactNames names, Life life, ContentRecord<FallHarm> record)
{
    public const string HeightName = "fall_height";
    public const string SpeedName = "fall_speed";

    public const string ImpactSpeedName = "impact_speed";

    // Of nobody. They keep the names out of formulas that are not about a fall or an impact.
    public const string FallRole = "fall";
    public const string ImpactRole = "impact";

    // The other one of the two who collide.
    public const string OtherRole = "other";

    private readonly FactNames _names = names;
    private readonly Life _life = life;
    private readonly ContentRecord<FallHarm> _record = record;

    public IEnumerable<ContentProblem> FindProblems()
    {
        if (_record.ValueOrDefault is { } harm && _names.RolesIn(harm.Amount).Any(static role => role is not (FactNames.Owner or FallRole)))
        {
            yield return new ContentProblem
            {
                Path = _record.Path,
                Code = ContentErrors.Invalid,
                Message = $"A fall has only '{HeightName}', '{SpeedName}' and whoever fell, whose names have no role, as in 'strength'.",
                JsonPath = "$.amount",
            };
        }
        if (_record.ValueOrDefault?.Impact is { } impact && _names.RolesIn(impact).Any(static role => role is not (FactNames.Owner or OtherRole or ImpactRole)))
        {
            yield return new ContentProblem
            {
                Path = _record.Path,
                Code = ContentErrors.Invalid,
                Message = $"An impact has only '{ImpactSpeedName}', whoever is harmed, whose names have no role, as in 'strength', and '{OtherRole}', as in '{OtherRole}.strength'.",
                JsonPath = "$.impact",
            };
        }
    }

    public void Harm(RuleContext rule, in Landed landed)
    {
        if (_record.ValueOrDefault is not { } harm || !(landed.IsFall || harm.CountsJumps) || landed.Height <= 0 || !rule.World.Has(landed.Body, _life))
        {
            return;
        }
        double amount;
        FactScope scope = FactScope.Rent(_names, rule.World, FactNames.Owner, landed.Body);
        try
        {
            scope.About = Fall.Of(landed);
            amount = harm.Amount.Evaluate(scope);
        }
        finally
        {
            scope.Return();
        }
        Ask(rule, landed.Body, amount, harm.Kind, landed.Source);
    }

    /// <summary>Harms both who collide, each by a reading of its own.</summary>
    public void Harm(RuleContext rule, in Collided collided)
    {
        if (_record.ValueOrDefault is { Impact: { } impact } harm)
        {
            Collide(rule, impact, harm.Kind, collided, collided.Other, collided.Body);
            Collide(rule, impact, harm.Kind, collided, collided.Body, collided.Other);
        }
    }

    private void Collide(RuleContext rule, Formula impact, DefinitionId? kind, in Collided collided, EntityId who, EntityId other)
    {
        if (!rule.World.Has(who, _life))
        {
            return;
        }
        double amount;
        FactScope scope = FactScope.Rent(_names, rule.World, FactNames.Owner, who, OtherRole, other);
        try
        {
            scope.About = Impact.Of(collided);
            amount = impact.Evaluate(scope);
        }
        finally
        {
            scope.Return();
        }
        Ask(rule, who, amount, kind, collided.Source);
    }

    private void Ask(RuleContext rule, EntityId who, double amount, DefinitionId? kind, EntityId source)
    {
        if (amount > 0 && double.IsFinite(amount))
        {
            rule.Request(_life.Harm, new Harm(who, amount, kind ?? default) { Source = source }).MayBeRefused();
        }
    }

    internal sealed class Impact
    {
        // As for a fall.
        [ThreadStatic]
        private static Impact? _lent;

        public float Speed { get; private set; }

        public static Impact Of(in Collided collided)
        {
            Impact lent = _lent ??= new Impact();
            lent.Speed = collided.Speed;
            return lent;
        }
    }

    internal sealed class Fall
    {
        // A formula is read at once and asks for no other fall, so one is enough.
        [ThreadStatic]
        private static Fall? _lent;

        public float Height { get; private set; }

        public float Speed { get; private set; }

        public static Fall Of(in Landed landed)
        {
            Fall lent = _lent ??= new Fall();
            (lent.Height, lent.Speed) = (landed.Height, landed.Speed);
            return lent;
        }
    }
}
