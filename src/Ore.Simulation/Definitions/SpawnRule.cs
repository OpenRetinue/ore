// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Navigation;
using Ore.Simulation.Items;
using Ore.Simulation.Loot;
using Ore.Simulation.Movement;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Definitions;

/// <summary>Creates entities at a thing of the level, and ends.</summary>
internal sealed record Spawn(DefinitionId What, int Count, EntityId At) : RuleParameters;

internal sealed class SpawnRule(EntityDefinitions definitions, float within) : Rule<Spawn>, IReactTo<Attached>
{
    private readonly EntityDefinitions _definitions = definitions;
    private readonly float _within = within;

    protected internal override string? FindFault(Spawn parameters) =>
        _definitions.Find(parameters.What) is { Projectile: not null } ? Fault(parameters) : null;

    // Text only for a fault in what the game asks for.
    [IgnoreAllocation]
    private static string Fault(Spawn parameters) => $"'{parameters.What}' is shot, so it cannot be spawned.";

    protected internal override Refusal? Check(Spawn parameters, EntityId owner, WorldView world) =>
        parameters.Count < 1 ? Refusal.Mistake("{Number} cannot be created", number: parameters.Count)
        : world.TryGetPlace(parameters.At, out _) || world.IsVolume(parameters.At) ? null
        : Refusal.With("{About} is nowhere, so nothing can be created there", kind: new("ore:nowhere"), about: parameters.At);

    // Text only for the exception that it throws.
    [IgnoreAllocation]
    private static InvalidOperationException NoDefinition(DefinitionId what) => new($"There is no definition '{what}'.");

    // Text only for the error that it reports.
    [IgnoreAllocation]
    private static string NoRoom(DefinitionId what, Refusal why) => $"There is no room for '{what}': {why.Reason}.";

    // Once, when entities are to appear.
    [IgnoreAllocation]
    public void React(RuleContext rule, in Attached happened)
    {
        (DefinitionId what, int count, EntityId at) = Parameters(rule);
        EntityDefinition definition = _definitions.Find(what) ?? throw NoDefinition(what);
        int left = EntityMaker.CountEntities(definition, count);
        EntityMaker.Make(
            rule,
            _definitions,
            definition,
            count,
            EntityMaker.PlaceAt(rule.World, at),
            _within,
            static entity => entity,
            (after, _) => EndAfterLast(after),
            (after, why) =>
            {
                after.ReportError(NoRoom(what, why));
                EndAfterLast(after);
            });

        void EndAfterLast(RuleContext after)
        {
            if (--left == 0)
            {
                after.End();
            }
        }
    }
}
