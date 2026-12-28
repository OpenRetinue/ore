// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.AI.Decisions;
using Ore.Content.Formulas;
using Ore.Simulation;
using Ore.Simulation.Combat;
using Ore.Simulation.Facts;
using Ore.Simulation.State;

namespace Ore.AI.Targets;

/// <summary>Reads the formulas of a choice against enemies: who counts, and who is preferred.</summary>
[NoAllocation]
internal static class EnemyScores
{
    /// <summary>How many of the best are handed on.</summary>
    public const int Most = 16;

    // Of the share of the greatest threat, so that it decides between those who are nearly equal.
    private const double WeightOfNearness = 0.1;

    private readonly record struct Scored(EntityId Who, double Score, float Distance, bool IsFirst, bool IsPresent);

    /// <summary>Whether an enemy fulfils the condition of a choice, such as <see cref="AgainstEnemies.Only"/>.</summary>
    public static bool Passes(in DecisionContext context, Condition? only, float within, in KnownEnemy enemy)
    {
        if (only is null)
        {
            return true;
        }
        FactScope scope = RentScope(context, context.GetReach(within), enemy, greatestThreat: 0);
        bool passes;
        try
        {
            passes = only.Holds(scope);
        }
        finally
        {
            scope.Return();
        }
        if (!passes && context.Enemies is { } notes)
        {
            NoteLeftOut(notes, enemy.Who);
        }
        return passes;
    }

    // The target of the leader can have been left out before as somebody whom the actor knows.
    [IgnoreAllocation]
    private static void NoteLeftOut(List<EnemyAnswer> notes, EntityId who)
    {
        if (!notes.Exists(note => note.Who == who))
        {
            notes.Add(new EnemyAnswer(who, 0, [], IsLeftOut: true));
        }
    }

    /// <summary>Adds the enemies with the highest scores, the first choice first. Equal ones go by distance, and then by their order in the list.</summary>
    /// <param name="context">The actor.</param>
    /// <param name="settings">Has the formulas in <see cref="AgainstEnemies.Prefers"/>.</param>
    /// <param name="scoring">May say the score without such formulas, or null for the usual one.</param>
    /// <param name="known">Those who can be attacked.</param>
    /// <param name="first">Who goes before all others, whatever their score, or the default.</param>
    /// <param name="enemies">Gets them.</param>
    public static void AddBest(in DecisionContext context, AgainstEnemies settings, IScoresEnemies? scoring, List<KnownEnemy> known, EntityId first, List<EntityId> enemies)
    {
        double greatest = 0;
        float reach = context.GetReach(settings.Within);
        foreach (KnownEnemy enemy in known)
        {
            greatest = Math.Max(greatest, enemy.Threat);
            // The nearer one also counts more among those beyond it.
            reach = Math.Max(reach, enemy.Distance);
        }
        using RentedList<Scored> best = new();
        foreach (KnownEnemy enemy in known)
        {
            bool isPresent = enemy.Who == context.Target;
            Scored scored = new(enemy.Who, GetScore(context, settings, scoring, enemy, reach, greatest) + (isPresent ? settings.SwitchMargin : 0), enemy.Distance, enemy.Who == first, isPresent);
            int place = best.List.Count;
            while (place > 0 && GoesBefore(scored, best.List[place - 1]))
            {
                place--;
            }
            if (place < Most)
            {
                best.List.Insert(place, scored);
                if (best.List.Count > Most)
                {
                    best.List.RemoveAt(Most);
                }
            }
        }
        foreach (Scored scored in best.List)
        {
            enemies.Add(scored.Who);
        }
    }

    // The margin is in the score of the present target already, so with an equal one they are kept.
    private static bool GoesBefore(in Scored one, in Scored other) =>
        one.IsFirst != other.IsFirst ? one.IsFirst
        : one.Score != other.Score ? one.Score > other.Score
        : one.IsPresent != other.IsPresent ? one.IsPresent
        : one.Distance < other.Distance;

    private static double GetScore(in DecisionContext context, AgainstEnemies settings, IScoresEnemies? scoring, in KnownEnemy enemy, float reach, double greatestThreat)
    {
        List<EnemyPart>? parts = context.Enemies is null ? null : StartParts();
        double score = settings.Prefers is not null ? 0
            : scoring?.GetScore(context, settings, enemy.Who, enemy.Threat) is { } own ? Count(parts, "score", own)
            : GetUsual(enemy.Threat, greatestThreat, enemy.Distance, reach, parts);
        if (settings.Considerations.Length > 0 || context.HasTargetBonus)
        {
            FactScope scope = RentScope(context, reach, enemy, greatestThreat);
            try
            {
                foreach ((string name, Formula formula) in settings.Considerations)
                {
                    score += Count(parts, name, formula.Evaluate(scope));
                }
                if (context.HasTargetBonus)
                {
                    score += Count(parts, "ai:target-bonus", context.GetTargetBonus(scope));
                }
            }
            finally
            {
                scope.Return();
            }
        }
        if (parts is not null)
        {
            context.Enemies!.Add(new EnemyAnswer(enemy.Who, score, parts, IsLeftOut: false));
        }
        return score;
    }

    /// <summary>The score of an enemy where nothing else is said: by threat and a little by nearness, or by nearness alone while nobody is a threat.</summary>
    /// <param name="threat">How much of a threat they are.</param>
    /// <param name="greatestThreat">The greatest threat of all who are compared.</param>
    /// <param name="distance">How far away they are.</param>
    /// <param name="reach">The distance at which nearness is 0.</param>
    /// <param name="parts">Gets the parts of the score, or null.</param>
    public static double GetUsual(double threat, double greatestThreat, float distance, float reach, List<EnemyPart>? parts = null)
    {
        double nearness = EnemyNames.NearnessOf(distance, reach);
        // While nobody is a threat, a tenth could never be more than the margin that protects the present target.
        return greatestThreat > 0
            ? Count(parts, "threat_share", threat / greatestThreat) + Count(parts, "nearness", WeightOfNearness * nearness)
            : Count(parts, "nearness", nearness);
    }

    // What is infinite counts as nothing, since two of them could not be compared.
    private static double Count(List<EnemyPart>? parts, string name, double score)
    {
        double counted = double.IsFinite(score) ? score : 0;
        parts?.Add(new EnemyPart(name, counted));
        return counted;
    }

    // Only for an explanation.
    [IgnoreAllocation]
    private static List<EnemyPart> StartParts() => [];

    private static FactScope RentScope(in DecisionContext context, float reach, in KnownEnemy enemy, double greatestThreat)
    {
        // Names of two, such as the distance, read a source.
        FactScope scope = FactScope.Rent(
            context.Brains.Names, context.World, (FactNames.Owner, context.Actor), (CombatRules.Source, context.Actor), (CombatRules.Target, enemy.Who));
        scope.About = EnemyNames.Of(context.Actor, enemy, reach, greatestThreat, context.Options);
        return scope;
    }
}
