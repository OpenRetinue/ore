// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.Rules;

namespace Ore.Simulation.Items;

/// <summary>Declares that actors can hand items over.</summary>
public static class HandOverRules
{
    /// <summary>Adds the order <see cref="HandOver"/>.</summary>
    /// <exception cref="ArgumentException">It is added already, or a number is not finite or is negative.</exception>
    public static void AddHandingOver(this RuleSchemaBuilder rules, HandOverOptions options)
    {
        ArgumentNullException.ThrowIfNull(rules);
        ArgumentNullException.ThrowIfNull(options);
        if (!(options.ReachMeters > 0 && float.IsFinite(options.ReachMeters)) || !(options.Seconds >= 0 && float.IsFinite(options.Seconds)))
        {
            throw new ArgumentException("The reach has to be more than 0, and the time 0 or more.", nameof(options));
        }
        TellOperation<HandingOver> begins = new(static happened => happened.Who, static happened => happened.To);
        TellOperation<HandedOver> done = new(static happened => happened.Who, static happened => happened.To);
        TellOperation<HandOverRefused> refused = new(static happened => happened.Who, static happened => happened.To);
        TellOperation<HandOverRefused> refusedAlone = new(static happened => happened.Who);
        rules.AddOperation("items:handing-over", begins);
        rules.AddOperation("items:handed-over", done);
        rules.AddOperation("items:refuse-hand-over", refused);
        rules.AddOperation("items:refuse-hand-over-alone", refusedAlone);
        rules.AddRule("items:hand-over", 1, new HandOverRule(options, begins, done, refused, refusedAlone), ReachForItemForms.Default.ReachForItemState);
    }
}
