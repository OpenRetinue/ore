// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Content.Formulas;
using Ore.Simulation.Facts;
using Ore.Simulation.Setup;
using Ore.Simulation.State;

namespace Ore.Simulation.Parties;

// What conditions ask about a roster. Each that begins with "can" checks the request that the command would make.
internal static class RosterFunctions
{
    private static readonly string[] AskingLimits = ["can_recruit", "can_dismiss", "can_go_home", "can_go_to_reserve", "can_rejoin", "free_places"];

    public static void Add(GameSetup setup, Roster roster)
    {
        AddFlag("in_party", static (scope, who) => Roster.IsInAnyParty(scope.World, who.Find(scope)));
        AddFlag("in_reserve", (scope, who) => roster.IsInAnyReserve(scope.World, who.Id));
        AddFlag("is_leaving", static (scope, who) => who.Find(scope) is { } one && Roster.TryGetLeaving(scope.World, one, out _));
        AddFlag("can_dismiss", (scope, who) => CanLeave(scope, who, LeavesTo.World));
        AddFlag("can_go_home", (scope, who) => CanLeave(scope, who, LeavesTo.Home));
        AddFlagOfTwo("can_recruit", (scope, who, into) =>
            who.Find(scope) is { } one && into.Find(scope) is { } beside
            && scope.World.Check(roster.Recruit, new Recruit(Roster.GroupOf(scope.World, beside), one)) is null);
        AddFlagOfTwo("can_go_to_reserve", CanGoToReserve);
        AddFlagOfTwo("can_rejoin", (scope, who, into) =>
            into.Find(scope) is { } beside && scope.World.Check(roster.Rejoin, new Rejoin(Roster.GroupOf(scope.World, beside), who.Id, beside)) is null);
        setup.Facts.AddFunction(GameFunction.Of<RoleOrThing>("free_places", FormulaType.Number, (scope, who) =>
            who.Find(scope) is { } one && Roster.GroupOf(scope.World, one) is var group && Roster.HasRoster(scope.World, group)
                ? roster.GetFreePlaces(scope.World, group) ?? float.PositiveInfinity
                : float.NaN, static who => who.FindFaultAsSomebody()));
        setup.AddLastStep(() => setup.Content.FindAll<RosterLimits>().SelectMany(one => FindCircles(one.Value, setup.Facts), static (one, fault) => one.Problem(fault.Message, fault.Member)));

        void AddFlag(string name, Func<FactScope, RoleOrThing, bool> holds) =>
            setup.Facts.AddFunction(GameFunction.Of<RoleOrThing>(name, FormulaType.Flag, (scope, who) => holds(scope, who) ? 1 : 0, static who => who.FindFaultAsSomebody()));

        void AddFlagOfTwo(string name, Func<FactScope, RoleOrThing, RoleOrThing, bool> holds) =>
            setup.Facts.AddFunction(GameFunction.Of<RoleOrThing, RoleOrThing>(name, FormulaType.Flag, (scope, who, into) => holds(scope, who, into) ? 1 : 0,
                static (who, into) => who.FindFaultAsSomebody() ?? into.FindFaultAsSomebody()));

        bool CanLeave(FactScope scope, RoleOrThing who, LeavesTo to) =>
            who.Find(scope) is { } one && scope.World.Check(roster.Dismiss, new Dismiss(Roster.GroupOf(scope.World, one), one, to)) is null;

        // A member is dismissed there, and anybody else is recruited into it.
        bool CanGoToReserve(FactScope scope, RoleOrThing who, RoleOrThing into)
        {
            if (who.Find(scope) is not { } one || into.Find(scope) is not { } beside)
            {
                return false;
            }
            EntityId group = Roster.GroupOf(scope.World, beside);
            return Roster.GroupOf(scope.World, one) == group
                ? CanLeave(scope, who, LeavesTo.Reserve)
                : scope.World.Check(roster.Recruit, new Recruit(group, one, RosterPlace.Reserve)) is null;
        }
    }

    // The answer would need itself.
    private static IEnumerable<(string Member, string Message)> FindCircles(RosterLimits limits, FactNames names) =>
        from field in new (string Name, IReadOnlyList<int>? Functions)[] { (".limit", limits.Limit?.Functions), (".stays", limits.Stays?.Functions), (".reserve", limits.Reserve?.Functions) }
        from function in field.Functions ?? []
        let name = names.Functions[function].Name
        where AskingLimits.Contains(name)
        select (field.Name, $"'{name}' asks for the limits of a roster, so they cannot ask for it.");
}
