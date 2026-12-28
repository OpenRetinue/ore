// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content.Formulas;
using Ore.Simulation.Facts;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Orders;

// The facts can be declared after the orders.
internal sealed class ApproachStyleRule(Func<FactNames?> names) : Rule<ApproachStyle>
{
    public const string Name = "ore:approach-style";

    private readonly Func<FactNames?> _names = names;

    protected internal override string? FindFault(ApproachStyle parameters) =>
        parameters.OverlapAfterSeconds is { } seconds && !(seconds >= 0 && float.IsFinite(seconds)) ? "'overlapAfterSeconds' is 0 or more, and finite"
            : parameters.ClaimDistance is { } beyond && !(beyond >= 0 && float.IsFinite(beyond)) ? "'claimDistance' is 0 or more, and finite"
            : parameters.RunsWithin is null != parameters.RunSpeed is null ? "'runsWithin' and 'runSpeed' go together"
            : parameters.RunSpeed is not { } speed ? null
            : !IsAboveZero(parameters.RunsWithin!.Value) || (speed.IsConstant && !IsAboveZero(speed.Evaluate(null))) ? "its numbers are above 0"
            : !speed.IsConstant && _names()?.RolesIn(speed).Any(static role => role != FactNames.Owner) != false
                ? "'runSpeed' reads only whoever has it, without a role"
            : null;

    /// <summary>The style that counts for somebody now, or null without one.</summary>
    internal static ApproachStyle? Find(WorldView world, EntityId who)
    {
        using RentedList<EntityId> rules = new();
        world.FindRules(who, rules.List);
        for (int index = rules.List.Count - 1; index >= 0; index--)
        {
            if (world.GetParameters(rules.List[index]) is ApproachStyle style && world.IsAwake(rules.List[index]))
            {
                return style;
            }
        }
        return null;
    }

    /// <summary>How fast somebody runs, or null if the formula gives no speed.</summary>
    internal float? GetRunSpeed(WorldView world, EntityId who, Formula formula)
    {
        float speed;
        if (_names() is { } names)
        {
            FactScope scope = FactScope.Rent(names, world, FactNames.Owner, who);
            speed = formula.Evaluate(scope);
            scope.Return();
        }
        else
        {
            speed = formula.Evaluate(null);
        }
        return IsAboveZero(speed) ? speed : null;
    }

    private static bool IsAboveZero(float number) => number > 0 && float.IsFinite(number);
}
