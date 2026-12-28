// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text.Json.Serialization;
using Ore.Content;

namespace Ore.Simulation.Growth;

/// <summary>What somebody has made of one attribute themselves.</summary>
/// <param name="Attribute">The attribute.</param>
/// <param name="Experience">The experience gained, without that of the level from which they began.</param>
/// <param name="Bought">The ranks bought.</param>
internal readonly record struct OwnGrowth(DefinitionId Attribute, double Experience, int Bought)
{
    public static void Change(List<OwnGrowth> all, DefinitionId attribute, Func<OwnGrowth, OwnGrowth> change) =>
        Change(all, attribute, change, static (own, change) => change(own));

    public static void Change<TState>(List<OwnGrowth> all, DefinitionId attribute, TState state, Func<OwnGrowth, TState, OwnGrowth> change)
    {
        int index = -1;
        for (int at = 0; at < all.Count; at++)
        {
            if (all[at].Attribute == attribute)
            {
                index = at;
                break;
            }
        }
        if (index < 0)
        {
            all.Add(change(new(attribute, 0, 0), state));
        }
        else
        {
            all[index] = change(all[index], state);
        }
    }
}

[JsonSerializable(typeof(OwnGrowth))]
[JsonSerializable(typeof(Credit))]
[JsonSerializable(typeof(HarmBySide))]
internal sealed partial class GrowthForms : JsonSerializerContext;
