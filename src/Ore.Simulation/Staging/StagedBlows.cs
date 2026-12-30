// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Content;
using Ore.Simulation.Abilities;
using Ore.Simulation.Actors;
using Ore.Simulation.Combat;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Staging;

/// <summary>Ends blows as was decided.</summary>
internal sealed class StagedBlows(Abilities.Abilities abilities, TellOperation<StagedEnd> tell)
{
    private readonly Abilities.Abilities _abilities = abilities;
    private readonly TellOperation<StagedEnd> _tell = tell;

    /// <returns>Whether it met its target.</returns>
    public bool Land(RuleContext rule, EntityId user, StagedBlow blow, Vector3 point, bool isShot)
    {
        WorldView world = rule.World;
        Life life = _abilities.Options.Life;
        DefinitionId ability = blow.Ability?.Id ?? default;
        // What has no life, such as a post, is struck too.
        if (!world.Exists(blow.Target) || world.IsAway(blow.Target) || life.CheckThatItLives(world, blow.Target) is { IsMistake: false })
        {
            rule.Inform($"The staged {(blow.Ability is null ? "prop" : $"'{ability}'")} met nobody, since its target is dead, away or gone.");
            return false;
        }
        rule.Request(_tell, new StagedEnd(user, blow.Target, ability, blow.Outcome, point)
        {
            IsShot = isShot,
            Kind = blow.Ability is { } used ? _abilities.FindMostHarmful(world, user, used.Definition) : default,
        });
        if (blow.Harm is { } amount)
        {
            rule.Request(life.Harm, new Harm(blow.Target, amount) { Source = user, Ability = ability }).IfRefused(static (rule, why) =>
            {
                string told = $"The 'harm' of a staged blow was refused: {why.Reason}.";
                if (why.IsMistake)
                {
                    rule.Warn(told);
                }
                else
                {
                    rule.Inform(told);
                }
            });
        }
        return true;
    }
}
