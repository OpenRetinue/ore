// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.Rules;

namespace Ore.Simulation.Items;

/// <summary>Declares that actors can pick items up.</summary>
public static class PickUpRules
{
    /// <summary>Adds the order <see cref="PickUp"/>.</summary>
    /// <exception cref="ArgumentException">It is added already, or a number is not finite or is negative.</exception>
    public static void AddPickingUp(this RuleSchemaBuilder rules, PickUpOptions options)
    {
        ArgumentNullException.ThrowIfNull(rules);
        ArgumentNullException.ThrowIfNull(options);
        if (!(options.ReachMeters > 0 && float.IsFinite(options.ReachMeters)) || !(options.Seconds >= 0 && float.IsFinite(options.Seconds)))
        {
            throw new ArgumentException("The reach has to be more than 0, and the time 0 or more.", nameof(options));
        }
        TellOperation<PickingUp> begins = new(static happened => happened.Who);
        TellOperation<PickedUp> done = new(static happened => happened.Who);
        TellOperation<PickUpRefused> refused = new(static happened => happened.Who);
        rules.AddOperation("items:picking-up", begins);
        rules.AddOperation("items:picked-up", done);
        rules.AddOperation("items:refuse-pick-up", refused);
        rules.AddRule("items:pick-up", 1, new PickUpRule(options, begins, done, refused), ReachForItemForms.Default.ReachForItemState);
    }
}
