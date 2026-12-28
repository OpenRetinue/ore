// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Content;
using Ore.Navigation;
using Ore.Simulation.Items;
using Ore.Simulation.Loot;
using Ore.Simulation.Movement;
using Ore.Simulation.Rules;
using Ore.Simulation.State;
using Ore.Simulation.Volumes;

namespace Ore.Simulation.Definitions;

/// <summary>Creates entities at a place where they have room.</summary>
internal static class EntityMaker
{
    /// <summary>Where somebody can appear at a thing.</summary>
    /// <exception cref="InvalidOperationException">The thing is nowhere.</exception>
    public static (NavigationPlace Place, float Facing) PlaceAt(WorldView world, EntityId at)
    {
        if (world.TryGetPlaceOnGround(at, out NavigationPlace place))
        {
            return (place, world.GetFacing(at));
        }
        if (!world.IsVolume(at))
        {
            string name = world.TryGetName(at, out DefinitionId id) ? $"'{id}'" : $"The entity {at}";
            throw new InvalidOperationException($"{name} has neither a body nor a volume, so it is nowhere.");
        }
        Volume volume = world.GetVolume(at);
        return (PlaceAt(world, volume.Position), volume.Shape.Facing);
    }

    /// <summary>Where somebody can stand at a point.</summary>
    public static NavigationPlace PlaceAt(WorldView world, Vector3 point) =>
        world.TryMoveAlong(default, new NavigationPlace(point), point, out NavigationPlace place) ? place : new NavigationPlace(point);

    /// <summary>How many entities so many of a kind are.</summary>
    public static int CountEntities(EntityDefinition definition, int count) => ((count - 1) / definition.Stack) + 1;

    /// <summary>Creates some of a kind beside each other. Each is answered for: it was made, or had no room and is removed again.</summary>
    /// <param name="rule">The rule that asks for them.</param>
    /// <param name="definitions">The definitions.</param>
    /// <param name="definition">What to create.</param>
    /// <param name="count">How many. Items come in piles no larger than their stack, and each pile is answered for once.</param>
    /// <param name="at">Where.</param>
    /// <param name="within">How far from there they may stand, in metres.</param>
    /// <param name="change">What is different for these.</param>
    /// <param name="made">Hears of each that has its place.</param>
    /// <param name="refused">Hears of each that has none.</param>
    public static void Make(
        RuleContext rule,
        EntityDefinitions definitions,
        EntityDefinition definition,
        int count,
        (NavigationPlace Place, float Facing) at,
        float within,
        Func<NewEntity, NewEntity> change,
        Action<RuleContext, EntityId> made,
        Action<RuleContext, Refusal> refused)
    {
        if (definition.IsItem)
        {
            float turn = (float)rule.Random.NextDouble() * MathF.Tau;
            int left = count;
            foreach (NavigationPlace free in LootScatter.FindPlaces(rule.World, default, at.Place, CountEntities(definition, count), 0, LootScatter.DefaultSpacing, turn))
            {
                NewEntity pile = definitions.Make(definition) with { Item = new NewItem(free) { Facing = at.Facing, Count = Math.Min(left, definition.Stack) } };
                left -= definition.Stack;
                made(rule, rule.Create(Transience.Pass(rule.World, rule.Owner, change(pile)), Lasts.ByItself));
            }
            return;
        }
        if (definition.Body is null)
        {
            for (; count > 0; count--)
            {
                made(rule, rule.Create(Transience.Pass(rule.World, rule.Owner, change(definitions.Make(definition, at.Place, at.Facing))), Lasts.ByItself));
            }
            return;
        }
        // They stand nowhere until there is room, each beside the one before. Only then do they get what they hold, part of which may fall
        // to the ground.
        NewEntity actor = Transience.Pass(rule.World, rule.Owner, change(definitions.MakeWithoutHeld(definition)));
        for (; count > 0; count--)
        {
            EntityId created = rule.Create(actor, Lasts.ByItself);
            rule.PutBodies([new BodyPlacement(created, at.Place, at.Facing)], within)
                .Then((after, _) =>
                {
                    after.Attach(created, new HoldAtStart(definition.Id), Lasts.ByItself);
                    made(after, created);
                })
                .IfRefused((after, why) =>
                {
                    after.Remove(created);
                    refused(after, why);
                });
        }
    }
}
