// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.Commands;
using Ore.Simulation.Movement;
using Ore.Simulation.Rules;
using Ore.Simulation.Setup;
using Ore.Simulation.State;

namespace Ore.Simulation.Things;

/// <summary>The setup call for hiding, and who is hidden.</summary>
public static class HidingRules
{
    /// <summary>Adds the rules <see cref="Hidden"/> and <see cref="Show"/>, which content calls <c>things:hidden</c> and <c>things:show</c>, and the commands
    /// <c>hide {who} {inTheWay} {targetable}</c> and <c>show {who}</c> for a person or a thing, or a list of them.</summary>
    /// <param name="setup">The game.</param>
    /// <param name="movement">The movement of the game, which <see cref="Hidden.InTheWay"/> needs.</param>
    /// <exception cref="ArgumentException">They are added already.</exception>
    public static void AddHiding(this GameSetup setup, BodyMovement? movement = null)
    {
        ArgumentNullException.ThrowIfNull(setup);
        RuleSchemaBuilder rules = setup.Rules;
        TellOperation<HiddenChanged> changed = new(static hidden => hidden.Who);
        rules.AddOperation("things:hidden-changed", changed);
        rules.AddRule(HiddenRule.Name, 1, new HiddenRule(changed, movement, rules.AddUntargetable()));
        rules.AddRule("things:show", 1, new ShowRule());
        CommandParameter who = CommandParameter.Several("who");
        setup.Commands.Add(
            "hide",
            [who, CommandParameter.Flag("inTheWay").AsOptional(), CommandParameter.Flag("targetable").AsOptional()],
            static (rule, call, giver) => giver.FollowLasting(rule, new Attach(call["who"], new Hidden
            {
                InTheWay = !call.Has("inTheWay") || call.GetFlag("inTheWay"),
                Targetable = !call.Has("targetable") || call.GetFlag("targetable"),
            })),
            findFault: read => movement is null && read.GetValueOrDefault("inTheWay") is false ? "'inTheWay' needs the movement of the game, which AddHiding was not given." : null);
        setup.Commands.Add("show", [who], static call => new Attach(call["who"], new Show()), waits: false);
    }

    /// <summary>Whether somebody or something is not seen, so that the picture leaves them out, with their name and whatever else it shows of them.</summary>
    public static bool IsHidden(this WorldView world, EntityId who) => world.Exists(who) && world.FindParameters<Hidden>(who, alsoIdle: false) is not null;

    /// <summary>Whether a <see cref="Hidden"/> says that nobody walks into its owner.</summary>
    internal static bool IsInNobodysWay(WorldView world, EntityId who)
    {
        using RentedList<EntityId> rules = new();
        world.FindRules(who, rules.List);
        foreach (EntityId rule in rules.List)
        {
            if (world.GetParameters(rule) is Hidden { InTheWay: false } && !world.IsIdle(rule))
            {
                return true;
            }
        }
        return false;
    }
}
